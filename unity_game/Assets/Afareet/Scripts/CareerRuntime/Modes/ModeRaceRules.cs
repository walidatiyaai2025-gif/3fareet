using System;
using System.Collections.Generic;
using Afareet.Progression;

namespace Afareet.CareerRuntime.Modes
{
    /// <summary>
    /// Pure mode rules: par times, drift targets/scoring, elimination
    /// decisions, championship cups, the daily event and economy maths.
    /// No UnityEngine dependency so EditMode tests cover all of it.
    ///
    /// Economy balance (coins): base position reward is
    /// 320/240/160/100 (+5/3/2/1 spirit; StageEconomyPolicy, which
    /// also owns stage gates and first-finish/star bonuses). Longer/
    /// harder modes pay a bonus on top: mode multiplier 1.0-1.6 plus
    /// +8% per stage difficulty step above 1, so a Circuit win on
    /// Ring Road (difficulty 4) pays 320 + round(320*(0.6+0.24)) =
    /// 589 total, while a Sprint win on Cairo Night pays the plain
    /// 320. First garage upgrade costs 200-250 (one win), a full
    /// maxed car costs ~38k (a long-term sink), paints 300-1800,
    /// daily event 250+streak, cup completion 800-2000.
    /// </summary>
    public static class ModeRaceRules
    {
        // ---- Time trial -------------------------------------------------

        /// <summary>
        /// Par (gold) time for a route. Average speed demanded falls as
        /// stage difficulty rises (tighter corners / more traffic), from
        /// ~94 km/h on difficulty 1 to ~76 km/h on difficulty 5.
        /// </summary>
        public static float ParTimeSeconds(float routeLengthMeters, int difficulty)
        {
            var length = Math.Max(100f, routeLengthMeters);
            var averageSpeed = 26f - ClampDifficulty(difficulty) * 1.25f;
            return length / Math.Max(12f, averageSpeed);
        }

        /// <summary>Medal position: gold 1, silver 2, bronze 3, else 4.
        /// Feeds the normal stars/coins settlement unchanged.</summary>
        public static int TimeTrialPosition(float finishSeconds, float parSeconds)
        {
            if (parSeconds <= 0f || finishSeconds < 0f)
                return 4;
            if (finishSeconds <= parSeconds) return 1;
            if (finishSeconds <= parSeconds * 1.15f) return 2;
            if (finishSeconds <= parSeconds * 1.35f) return 3;
            return 4;
        }

        // ---- Drift ------------------------------------------------------

        /// <summary>Score target for a route, scaled by difficulty.</summary>
        public static int DriftTargetScore(float routeLengthMeters, int difficulty)
        {
            var length = Math.Max(100f, routeLengthMeters);
            var perMeter = 1.6f + 0.3f * ClampDifficulty(difficulty);
            return (int)Math.Round(length * perMeter);
        }

        /// <summary>
        /// Points earned in one tick while drifting. Chain multiplier
        /// grows the longer a single drift is held (1x to 3x over ~4s)
        /// and resets when the drift ends, rewarding held slides.
        /// </summary>
        public static float DriftScoreTick(
            float speedKph, float driftHeldSeconds, float deltaSeconds)
        {
            if (deltaSeconds <= 0f || speedKph < 25f)
                return 0f;
            var chain = 1f + Math.Min(2f, Math.Max(0f, driftHeldSeconds) * 0.5f);
            return Math.Abs(speedKph) * 2.2f * chain * deltaSeconds;
        }

        public static int DriftPosition(float score, int targetScore)
        {
            if (targetScore <= 0)
                return 4;
            var ratio = score / targetScore;
            if (ratio >= 1f) return 1;
            if (ratio >= 0.7f) return 2;
            if (ratio >= 0.45f) return 3;
            return 4;
        }

        // ---- Elimination ------------------------------------------------

        /// <summary>
        /// Index (into the caller's racer list, 0 = player) of the racer
        /// to eliminate: the worst-ranked racer still alive. Returns -1
        /// when fewer than two racers are alive (nothing to eliminate).
        /// positions[i] is racer i's current race position (1 = leading).
        /// </summary>
        public static int EliminationVictimIndex(
            IReadOnlyList<int> positions, IReadOnlyList<bool> alive)
        {
            if (positions == null || alive == null)
                return -1;
            var aliveCount = 0;
            var victim = -1;
            var worstPosition = -1;
            for (var i = 0; i < positions.Count && i < alive.Count; i++)
            {
                if (!alive[i])
                    continue;
                aliveCount++;
                if (positions[i] > worstPosition)
                {
                    worstPosition = positions[i];
                    victim = i;
                }
            }
            return aliveCount >= 2 ? victim : -1;
        }

        // ---- Rewards ----------------------------------------------------

        /// <summary>
        /// Extra coins paid on top of the base position reward for mode
        /// length/difficulty. Sprint on difficulty 1 pays 0 extra, so the
        /// original economy is untouched for the original race.
        /// </summary>
        public static int ModeBonusCoins(
            RaceModeDefinition mode, StageDefinition stage, int position)
        {
            if (mode == null || stage == null)
                return 0;
            var baseCoins = PlayerProfileStore.RaceCoinsForPosition(position);
            var extra = (mode.RewardMultiplier - 1d)
                        + 0.08d * (ClampDifficulty(stage.Difficulty) - 1);
            if (extra <= 0d)
                return 0;
            return (int)Math.Round(baseCoins * extra, MidpointRounding.AwayFromZero);
        }

        /// <summary>Extra spirit for winning the long modes.</summary>
        public static int ModeBonusSpirit(RaceModeDefinition mode, int position) =>
            position <= 1 && mode != null &&
            (mode.Id == RaceModeId.Circuit || mode.Id == RaceModeId.Elimination)
                ? 2
                : 0;

        public static int ClampDifficulty(int difficulty) =>
            Math.Max(1, Math.Min(5, difficulty));
    }

    /// <summary>One championship cup: an ordered list of stage+mode races.</summary>
    public sealed class ChampionshipCup
    {
        public string Id { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        public IReadOnlyList<CupRace> Races { get; }
        public int CompletionCoins { get; }
        public int CompletionSpirit { get; }

        public ChampionshipCup(
            string id, string arabicName, string englishName,
            CupRace[] races, int completionCoins, int completionSpirit)
        {
            Id = id;
            ArabicName = arabicName;
            EnglishName = englishName;
            Races = races;
            CompletionCoins = completionCoins;
            CompletionSpirit = completionSpirit;
        }

        public string DisplayName(bool arabic) => arabic ? ArabicName : EnglishName;
    }

    public readonly struct CupRace
    {
        public string StageId { get; }
        public string ModeKey { get; }

        public CupRace(string stageId, string modeKey)
        {
            StageId = stageId;
            ModeKey = modeKey;
        }
    }

    public static class ChampionshipCatalog
    {
        /// <summary>Championship points by finishing position.</summary>
        public static int PointsForPosition(int position) =>
            position <= 1 ? 10 : position == 2 ? 7 : position == 3 ? 4 : 2;

        public static readonly IReadOnlyList<ChampionshipCup> All = new[]
        {
            new ChampionshipCup(
                "cairo_cup", "كأس القاهرة", "CAIRO CUP",
                new[]
                {
                    new CupRace(StageRegistry.CairoNightId, RaceModeCatalog.SprintKey),
                    new CupRace(StageRegistry.DowntownId, RaceModeCatalog.CircuitKey),
                    new CupRace(StageRegistry.NileCornicheId, RaceModeCatalog.DriftKey),
                },
                completionCoins: 800, completionSpirit: 6),
            new ChampionshipCup(
                "pharaoh_cup", "كأس الفراعنة", "PHARAOH CUP",
                new[]
                {
                    new CupRace(StageRegistry.GizaId, RaceModeCatalog.CircuitKey),
                    new CupRace(StageRegistry.DowntownId, RaceModeCatalog.EliminationKey),
                    new CupRace(StageRegistry.RingRoadId, RaceModeCatalog.SprintKey),
                },
                completionCoins: 1200, completionSpirit: 9),
            new ChampionshipCup(
                "afareet_cup", "كأس العفاريت", "AFAREET CUP",
                new[]
                {
                    new CupRace(StageRegistry.CairoNightId, RaceModeCatalog.EliminationKey),
                    new CupRace(StageRegistry.NileCornicheId, RaceModeCatalog.TimeTrialKey),
                    new CupRace(StageRegistry.DowntownId, RaceModeCatalog.DriftKey),
                    new CupRace(StageRegistry.GizaId, RaceModeCatalog.SprintKey),
                    new CupRace(StageRegistry.RingRoadId, RaceModeCatalog.CircuitKey),
                },
                completionCoins: 2000, completionSpirit: 15),
        };

        public static ChampionshipCup Find(string cupId)
        {
            if (string.IsNullOrWhiteSpace(cupId))
                return null;
            for (var i = 0; i < All.Count; i++)
                if (StringComparer.Ordinal.Equals(All[i].Id, cupId))
                    return All[i];
            return null;
        }
    }

    /// <summary>
    /// Deterministic daily event: the same stage+mode for everyone on a
    /// given UTC date, rotating through all 25 combinations. Completing
    /// it pays a once-per-day bonus with a streak kicker.
    /// </summary>
    public static class DailyEventRules
    {
        public const int BaseRewardCoins = 250;
        public const int RewardSpirit = 3;
        public const int StreakBonusPerDay = 50;
        public const int MaxStreakBonusDays = 6;

        public static string DateKey(DateTime utcDate) =>
            utcDate.ToString("yyyyMMdd");

        public static void EventForDate(
            DateTime utcDate, out StageDefinition stage, out RaceModeDefinition mode)
        {
            var dayNumber = (int)(utcDate.Date - new DateTime(2026, 1, 1)).TotalDays;
            var combo = ((dayNumber % 25) + 25) % 25;
            stage = StageRegistry.All[combo % StageRegistry.All.Count];
            mode = RaceModeCatalog.All[combo / StageRegistry.All.Count];
        }

        public static int RewardCoinsForStreak(int streakDays) =>
            BaseRewardCoins
            + StreakBonusPerDay * Math.Max(0, Math.Min(MaxStreakBonusDays, streakDays - 1));
    }
}
