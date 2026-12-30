using System;
using Afareet.Progression;
using UnityEngine;

namespace Afareet.CareerRuntime
{
    /// <summary>Outcome of recording one stage result, for UI/log display.</summary>
    public sealed class StageResultSummary
    {
        public string StageId { get; }
        public int Position { get; }
        public int StarsEarned { get; }
        public int NewBestStars { get; }
        public int BestStars { get; }
        public int TotalStarsForUnlock { get; }
        /// <summary>First-finish / new-best-star bonus actually
        /// granted for this result (0 if already claimed). The
        /// results screen adds this to its earnings display so the
        /// number shown always equals the number granted.</summary>
        public int BonusCoinsGranted { get; }

        public StageResultSummary(
            string stageId, int position, int starsEarned, int newBestStars,
            int bestStars, int totalStarsForUnlock, int bonusCoinsGranted = 0)
        {
            StageId = stageId;
            Position = position;
            StarsEarned = starsEarned;
            NewBestStars = newBestStars;
            BestStars = bestStars;
            TotalStarsForUnlock = totalStarsForUnlock;
            BonusCoinsGranted = bonusCoinsGranted;
        }
    }

    /// <summary>
    /// Runtime owner of per-stage career state (unlocks bought with coins,
    /// best stars/position per stage, last selected stage), following the
    /// PlayerProfileStore pattern: one additive PlayerPrefs key, fail-safe
    /// load (a save we cannot read is preserved, never overwritten), and
    /// pure rules delegated to Afareet.Progression.
    ///
    /// The key is new (afareet.stages.v1): existing profile/career saves
    /// from before stages existed load unchanged and simply start with
    /// stage 1 selected and nothing purchased.
    /// </summary>
    public static class StageCareerStore
    {
        public const string StagesPlayerPrefsKey = "afareet.stages.v1";

        private static bool loaded;
        private static bool saveBlocked;
        private static StageCareerState state;

        public static StageCareerState State
        {
            get { EnsureLoaded(); return state; }
        }

        /// <summary>Last selected stage, or stage 1 when none/invalid.</summary>
        public static StageDefinition SelectedStage =>
            StageRegistry.FindOrDefault(State.SelectedStageId);

        /// <summary>Stars counted toward stage gates (see StageUnlockPolicy).</summary>
        public static int TotalStarsForUnlock =>
            StageUnlockPolicy.TotalStarsForUnlock(
                PlayerProfileStore.Career.Stars, State);

        public static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            try
            {
                var loadedStages = SaveGuard.Load(StagesPlayerPrefsKey);
                if (loadedStages.RecoveredFromCorruption &&
                    !loadedStages.HasPayload)
                    throw new FormatException("Stage save unrecoverable.");
                state = StageCareerCodec.Decode(
                    loadedStages.Payload ?? string.Empty);
            }
            catch (Exception exception)
            {
                // Codec is tolerant by design; this guards only against the
                // unexpected. Preserve the unreadable save like the profile
                // store does instead of wiping stage progress.
                saveBlocked = true;
                state = StageCareerState.Empty();
                Debug.LogWarning(
                    $"AFAREET_STAGES_LOAD_BLOCKED reason={exception.GetType().Name} " +
                    "session=empty save=preserved verified=false");
            }
        }

        public static void Save()
        {
            EnsureLoaded();
            if (!saveBlocked)
                SaveGuard.Store(StagesPlayerPrefsKey, StageCareerCodec.Encode(state));
            PlayerPrefs.Save();
        }

        public static bool IsUnlocked(StageDefinition definition) =>
            StageUnlockPolicy.IsUnlocked(definition, TotalStarsForUnlock, State);

        public static bool CanPurchase(StageDefinition definition) =>
            StageUnlockPolicy.CanPurchase(
                definition, TotalStarsForUnlock, PlayerProfileStore.Profile.Coins, State);

        /// <summary>
        /// Selects a stage for the next race. Locked stages are refused
        /// (returns false, selection unchanged) so UI bugs cannot start a
        /// race the player has not unlocked.
        /// </summary>
        public static bool TrySelectStage(string stageId)
        {
            EnsureLoaded();
            var definition = StageRegistry.Find(stageId);
            if (definition == null || !IsUnlocked(definition))
                return false;
            state = state.WithSelectedStage(definition.Id);
            Save();
            return true;
        }

        /// <summary>
        /// Buys a stage unlock with coins through the profile wallet.
        /// Atomic from the player's view: coins are spent only when the
        /// purchase is recorded, and both saves persist together. Returns
        /// false (nothing spent) when already unlocked or unaffordable.
        /// </summary>
        public static bool TryPurchaseStage(string stageId)
        {
            EnsureLoaded();
            // Stage save unwritable: coins would be spent (persisted
            // wallet) for an unlock that vanishes on restart.
            if (saveBlocked)
                return false;
            var definition = StageRegistry.Find(stageId);
            if (definition == null || !CanPurchase(definition))
                return false;
            if (!PlayerProfileStore.TrySpendCoins(definition.UnlockCoins))
                return false;
            state = state.WithPurchased(definition.Id);
            Save();
            Debug.Log(
                $"AFAREET_STAGE_UNLOCKED stage={definition.Id} " +
                $"coins=-{definition.UnlockCoins} " +
                $"wallet={PlayerProfileStore.Profile.Coins} verified=false");
            return true;
        }

        /// <summary>
        /// Records a finished race against its stage (best stars/position,
        /// run count) and persists. Stars use the same position mapping as
        /// career settlement so both ledgers agree.
        /// </summary>
        public static StageResultSummary RecordStageResult(string stageId, int position)
        {
            EnsureLoaded();
            var definition = StageRegistry.FindOrDefault(stageId);
            var stars = PlayerProfileStore.StarsForPosition(position);
            var runsBefore = state.RunsFor(definition.Id);
            state = state.RecordResult(definition.Id, position, stars, out var newBestStars);
            Save();
            // Progression bonus (first finish / new best stars),
            // granted through the same idempotent claim ledger as
            // every other payout. Existing saves simply have no
            // claim yet, so their next finish on a stage collects
            // the star-improvement part; nothing is taken away.
            var bonus = StageEconomyPolicy.StageResultBonusCoins(
                runsBefore, newBestStars);
            var bonusGranted = 0;
            if (bonus > 0 && PlayerProfileStore.TryGrantBonus(
                    StageEconomyPolicy.StageBonusClaimId(
                        definition.Id, runsBefore, newBestStars,
                        state.BestStarsFor(definition.Id)),
                    bonus, 0))
                bonusGranted = bonus;
            return new StageResultSummary(
                definition.Id, position, stars, newBestStars,
                state.BestStarsFor(definition.Id), TotalStarsForUnlock,
                bonusGranted);
        }
    }
}
