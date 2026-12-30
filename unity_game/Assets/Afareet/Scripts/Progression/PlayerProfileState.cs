using System;
using System.Collections.Generic;

namespace Afareet.Progression
{
    /// <summary>
    /// Immutable player profile: wallet, garage ownership/equipment and the
    /// reward-claim ledger. This closes the career loop that previously ended
    /// at <see cref="CareerReward"/> definitions: coins/spirit are actually
    /// granted, a boss vehicle unlock actually becomes owned, and the equipped
    /// vehicle is resolvable for race setup.
    ///
    /// Anti-exploit rules:
    /// - Every grant carries a deterministic claim id and is idempotent, so
    ///   re-entering a results screen or replaying a settlement cannot farm.
    /// - Career rewards require the node to be completed in
    ///   <see cref="CareerProgress"/> before anything is granted.
    /// - Balances are capped; grants clamp at the cap and report it instead
    ///   of overflowing. Spending can never drive a balance negative.
    /// - Only owned vehicles can be equipped.
    /// Pure logic only: no engine types, no local prefs, no backend access.
    /// Persistence goes through <see cref="PlayerProfileSaveCodec"/>; any
    /// future server sync must stay behind the HTTPS API, never direct DB.
    /// </summary>
    public sealed class PlayerProfileState
    {
        public const int CurrentVersion = 1;
        public const int MaxCoins = 9999999;
        public const int MaxSpirit = 999999;
        public const string DefaultStarterVehicleId = "hero_starter";

        private readonly IReadOnlyList<string> ownedVehicleIds;
        private readonly IReadOnlyList<string> claimedRewardIds;
        private readonly HashSet<string> ownedLookup;
        private readonly HashSet<string> claimedLookup;

        public int Version { get; }
        public int Coins { get; }
        public int Spirit { get; }
        public IReadOnlyList<string> OwnedVehicleIds => ownedVehicleIds;
        public string EquippedVehicleId { get; }
        public IReadOnlyList<string> ClaimedRewardIds => claimedRewardIds;

        public PlayerProfileState(
            int version,
            int coins,
            int spirit,
            IEnumerable<string> ownedVehicleIds,
            string equippedVehicleId,
            IEnumerable<string> claimedRewardIds)
        {
            if (version != CurrentVersion)
                throw new ArgumentOutOfRangeException(nameof(version),
                    $"Unsupported player profile version {version}; expected {CurrentVersion}.");
            if (coins < 0 || coins > MaxCoins)
                throw new ArgumentOutOfRangeException(nameof(coins));
            if (spirit < 0 || spirit > MaxSpirit)
                throw new ArgumentOutOfRangeException(nameof(spirit));

            HashSet<string> owned;
            HashSet<string> claimed;
            this.ownedVehicleIds = BuildDeterministicIds(
                ownedVehicleIds, nameof(ownedVehicleIds), PlayerProfilePolicy.IsTransportSafeVehicleId, out owned);
            this.claimedRewardIds = BuildDeterministicIds(
                claimedRewardIds, nameof(claimedRewardIds), PlayerProfilePolicy.IsValidClaimId, out claimed);
            ownedLookup = owned;
            claimedLookup = claimed;

            if (owned.Count == 0)
                throw new ArgumentException("Player profile must own at least one vehicle.", nameof(ownedVehicleIds));
            if (!PlayerProfilePolicy.IsTransportSafeVehicleId(equippedVehicleId) ||
                !ownedLookup.Contains(equippedVehicleId))
                throw new ArgumentException("Equipped vehicle must be an owned vehicle id.", nameof(equippedVehicleId));

            Version = version;
            Coins = coins;
            Spirit = spirit;
            EquippedVehicleId = equippedVehicleId;
        }

        public static PlayerProfileState Empty()
        {
            return new PlayerProfileState(
                CurrentVersion, 0, 0,
                new[] { DefaultStarterVehicleId },
                DefaultStarterVehicleId,
                Array.Empty<string>());
        }

        public bool OwnsVehicle(string vehicleId)
        {
            return vehicleId != null && ownedLookup.Contains(vehicleId);
        }

        public bool HasClaimed(string claimId)
        {
            return claimId != null && claimedLookup.Contains(claimId);
        }

        private static IReadOnlyList<string> BuildDeterministicIds(
            IEnumerable<string> source,
            string parameterName,
            Func<string, bool> isValid,
            out HashSet<string> lookup)
        {
            if (source == null)
                throw new ArgumentNullException(parameterName);

            lookup = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in source)
            {
                if (!isValid(id))
                    throw new ArgumentException($"Invalid id '{id ?? "<null>"}' in player profile.", parameterName);
                lookup.Add(id);
            }

            var ordered = new List<string>(lookup);
            ordered.Sort(StringComparer.Ordinal);
            return ordered.AsReadOnly();
        }
    }

    public enum GarageEquipStatus
    {
        Equipped = 0,
        AlreadyEquipped = 1,
        NotOwned = 2
    }

    public sealed class GarageEquipResult
    {
        public GarageEquipStatus Status { get; }
        public PlayerProfileState Profile { get; }

        public GarageEquipResult(GarageEquipStatus status, PlayerProfileState profile)
        {
            Status = status;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }
    }

    public enum RewardClaimStatus
    {
        Granted = 0,
        AlreadyClaimed = 1,
        NodeNotCompleted = 2
    }

    public sealed class RewardClaimResult
    {
        public RewardClaimStatus Status { get; }
        public PlayerProfileState Profile { get; }
        public string ClaimId { get; }
        public int CoinsGranted { get; }
        public int SpiritGranted { get; }
        public string VehicleUnlockedId { get; }
        public bool WasCapped { get; }

        public RewardClaimResult(
            RewardClaimStatus status,
            PlayerProfileState profile,
            string claimId,
            int coinsGranted,
            int spiritGranted,
            string vehicleUnlockedId,
            bool wasCapped)
        {
            Status = status;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            ClaimId = claimId;
            CoinsGranted = coinsGranted;
            SpiritGranted = spiritGranted;
            VehicleUnlockedId = vehicleUnlockedId;
            WasCapped = wasCapped;
        }
    }

    public enum WalletSpendStatus
    {
        Spent = 0,
        InsufficientFunds = 1
    }

    public sealed class WalletSpendResult
    {
        public WalletSpendStatus Status { get; }
        public PlayerProfileState Profile { get; }

        public WalletSpendResult(WalletSpendStatus status, PlayerProfileState profile)
        {
            Status = status;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }
    }

    public static class PlayerProfilePolicy
    {
        public const double MinimumRewardMultiplier = 1d;
        public const double MaximumRewardMultiplier = 5d;
        private const int MaxVehicleIdLength = 64;
        private const int MaxClaimIdLength = 96;

        /// <summary>Same transport-safe shape as the vehicle catalog ids.</summary>
        public static bool IsTransportSafeVehicleId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxVehicleIdLength)
                return false;
            if (!IsLowerAlphaNumeric(id[0]))
                return false;
            for (var index = 0; index < id.Length; index++)
            {
                var value = id[index];
                if (IsLowerAlphaNumeric(value) || value == '-' || value == '_' || value == '.')
                    continue;
                return false;
            }
            return true;
        }

        public static bool IsValidClaimId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxClaimIdLength)
                return false;
            if (!IsLowerAlphaNumeric(id[0]))
                return false;
            for (var index = 0; index < id.Length; index++)
            {
                var value = id[index];
                if (IsLowerAlphaNumeric(value) || value == '-' || value == '_' ||
                    value == '.' || value == ':')
                    continue;
                return false;
            }
            return true;
        }

        public static string CareerFirstClearClaimId(string nodeId)
        {
            if (!IsTransportSafeVehicleId(nodeId))
                throw new ArgumentException("Career node id must be transport-safe.", nameof(nodeId));
            return "career:" + nodeId + ":first-clear";
        }

        private static bool IsLowerAlphaNumeric(char value)
        {
            return (value >= 'a' && value <= 'z') || (value >= '0' && value <= '9');
        }
    }

    public sealed class PlayerProfileService
    {
        /// <summary>
        /// Grants a career node's rewards exactly once. The node must already
        /// be completed; the coin payload honours the Enchanted Pound style
        /// reward multiplier (spirit and vehicle unlocks are never multiplied).
        /// All payloads are validated before anything is granted, so a bad
        /// content id fails closed with no partial grant.
        /// </summary>
        public RewardClaimResult ClaimCareerNodeRewards(
            PlayerProfileState profile,
            CareerNodeDefinition definition,
            CareerProgress progress,
            double rewardMultiplier = 1d)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if (progress == null)
                throw new ArgumentNullException(nameof(progress));
            ValidateMultiplier(rewardMultiplier);

            var claimId = PlayerProfilePolicy.CareerFirstClearClaimId(definition.Node.Id);
            if (profile.HasClaimed(claimId))
                return NoGrant(RewardClaimStatus.AlreadyClaimed, profile, claimId);
            if (!progress.IsNodeCompleted(definition.Node.Id))
                return NoGrant(RewardClaimStatus.NodeNotCompleted, profile, claimId);

            long baseCoins = 0;
            long spirit = 0;
            string unlockVehicleId = null;
            for (var index = 0; index < definition.Rewards.Count; index++)
            {
                var reward = definition.Rewards[index];
                baseCoins = checked(baseCoins + reward.Coins);
                spirit = checked(spirit + reward.Spirit);
                if (reward.HasVehicleUnlock)
                {
                    if (!PlayerProfilePolicy.IsTransportSafeVehicleId(reward.UnlockVehicleId))
                        throw new ArgumentException(
                            $"Career reward unlock id '{reward.UnlockVehicleId}' is not transport-safe.",
                            nameof(definition));
                    unlockVehicleId = reward.UnlockVehicleId;
                }
            }

            var scaledCoins = ScaleCoins(baseCoins, rewardMultiplier);
            return Grant(profile, claimId, scaledCoins, spirit, unlockVehicleId);
        }

        /// <summary>
        /// Idempotent currency grant for race settlement. The caller supplies
        /// a deterministic settlement id (one per finished race), so settling
        /// the same race twice grants once.
        /// </summary>
        public RewardClaimResult GrantRaceReward(
            PlayerProfileState profile,
            string settlementClaimId,
            int coins,
            int spirit)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (!PlayerProfilePolicy.IsValidClaimId(settlementClaimId))
                throw new ArgumentException("Settlement claim id is invalid.", nameof(settlementClaimId));
            if (coins < 0)
                throw new ArgumentOutOfRangeException(nameof(coins));
            if (spirit < 0)
                throw new ArgumentOutOfRangeException(nameof(spirit));

            if (profile.HasClaimed(settlementClaimId))
                return NoGrant(RewardClaimStatus.AlreadyClaimed, profile, settlementClaimId);

            return Grant(profile, settlementClaimId, coins, spirit, null);
        }

        public GarageEquipResult EquipVehicle(PlayerProfileState profile, string vehicleId)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (!PlayerProfilePolicy.IsTransportSafeVehicleId(vehicleId))
                throw new ArgumentException("Vehicle id is not transport-safe.", nameof(vehicleId));

            if (StringComparer.Ordinal.Equals(profile.EquippedVehicleId, vehicleId))
                return new GarageEquipResult(GarageEquipStatus.AlreadyEquipped, profile);
            if (!profile.OwnsVehicle(vehicleId))
                return new GarageEquipResult(GarageEquipStatus.NotOwned, profile);

            return new GarageEquipResult(
                GarageEquipStatus.Equipped,
                new PlayerProfileState(
                    PlayerProfileState.CurrentVersion,
                    profile.Coins,
                    profile.Spirit,
                    profile.OwnedVehicleIds,
                    vehicleId,
                    profile.ClaimedRewardIds));
        }

        public WalletSpendResult SpendCoins(PlayerProfileState profile, int amount)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (profile.Coins < amount)
                return new WalletSpendResult(WalletSpendStatus.InsufficientFunds, profile);

            return new WalletSpendResult(
                WalletSpendStatus.Spent,
                new PlayerProfileState(
                    PlayerProfileState.CurrentVersion,
                    profile.Coins - amount,
                    profile.Spirit,
                    profile.OwnedVehicleIds,
                    profile.EquippedVehicleId,
                    profile.ClaimedRewardIds));
        }

        /// <summary>
        /// Resolves which owned vehicle race setup should spawn when the
        /// available catalog/content may have changed since the save was
        /// written: equipped if still available, else the first owned
        /// vehicle that is available (deterministic order), else null so the
        /// caller falls back to its own starter instead of spawning nothing.
        /// </summary>
        public string ResolveEquippedVehicleId(
            PlayerProfileState profile,
            IEnumerable<string> availableVehicleIds)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (availableVehicleIds == null)
                throw new ArgumentNullException(nameof(availableVehicleIds));

            var available = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in availableVehicleIds)
            {
                if (PlayerProfilePolicy.IsTransportSafeVehicleId(id))
                    available.Add(id);
            }

            if (available.Contains(profile.EquippedVehicleId))
                return profile.EquippedVehicleId;
            for (var index = 0; index < profile.OwnedVehicleIds.Count; index++)
            {
                var owned = profile.OwnedVehicleIds[index];
                if (available.Contains(owned))
                    return owned;
            }
            return null;
        }

        private static RewardClaimResult Grant(
            PlayerProfileState profile,
            string claimId,
            long coins,
            long spirit,
            string unlockVehicleId)
        {
            var nextCoins = Math.Min(PlayerProfileState.MaxCoins, profile.Coins + coins);
            var nextSpirit = Math.Min(PlayerProfileState.MaxSpirit, profile.Spirit + spirit);
            var wasCapped = nextCoins != profile.Coins + coins ||
                            nextSpirit != profile.Spirit + spirit;

            var owned = new List<string>(profile.OwnedVehicleIds);
            string newlyUnlocked = null;
            if (unlockVehicleId != null && !profile.OwnsVehicle(unlockVehicleId))
            {
                owned.Add(unlockVehicleId);
                newlyUnlocked = unlockVehicleId;
            }

            var claimed = new List<string>(profile.ClaimedRewardIds) { claimId };
            var next = new PlayerProfileState(
                PlayerProfileState.CurrentVersion,
                (int)nextCoins,
                (int)nextSpirit,
                owned,
                profile.EquippedVehicleId,
                claimed);

            return new RewardClaimResult(
                RewardClaimStatus.Granted,
                next,
                claimId,
                (int)(nextCoins - profile.Coins),
                (int)(nextSpirit - profile.Spirit),
                newlyUnlocked,
                wasCapped);
        }

        private static RewardClaimResult NoGrant(
            RewardClaimStatus status,
            PlayerProfileState profile,
            string claimId)
        {
            return new RewardClaimResult(status, profile, claimId, 0, 0, null, false);
        }

        private static long ScaleCoins(long baseCoins, double rewardMultiplier)
        {
            var scaled = (decimal)baseCoins * (decimal)rewardMultiplier;
            var rounded = decimal.Round(scaled, 0, MidpointRounding.AwayFromZero);
            return decimal.ToInt64(rounded);
        }

        private static void ValidateMultiplier(double rewardMultiplier)
        {
            if (double.IsNaN(rewardMultiplier) ||
                double.IsInfinity(rewardMultiplier) ||
                rewardMultiplier < PlayerProfilePolicy.MinimumRewardMultiplier ||
                rewardMultiplier > PlayerProfilePolicy.MaximumRewardMultiplier)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rewardMultiplier),
                    "Reward multiplier must be finite and within [1, 5].");
            }
        }
    }
}
