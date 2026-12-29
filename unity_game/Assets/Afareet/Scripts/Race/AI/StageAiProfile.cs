namespace Afareet.Race.AI
{
    /// <summary>
    /// Per-stage AI tuning keyed by the stage-id strings from StageRegistry
    /// (Afareet.Progression). The Race assembly does not reference
    /// Progression, so the pace-scale / traffic-density values below MIRROR
    /// StageRegistry and the road widths mirror the stage builders
    /// (CairoTrackBuilder 14 m, NileCornicheStage 14 m, DowntownStage 14 m,
    /// GizaStage 14 m, RingRoadStage 18 m). If StageRegistry values change,
    /// update this table in the same commit; the EditMode tests pin the
    /// current numbers so drift is visible.
    /// </summary>
    public readonly struct StageAiProfile
    {
        public string StageId { get; }
        /// <summary>Half the drivable road width in metres.</summary>
        public float RoadHalfWidthMeters { get; }
        /// <summary>Mirror of StageDefinition.RivalPaceScale.</summary>
        public float RivalPaceScale { get; }
        /// <summary>Mirror of StageDefinition.TrafficDensity.</summary>
        public float TrafficDensity { get; }
        /// <summary>How much of the road the racing line may use on this stage
        /// (tight stages keep rivals off the walls).</summary>
        public float ApexUsage01 { get; }
        /// <summary>Multiplier on corner target speeds (fast open stages &gt; 1).</summary>
        public float CornerSpeedBias { get; }
        /// <summary>Multiplier on mistake rate from stage hazards
        /// (dense traffic / tight walls &gt; 1).</summary>
        public float MistakeEnvironmentScale { get; }

        public StageAiProfile(
            string stageId, float roadHalfWidthMeters, float rivalPaceScale,
            float trafficDensity, float apexUsage01, float cornerSpeedBias,
            float mistakeEnvironmentScale)
        {
            StageId = string.IsNullOrWhiteSpace(stageId) ? CairoNightId : stageId;
            RoadHalfWidthMeters = AiMath.Clamp(roadHalfWidthMeters, 3f, 14f);
            RivalPaceScale = AiMath.Clamp(rivalPaceScale, 0.85f, 1.15f);
            TrafficDensity = AiMath.Clamp(trafficDensity, 0.3f, 1.6f);
            ApexUsage01 = AiMath.Clamp01(apexUsage01);
            CornerSpeedBias = AiMath.Clamp(cornerSpeedBias, 0.7f, 1.3f);
            MistakeEnvironmentScale = AiMath.Clamp(mistakeEnvironmentScale, 0.4f, 2f);
        }

        public const string CairoNightId = "cairo_night";
        public const string NileCornicheId = "nile_corniche";
        public const string DowntownId = "downtown";
        public const string GizaId = "giza";
        public const string RingRoadId = "ring_road";

        public static readonly string[] AllStageIds =
        {
            CairoNightId, NileCornicheId, DowntownId, GizaId, RingRoadId
        };

        /// <summary>Profile for a stage id; unknown ids fall back to the
        /// Cairo Night defaults (keeping the requested id for logging).</summary>
        public static StageAiProfile ForStageId(string stageId)
        {
            switch (stageId)
            {
                case NileCornicheId:
                    // Flowing riverside sweepers, light traffic: rivals use
                    // the road and carry corner speed.
                    return new StageAiProfile(stageId, 7f, 1.03f, 0.80f,
                        apexUsage01: 0.92f, cornerSpeedBias: 1.05f,
                        mistakeEnvironmentScale: 0.85f);
                case DowntownId:
                    // Tight grid, heaviest street traffic: keep rivals off
                    // the walls and expect more small errors.
                    return new StageAiProfile(stageId, 7f, 1.06f, 1.30f,
                        apexUsage01: 0.78f, cornerSpeedBias: 0.94f,
                        mistakeEnvironmentScale: 1.30f);
                case GizaId:
                    // Open plateau road, light traffic, sand shoulders:
                    // full line usage, slightly cautious corner speeds.
                    return new StageAiProfile(stageId, 7f, 1.06f, 0.70f,
                        apexUsage01: 0.95f, cornerSpeedBias: 0.98f,
                        mistakeEnvironmentScale: 0.90f);
                case RingRoadId:
                    // Wide elevated expressway, dense fast traffic: biggest
                    // lines and corner speeds, traffic is the hazard.
                    return new StageAiProfile(stageId, 9f, 1.10f, 1.50f,
                        apexUsage01: 0.90f, cornerSpeedBias: 1.12f,
                        mistakeEnvironmentScale: 1.15f);
                case CairoNightId:
                default:
                    return new StageAiProfile(
                        string.IsNullOrWhiteSpace(stageId) ? CairoNightId : stageId,
                        7f, 1.00f, 1.00f,
                        apexUsage01: 0.85f, cornerSpeedBias: 1.00f,
                        mistakeEnvironmentScale: 1.00f);
            }
        }

        /// <summary>Copy with a caller-supplied pace scale (drop-in path for
        /// the existing Configure(waypoints, index, paceScale) contract,
        /// where bootstrap already resolved StageRegistry's scale).</summary>
        public StageAiProfile WithPaceScale(float rivalPaceScale) =>
            new StageAiProfile(StageId, RoadHalfWidthMeters, rivalPaceScale,
                TrafficDensity, ApexUsage01, CornerSpeedBias,
                MistakeEnvironmentScale);
    }
}
