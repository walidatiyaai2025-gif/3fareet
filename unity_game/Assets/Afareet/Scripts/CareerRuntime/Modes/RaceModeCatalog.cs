using System;
using System.Collections.Generic;
using Afareet.Progression;

namespace Afareet.CareerRuntime.Modes
{
    /// <summary>The five race modes playable on every stage.</summary>
    public enum RaceModeId
    {
        Sprint,
        Circuit,
        TimeTrial,
        Drift,
        Elimination
    }

    /// <summary>
    /// Immutable definition of one race mode. All names/descriptions are
    /// original Afareet copy (Arabic + English); no third-party game UI,
    /// branding or assets are referenced anywhere in the modes system.
    ///
    /// How each mode maps onto the existing race flow (one ordered
    /// checkpoint loop, RaceDirector + OneLapRaceTracker):
    /// - Sprint:      1 lap vs 3 rivals, faster rivals, denser traffic.
    /// - Circuit:     3 laps vs 3 rivals (multi-lap lap tracker).
    /// - TimeTrial:   1 lap solo against a par time derived from the
    ///                stage's real route length; medal sets the position.
    /// - Drift:       1 lap solo score attack; drift score vs a target
    ///                derived from route length sets the position.
    /// - Elimination: 3 laps vs 3 rivals; every interval the last-placed
    ///                racer still running is eliminated.
    /// </summary>
    public sealed class RaceModeDefinition
    {
        public RaceModeId Id { get; }
        public string Key { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        public string ArabicDescription { get; }
        public string EnglishDescription { get; }
        public int Laps { get; }
        public int RivalCount { get; }
        public float RivalPaceScale { get; }
        public float TrafficScale { get; }

        /// <summary>Multiplier on the base position coin reward
        /// (320/240/160/100). The part above 1.0 is paid as a mode bonus
        /// on top of the normal settlement, never instead of it.</summary>
        public double RewardMultiplier { get; }

        public RaceModeDefinition(
            RaceModeId id, string key, string arabicName, string englishName,
            string arabicDescription, string englishDescription,
            int laps, int rivalCount, float rivalPaceScale, float trafficScale,
            double rewardMultiplier)
        {
            Id = id;
            Key = key;
            ArabicName = arabicName;
            EnglishName = englishName;
            ArabicDescription = arabicDescription;
            EnglishDescription = englishDescription;
            Laps = Math.Max(1, laps);
            RivalCount = Math.Max(0, rivalCount);
            RivalPaceScale = rivalPaceScale;
            TrafficScale = trafficScale;
            RewardMultiplier = rewardMultiplier;
        }

        public string DisplayName(bool arabic) => arabic ? ArabicName : EnglishName;
        public string Description(bool arabic) =>
            arabic ? ArabicDescription : EnglishDescription;
        public bool IsSolo => RivalCount == 0;
    }

    public static class RaceModeCatalog
    {
        public const string SprintKey = "sprint";
        public const string CircuitKey = "circuit";
        public const string TimeTrialKey = "time_trial";
        public const string DriftKey = "drift";
        public const string EliminationKey = "elimination";

        /// <summary>Seconds between eliminations in Elimination mode.</summary>
        public const float EliminationIntervalSeconds = 22f;

        public static readonly IReadOnlyList<RaceModeDefinition> All = new[]
        {
            new RaceModeDefinition(
                RaceModeId.Sprint, SprintKey,
                "سباق خاطف", "SPRINT",
                "لفة واحدة ضد ٣ منافسين وسط زحمة القاهرة",
                "One flat-out lap against 3 rivals in heavy traffic",
                laps: 1, rivalCount: 3, rivalPaceScale: 1.05f,
                trafficScale: 1.15f, rewardMultiplier: 1.0d),
            new RaceModeDefinition(
                RaceModeId.Circuit, CircuitKey,
                "بطولة اللفات", "CIRCUIT",
                "٣ لفات كاملة ضد ٣ منافسين — النفس الطويل يكسب",
                "Three full laps against 3 rivals — consistency wins",
                laps: 3, rivalCount: 3, rivalPaceScale: 1.0f,
                trafficScale: 0.8f, rewardMultiplier: 1.6d),
            new RaceModeDefinition(
                RaceModeId.TimeTrial, TimeTrialKey,
                "ضد الساعة", "TIME TRIAL",
                "لوحدك ضد الوقت — اكسر الزمن المستهدف وخد الذهبية",
                "Solo against the clock — beat par time for gold",
                laps: 1, rivalCount: 0, rivalPaceScale: 1f,
                trafficScale: 0.35f, rewardMultiplier: 1.2d),
            new RaceModeDefinition(
                RaceModeId.Drift, DriftKey,
                "ملك الدريفت", "DRIFT KING",
                "اجمع نقاط الدريفت وحقق الهدف قبل خط النهاية",
                "Chain drifts and hit the score target before the finish",
                laps: 1, rivalCount: 0, rivalPaceScale: 1f,
                trafficScale: 0.5f, rewardMultiplier: 1.3d),
            new RaceModeDefinition(
                RaceModeId.Elimination, EliminationKey,
                "الإقصاء", "ELIMINATION",
                "كل ٢٢ ثانية آخر واحد بيخرج — متبقاش الأخير",
                "Every 22s the last racer is out — don't be last",
                laps: 3, rivalCount: 3, rivalPaceScale: 1.02f,
                trafficScale: 0.7f, rewardMultiplier: 1.5d),
        };

        public static RaceModeDefinition Default => All[0];

        public static RaceModeDefinition Find(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            for (var i = 0; i < All.Count; i++)
                if (StringComparer.Ordinal.Equals(All[i].Key, key))
                    return All[i];
            return null;
        }

        public static RaceModeDefinition FindOrDefault(string key) =>
            Find(key) ?? Default;

        /// <summary>
        /// Every mode is offered on every stage (5 modes x 5 stages = 25
        /// events). Stage unlock gating stays with StageCareerStore for
        /// free play; championship cups and the daily event may send the
        /// player to a stage they have not unlocked yet without unlocking
        /// it permanently.
        /// </summary>
        public static bool IsAvailableOn(RaceModeDefinition mode, StageDefinition stage) =>
            mode != null && stage != null;
    }
}
