using System;

namespace Afareet.Progression
{
    /// <summary>
    /// The stage-unlock economy in one pure place (no UnityEngine):
    /// position rewards, first-finish / new-best-star bonuses, and the
    /// races-to-unlock simulation the EditMode tests assert against.
    /// PlayerProfileStore delegates its reward tables here so the
    /// numbers the tests simulate are the numbers the game grants.
    ///
    /// Playtest rebalance (stage 2 showed 800 coins / 2 stars while a
    /// 4th-place race paid 60 coins and 0 stars — a 14-race grind or
    /// a paywall feel). Design rules now:
    ///  - The star path is the free path and stage 2 opens on ONE
    ///    star (a single 3rd place), so a good first race unlocks it.
    ///  - The coin path is early access, priced so 1 good race or
    ///    2 poor races afford stage 2, with later stages aspirational
    ///    but reachable in a session or two, helped by daily/cup pay.
    ///  - Finishing a stage for the first time and improving its
    ///    best stars pay bonuses, so progression itself funds the
    ///    next unlock instead of replay farming.
    ///  - Every gate only moved DOWN versus the shipped values and
    ///    purchased unlocks persist, so existing saves can never be
    ///    locked out of a stage they already had (grandfathering is
    ///    structural, and asserted in tests).
    ///
    /// Table (stars / coins): Cairo Night 0/0, Nile Corniche 1/400,
    /// Downtown 4/1000, Giza 7/2000, Ring Road 10/3000.
    /// Position pay (coins/spirit/stars): 1st 320/5/3, 2nd 240/3/2,
    /// 3rd 160/2/1, 4th+ 100/1/0. First finish on a stage +200
    /// coins once; each new best star on a stage +40 coins.
    /// Career-node first-clear, mode, cup and daily payouts are
    /// extra on top and only shorten these paths.
    /// </summary>
    public static class StageEconomyPolicy
    {
        public const int FirstFinishBonusCoins = 200;
        public const int NewBestStarBonusCoins = 40;

        public static int StarsForPosition(int position) =>
            position <= 1 ? 3 : position == 2 ? 2 : position == 3 ? 1 : 0;

        public static int RaceCoinsForPosition(int position) =>
            position <= 1 ? 320 : position == 2 ? 240 : position == 3 ? 160 : 100;

        public static int RaceSpiritForPosition(int position) =>
            position <= 1 ? 5 : position == 2 ? 3 : position == 3 ? 2 : 1;

        /// <summary>Bonus for one recorded stage result: first-ever
        /// finish on the stage, plus per-new-best-star. The caller
        /// grants it through the idempotent claim ledger and adds it
        /// to the results-screen earnings, so display == grant.</summary>
        public static int StageResultBonusCoins(int runsBefore, int newBestStars)
        {
            var bonus = runsBefore <= 0 ? FirstFinishBonusCoins : 0;
            bonus += Math.Max(0, Math.Min(3, newBestStars)) *
                     NewBestStarBonusCoins;
            return bonus;
        }

        /// <summary>Claim id for a stage-result bonus. First-finish
        /// and star-improvement claims are separate so a replay that
        /// improves stars still pays, and neither can double-pay.</summary>
        public static string StageBonusClaimId(
            string stageId, int runsBefore, int newBestStars, int bestStarsAfter)
        {
            if (runsBefore <= 0)
                return "stagefirst:" + stageId + ":stars" +
                       Math.Max(0, Math.Min(3, bestStarsAfter));
            return "stagebest:" + stageId + ":stars" +
                   Math.Max(0, Math.Min(3, bestStarsAfter));
        }

        /// <summary>
        /// Races needed to unlock <paramref name="target"/> for a
        /// player who finishes every race in
        /// <paramref name="position"/> on the best stage they have
        /// open, starting from an empty wallet/save, spending on the
        /// unlock as soon as either path (stars or coins) opens it.
        /// Counts only position pay + stage bonuses (no career-node
        /// first-clear, mode, cup or daily money), so it is the
        /// pessimistic bound. Returns -1 if not unlocked within
        /// <paramref name="maxRaces"/>.
        /// </summary>
        public static int RacesToUnlock(
            StageDefinition target, int position, int maxRaces = 200)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var state = StageCareerState.Empty();
            var wallet = 0;
            for (var race = 1; race <= maxRaces; race++)
            {
                // A progressing player buys intermediate stages when
                // affordable (spending the wallet), then races the
                // highest stage they have open.
                state = BuyAffordableStages(state, ref wallet, target);
                var stage = BestOpenStage(state);
                var runsBefore = state.RunsFor(stage.Id);
                state = state.RecordResult(
                    stage.Id, position, StarsForPosition(position),
                    out var newBestStars);
                wallet += RaceCoinsForPosition(position) +
                          StageResultBonusCoins(runsBefore, newBestStars);

                var totalStars = state.TotalBestStars;
                if (StageUnlockPolicy.IsUnlocked(target, totalStars, state))
                    return race;
                if (wallet >= target.UnlockCoins && target.UnlockCoins > 0)
                    return race; // buys it with this race's earnings
            }
            return -1;
        }

        private static StageCareerState BuyAffordableStages(
            StageCareerState state, ref int wallet, StageDefinition target)
        {
            foreach (var stage in StageRegistry.All)
            {
                if (stage.Id == target.Id)
                    continue;
                if (!StageUnlockPolicy.IsUnlocked(
                        stage, state.TotalBestStars, state) &&
                    stage.UnlockCoins > 0 && wallet >= stage.UnlockCoins)
                {
                    wallet -= stage.UnlockCoins;
                    state = state.WithPurchased(stage.Id);
                }
            }
            return state;
        }

        private static StageDefinition BestOpenStage(StageCareerState state)
        {
            var best = StageRegistry.Default;
            foreach (var stage in StageRegistry.All)
            {
                if (StageUnlockPolicy.IsUnlocked(
                        stage, state.TotalBestStars, state))
                    best = stage;
            }
            return best;
        }
    }
}
