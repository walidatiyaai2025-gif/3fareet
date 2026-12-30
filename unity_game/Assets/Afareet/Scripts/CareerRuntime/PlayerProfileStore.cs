using System;
using System.Collections.Generic;
using Afareet.Progression;
using UnityEngine;

namespace Afareet.CareerRuntime
{
    /// <summary>Outcome of one race-results settlement, for UI/log display.</summary>
    public sealed class RaceSettlementSummary
    {
        public string NodeId { get; }
        public int Position { get; }
        public int StarsEarned { get; }
        public int TotalStars { get; }
        public int CoinsGranted { get; }
        public int SpiritGranted { get; }
        public string VehicleUnlockedId { get; }
        public string EquippedVehicleId { get; }
        public int WalletCoins { get; }
        public int WalletSpirit { get; }

        public RaceSettlementSummary(
            string nodeId, int position, int starsEarned, int totalStars,
            int coinsGranted, int spiritGranted, string vehicleUnlockedId,
            string equippedVehicleId, int walletCoins, int walletSpirit)
        {
            NodeId = nodeId;
            Position = position;
            StarsEarned = starsEarned;
            TotalStars = totalStars;
            CoinsGranted = coinsGranted;
            SpiritGranted = spiritGranted;
            VehicleUnlockedId = vehicleUnlockedId;
            EquippedVehicleId = equippedVehicleId;
            WalletCoins = walletCoins;
            WalletSpirit = walletSpirit;
        }
    }

    /// <summary>
    /// Integration wiring for the POST-P1 player profile (Worker L) and the
    /// career progress: the single runtime owner that loads/saves both
    /// through PlayerPrefs via their codecs, selects the current career
    /// node, settles race results into stars + wallet + unlocks, and
    /// resolves the equipped vehicle for race setup.
    ///
    /// Lives in CareerRuntime (references Race + Progression, no UI/Core)
    /// so bootstrap (Core) and the pause/results overlay (UI) can both use
    /// it without an assembly cycle. Progression itself stays pure.
    ///
    /// Fail-safe rules:
    /// - A save that fails to decode (e.g. written by a newer build) is
    ///   never overwritten: the session runs on starter state and Save()
    ///   becomes a no-op for that store.
    /// - Settlement is idempotent per claim id (profile ledger), so
    ///   re-entering results cannot farm currency.
    /// </summary>
    public static class PlayerProfileStore
    {
        public const string ProfilePlayerPrefsKey = "afareet.profile.v1";
        public const string CareerPlayerPrefsKey = "afareet.career.v1";

        /// <summary>Vehicle ids race setup can actually spawn today.</summary>
        public static readonly IReadOnlyList<string> CatalogVehicleIds =
            new[] { PlayerProfileState.DefaultStarterVehicleId, "djinn_spirit" };

        private static readonly PlayerProfileService ProfileService = new PlayerProfileService();
        private static readonly CareerProgressionService CareerService = new CareerProgressionService();
        private static readonly PlayerProfileSaveCodec ProfileCodec = new PlayerProfileSaveCodec();
        private static readonly CareerSaveCodec CareerCodec = new CareerSaveCodec();

        private static bool loaded;
        private static bool profileSaveBlocked;
        private static bool careerSaveBlocked;
        private static PlayerProfileState profile;
        private static CareerProgress career;
        private static IReadOnlyList<CareerNodeDefinition> definitions;

        public static PlayerProfileState Profile
        {
            get { EnsureLoaded(); return profile; }
        }

        public static CareerProgress Career
        {
            get { EnsureLoaded(); return career; }
        }

        public static IReadOnlyList<CareerNodeDefinition> Definitions
        {
            get { EnsureLoaded(); return definitions; }
        }

        /// <summary>Node the next race settles against (see SelectDefinition).</summary>
        public static CareerNodeDefinition CurrentDefinition
        {
            get { EnsureLoaded(); return SelectDefinition(definitions, career); }
        }

        /// <summary>
        /// Equipped vehicle resolved against the spawnable catalog; falls
        /// back to the starter instead of spawning nothing.
        /// </summary>
        public static string EquippedVehicleId
        {
            get
            {
                EnsureLoaded();
                return ProfileService.ResolveEquippedVehicleId(profile, CatalogVehicleIds)
                       ?? PlayerProfileState.DefaultStarterVehicleId;
            }
        }

        public static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            definitions = ChapterOneCareerEventContent.CreateDefinitions();

            try
            {
                // SaveGuard: checksum + backup + quarantine; a payload the
                // codec calls a newer version is preserved, never wiped.
                var loadedProfile = SaveGuard.Load(ProfilePlayerPrefsKey,
                    payload => Validate(() => ProfileCodec.Decode(payload)));
                if (loadedProfile.RecoveredFromCorruption &&
                    !loadedProfile.HasPayload)
                    throw new FormatException("Profile save unrecoverable.");
                profile = ProfileCodec.Decode(
                    loadedProfile.Payload ?? string.Empty);
            }
            catch (Exception exception)
            {
                // Never wipe a save we cannot read (newer version/corrupt):
                // run on starter state and block profile writes this session.
                profileSaveBlocked = true;
                profile = PlayerProfileState.Empty();
                Debug.LogWarning(
                    $"AFAREET_PROFILE_LOAD_BLOCKED reason={exception.GetType().Name} " +
                    "session=starter save=preserved verified=false");
            }

            try
            {
                var loadedCareer = SaveGuard.Load(CareerPlayerPrefsKey,
                    payload => Validate(() => CareerCodec.Decode(payload)));
                if (loadedCareer.RecoveredFromCorruption &&
                    !loadedCareer.HasPayload)
                    throw new FormatException("Career save unrecoverable.");
                career = string.IsNullOrWhiteSpace(loadedCareer.Payload)
                    ? CareerProgress.Empty()
                    : CareerCodec.Decode(loadedCareer.Payload);
            }
            catch (Exception exception)
            {
                careerSaveBlocked = true;
                career = CareerProgress.Empty();
                Debug.LogWarning(
                    $"AFAREET_CAREER_LOAD_BLOCKED reason={exception.GetType().Name} " +
                    "session=empty save=preserved verified=false");
            }
        }

        private static SaveValidation Validate(Action decode)
        {
            try
            {
                decode();
                return SaveValidation.Ok;
            }
            catch (FormatException exception) when (
                exception.Message.Contains("Unsupported"))
            {
                return SaveValidation.Preserve; // newer build's save
            }
            catch
            {
                return SaveValidation.Corrupt;
            }
        }

        public static void Save()
        {
            EnsureLoaded();
            if (!profileSaveBlocked)
                SaveGuard.Store(ProfilePlayerPrefsKey, ProfileCodec.Encode(profile));
            if (!careerSaveBlocked)
                SaveGuard.Store(CareerPlayerPrefsKey, CareerCodec.Encode(career));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Settles one finished race: node completion + best-stars delta,
        /// first-clear career rewards (coin payload scaled by the power-up
        /// reward multiplier), per-race wallet reward, auto-equip of a
        /// newly unlocked vehicle, then persist. The caller supplies a
        /// settlement claim id unique to this finish; settling the same id
        /// twice grants the race reward once.
        /// </summary>
        public static RaceSettlementSummary SettleRaceResults(
            int position, double rewardMultiplier, string settlementClaimId)
        {
            EnsureLoaded();
            position = Math.Max(1, Math.Min(4, position));
            var definition = CurrentDefinition;
            var stars = StarsForPosition(position);

            career = CareerService.CompleteNode(career, definition.Node.Id, stars);

            var careerClaim = ProfileService.ClaimCareerNodeRewards(
                profile, definition, career, ClampMultiplier(rewardMultiplier));
            profile = careerClaim.Profile;

            var raceClaim = ProfileService.GrantRaceReward(
                profile,
                settlementClaimId,
                RaceCoinsForPosition(position),
                RaceSpiritForPosition(position));
            profile = raceClaim.Profile;

            if (careerClaim.VehicleUnlockedId != null)
            {
                var equip = ProfileService.EquipVehicle(profile, careerClaim.VehicleUnlockedId);
                profile = equip.Profile;
            }

            Save();
            return new RaceSettlementSummary(
                definition.Node.Id,
                position,
                stars,
                career.Stars,
                careerClaim.CoinsGranted + raceClaim.CoinsGranted,
                careerClaim.SpiritGranted + raceClaim.SpiritGranted,
                careerClaim.VehicleUnlockedId,
                EquippedVehicleId,
                profile.Coins,
                profile.Spirit);
        }


        /// <summary>
        /// Idempotent bonus grant for the modes/career layer (mode bonus,
        /// championship cup payout, daily event). Same claim ledger as
        /// race settlement, so re-recording a result cannot farm currency.
        /// Returns false when the claim was already granted.
        /// </summary>
        public static bool TryGrantBonus(string claimId, int coins, int spirit)
        {
            EnsureLoaded();
            if (coins < 0 || spirit < 0 || (coins == 0 && spirit == 0))
                return false;
            var result = ProfileService.GrantRaceReward(profile, claimId, coins, spirit);
            if (result.Status != RewardClaimStatus.Granted)
                return false;
            profile = result.Profile;
            Save();
            return true;
        }

        /// <summary>
        /// Spends wallet coins (stage-unlock purchases) and persists.
        /// Returns false without touching the wallet when unaffordable.
        /// </summary>
        public static bool TrySpendCoins(int amount)
        {
            EnsureLoaded();
            if (amount < 0)
                return false;
            // Profile save is preserved-but-unwritable: a spend would
            // vanish on restart while the purchased unlock (saved by
            // its own store) persisted — free permanent unlocks.
            if (profileSaveBlocked)
                return false;
            var result = ProfileService.SpendCoins(profile, amount);
            if (result.Status != WalletSpendStatus.Spent)
                return false;
            profile = result.Profile;
            Save();
            return true;
        }

        /// <summary>
        /// Cycles the equipped vehicle through owned catalog vehicles
        /// (garage equip from the pause panel). Returns the new equipped id.
        /// </summary>
        public static string EquipNextOwnedVehicle()
        {
            EnsureLoaded();
            var owned = new List<string>();
            foreach (var id in CatalogVehicleIds)
            {
                if (profile.OwnsVehicle(id))
                    owned.Add(id);
            }
            if (owned.Count == 0)
                return EquippedVehicleId;

            var current = EquippedVehicleId;
            var index = owned.IndexOf(current);
            var next = owned[(index + 1) % owned.Count];
            profile = ProfileService.EquipVehicle(profile, next).Profile;
            Save();
            return EquippedVehicleId;
        }

        /// <summary>
        /// Current-node selection, soft-lock proof: first enterable
        /// uncompleted node; else the enterable node with the lowest best
        /// stars below 3 (replay to earn the stars a later gate needs);
        /// else the final node (chapter cleared, replay the boss).
        /// </summary>
        public static CareerNodeDefinition SelectDefinition(
            IReadOnlyList<CareerNodeDefinition> definitions, CareerProgress progress)
        {
            if (definitions == null)
                throw new ArgumentNullException(nameof(definitions));
            if (progress == null)
                throw new ArgumentNullException(nameof(progress));
            if (definitions.Count == 0)
                throw new ArgumentException("At least one career node is required.", nameof(definitions));

            var service = new CareerProgressionService();
            for (var i = 0; i < definitions.Count; i++)
            {
                var definition = definitions[i];
                if (!progress.IsNodeCompleted(definition.Node.Id) &&
                    service.CanEnter(definition.Node, progress))
                    return definition;
            }

            CareerNodeDefinition replay = null;
            var replayBest = int.MaxValue;
            for (var i = 0; i < definitions.Count; i++)
            {
                var definition = definitions[i];
                var best = progress.BestStarsFor(definition.Node.Id);
                if (best < 3 && best < replayBest &&
                    service.CanEnter(definition.Node, progress))
                {
                    replay = definition;
                    replayBest = best;
                }
            }
            return replay ?? definitions[definitions.Count - 1];
        }

        // Reward tables live in StageEconomyPolicy (pure, simulated
        // by EditMode tests); these delegates keep the runtime API.
        public static int StarsForPosition(int position) =>
            StageEconomyPolicy.StarsForPosition(position);

        public static int RaceCoinsForPosition(int position) =>
            StageEconomyPolicy.RaceCoinsForPosition(position);

        public static int RaceSpiritForPosition(int position) =>
            StageEconomyPolicy.RaceSpiritForPosition(position);

        private static double ClampMultiplier(double multiplier)
        {
            if (double.IsNaN(multiplier) || double.IsInfinity(multiplier))
                return 1d;
            if (multiplier < PlayerProfilePolicy.MinimumRewardMultiplier)
                return PlayerProfilePolicy.MinimumRewardMultiplier;
            if (multiplier > PlayerProfilePolicy.MaximumRewardMultiplier)
                return PlayerProfilePolicy.MaximumRewardMultiplier;
            return multiplier;
        }
    }
}
