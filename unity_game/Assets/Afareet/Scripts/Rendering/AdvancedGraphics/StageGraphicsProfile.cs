using System;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Per-stage advanced-graphics wiring values: where the planar
    /// reflection plane sits, how wet the road material is, and whether
    /// the road uses the wet-road PBR set. Pure (no UnityEngine) so
    /// EditMode tests pin every stage. Weather truth matches
    /// PostFxPolicy.DefaultWeatherForStage: Corniche + Downtown wet,
    /// Ring Road rain, Cairo Night + Giza dry.
    /// </summary>
    public readonly struct StageGraphicsProfile
    {
        public StageGraphicsProfile(string stageId, float reflectionPlaneY,
            float roadWetness, bool wetRoadSurface)
        {
            StageId = stageId;
            ReflectionPlaneY = reflectionPlaneY;
            RoadWetness = roadWetness;
            WetRoadSurface = wetRoadSurface;
        }

        public string StageId { get; }
        /// <summary>World Y of the planar-reflection plane (road 0,
        /// Nile water level on the Corniche).</summary>
        public float ReflectionPlaneY { get; }
        /// <summary>Afareet/Pbr _Wetness for the stage road material.</summary>
        public float RoadWetness { get; }
        /// <summary>True: WetRoad PBR set; false: dry Asphalt set.</summary>
        public bool WetRoadSurface { get; }
    }

    /// <summary>
    /// How the advanced bloom/ACES/LUT grade folds into the single post
    /// owner (AfareetPostFxPass). The owner keeps its per-stage grade,
    /// weather modifiers, speed lines and flash; these values only scale
    /// its bloom and blend in ACES tonemapping + the procedural LUT, so
    /// exposure/saturation/contrast are never applied twice.
    /// </summary>
    public readonly struct AdvancedPostMerge
    {
        public AdvancedPostMerge(float acesAmount, float lutAmount,
            float bloomIntensityScale, float bloomThresholdOffset, float filmGrain)
        {
            AcesAmount = acesAmount;
            LutAmount = lutAmount;
            BloomIntensityScale = bloomIntensityScale;
            BloomThresholdOffset = bloomThresholdOffset;
            FilmGrain = filmGrain;
        }

        /// <summary>0 = owner grade only, 1 = full ACES filmic curve.</summary>
        public float AcesAmount { get; }
        /// <summary>0 = no LUT, 1 = full procedural LUT grade.</summary>
        public float LutAmount { get; }
        /// <summary>Multiplier on the owner's stage bloom intensity.</summary>
        public float BloomIntensityScale { get; }
        /// <summary>Added to the owner's stage bloom threshold.</summary>
        public float BloomThresholdOffset { get; }
        /// <summary>Advanced-stack grain; the owner still gates it by
        /// its own tier budget / reduced-motion setting.</summary>
        public float FilmGrain { get; }
    }

    /// <summary>
    /// Q4-GRAPHICS-001 per-stage sky/fog contract: fog colour + density
    /// the stage actually renders with, the sky-dome horizon band it
    /// must fade into (EnvironmentDetailPolicy SkyBands[0] mirror), and
    /// whether the stage owns its atmosphere (own LateUpdate applier)
    /// or CairoNightLightingPass owns it. One pinned table so fog vs
    /// horizon drift is a test failure, not a device-video surprise.
    /// Nile is the deliberate exception: violet fog under an orange
    /// dusk horizon band (sun side only; fogging orange everywhere
    /// washed the riverfront), pinned as-is so any change is explicit.
    /// </summary>
    public readonly struct StageLightingProfile
    {
        public StageLightingProfile(string stageId,
            float fogR, float fogG, float fogB, float fogDensity,
            float horizonR, float horizonG, float horizonB,
            bool stageOwnsAtmosphere)
        {
            StageId = stageId;
            FogR = fogR; FogG = fogG; FogB = fogB; FogDensity = fogDensity;
            HorizonR = horizonR; HorizonG = horizonG; HorizonB = horizonB;
            StageOwnsAtmosphere = stageOwnsAtmosphere;
        }
        public string StageId { get; }
        public float FogR { get; }
        public float FogG { get; }
        public float FogB { get; }
        public float FogDensity { get; }
        public float HorizonR { get; }
        public float HorizonG { get; }
        public float HorizonB { get; }
        /// <summary>True: stage applier owns ambient/fog/moon colour and
        /// CairoNightLightingPass must not rewrite it (see
        /// CairoNightLightingPolicy.OwnsHierarchyFor).</summary>
        public bool StageOwnsAtmosphere { get; }
    }

    public static class StageGraphicsProfiles
    {
        public static StageLightingProfile LightingForStage(string stageId) => stageId switch
        {
            // DowntownNightAtmosphere fog / Downtown SkyBands[0].
            "downtown" => new StageLightingProfile(stageId,
                0.16f, 0.15f, 0.30f, 0.0032f, 0.20f, 0.14f, 0.34f, true),
            // NileCorniche atmosphere fog / violet-dusk horizon (above).
            "nile_corniche" => new StageLightingProfile(stageId,
                0.30f, 0.22f, 0.38f, 0.0026f, 0.85f, 0.42f, 0.30f, true),
            // Giza golden-dusk fog / horizon.
            "giza" => new StageLightingProfile(stageId,
                0.86f, 0.55f, 0.32f, 0.0012f, 1.00f, 0.55f, 0.26f, true),
            // Ring Road night: no stage applier, Cairo pass owns it;
            // fog = hero horizon, ring horizon band is near-identical.
            "ring_road" => new StageLightingProfile(stageId,
                0.16f, 0.10f, 0.30f, 0.0028f, 0.15f, 0.11f, 0.30f, false),
            // cairo_night hero + unknown: fog IS the horizon band
            // (CairoNightLightingPolicy.Horizon*).
            _ => new StageLightingProfile("cairo_night",
                0.16f, 0.10f, 0.30f, 0.0028f, 0.16f, 0.10f, 0.30f, false)
        };

        // NileCornicheStage.WaterY. Duplicated as a literal because the
        // Rendering assembly must not reference World (World references
        // Rendering for the prop collector); tests pin the value.
        public const float NileWaterY = -1.2f;

        public static StageGraphicsProfile ForStage(string stageId) => stageId switch
        {
            // Wet promenade road, reflection plane on the river itself.
            "nile_corniche" => new StageGraphicsProfile(stageId, NileWaterY, 0.85f, true),
            // Wet neon streets, plane on the road surface.
            "downtown" => new StageGraphicsProfile(stageId, 0f, 0.80f, true),
            // Rain on the elevated deck: fully wet.
            "ring_road" => new StageGraphicsProfile(stageId, 0f, 1.0f, true),
            // Dry desert plateau.
            "giza" => new StageGraphicsProfile(stageId, 0f, 0f, false),
            // cairo_night + unknown ids: dry neon night default.
            _ => new StageGraphicsProfile("cairo_night", 0f, 0.15f, false)
        };

        /// <summary>
        /// Stage builders route repeated props through GPU instancing
        /// only when this returns true; otherwise they keep their merged
        /// fallback meshes. Low keeps the fallback path (the merged
        /// meshes are already one draw call per material and the Low
        /// budget avoids the per-instance culling pass), and devices
        /// without instancing support always fall back.
        /// </summary>
        public static bool UseInstancing(MobileRenderTier tier, bool supportsInstancing) =>
            supportsInstancing &&
            tier != MobileRenderTier.Low &&
            AdvancedGraphicsPolicy.ForTier(tier).Instancing;

        /// <summary>Merged-post values for a tier + stage. Bloom scale is
        /// normalised against the High/cairo_night baseline (0.85) so the
        /// owner's tuned stage bloom survives roughly intact on High.</summary>
        public static AdvancedPostMerge PostMergeFor(MobileRenderTier tier, string stageId)
        {
            var settings = AdvancedGraphicsPolicy.ForTier(tier);
            var grade = AdvancedGraphicsPolicy.GradeForStage(stageId);
            float aces = tier switch
            {
                MobileRenderTier.Low => 0.45f,
                MobileRenderTier.Mid => 0.75f,
                _ => 1.0f
            };
            float lut = settings.ColorGrading ? aces : 0f;
            float bloomScale = settings.Bloom
                ? Clamp(settings.BloomIntensity * grade.BloomIntensity / 0.85f, 0.35f, 1.25f)
                : 0f;
            float thresholdOffset = settings.Bloom
                ? settings.BloomThreshold - 0.72f
                : 0f;
            return new AdvancedPostMerge(aces, lut, bloomScale,
                thresholdOffset, settings.FilmGrain);
        }

        private static float Clamp(float v, float lo, float hi) =>
            v < lo ? lo : v > hi ? hi : v;
    }
}
