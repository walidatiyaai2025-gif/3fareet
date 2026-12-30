using System;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>One concept-acceptance axis. A stage is NOT "done" until
    /// every axis passes on a device screenshot compared side-by-side
    /// with the concept image (Walid directive 2026-12-30: whole game
    /// and all tracks at 100% of concept quality; no 100% claim without
    /// that screenshot evidence).</summary>
    public enum ConceptAxis
    {
        TealOrangeGrade = 0,
        ExposureReadability = 1,
        FogDepth = 2,
        WetReflections = 3,
        NeonBloomHeadroom = 4,
        UnderglowPresence = 5,
        HudCleanliness = 6,
        FpsTarget = 7,
    }

    /// <summary>Per-stage concept targets for grade/perf. Palette anchors
    /// sampled from the concept: deep teal sky, cyan + magenta neon,
    /// sodium-orange reflections, purple underglow, deep (not grey)
    /// blacks, controlled bloom halos that never blow to white slabs.</summary>
    public readonly struct ConceptStageTarget
    {
        public ConceptStageTarget(
            string stageId, float fogR, float fogG, float fogB,
            float fogDensity, float roadWetnessTarget,
            float reflectionStrengthTarget, float maxEmissiveIntensity,
            float underglowIntensityTarget)
        {
            StageId = stageId;
            FogR = fogR; FogG = fogG; FogB = fogB; FogDensity = fogDensity;
            RoadWetnessTarget = roadWetnessTarget;
            ReflectionStrengthTarget = reflectionStrengthTarget;
            MaxEmissiveIntensity = maxEmissiveIntensity;
            UnderglowIntensityTarget = underglowIntensityTarget;
        }

        public string StageId { get; }
        /// <summary>ExponentialSquared fog colour (teal-blue family).</summary>
        public float FogR { get; } public float FogG { get; } public float FogB { get; }
        public float FogDensity { get; }
        /// <summary>Afareet/Pbr _Wetness the road needs for concept streaks.</summary>
        public float RoadWetnessTarget { get; }
        public float ReflectionStrengthTarget { get; }
        /// <summary>Emissive ceiling: above this, bloom threshold/intensity
        /// in NightGradePolicy blows neon to white instead of haloing.</summary>
        public float MaxEmissiveIntensity { get; }
        public float UnderglowIntensityTarget { get; }
    }

    /// <summary>Budget-side verdict for one stage+tier: which concept
    /// axes the tier budget can even attempt, and which are known gaps
    /// before any screenshot. Screenshot comparison remains the gate.</summary>
    public readonly struct ConceptGapReport
    {
        public ConceptGapReport(string stageId, MobileRenderTier tier,
            bool gradeOk, bool fogOk, bool wetReflectionsOk,
            bool bloomOk, bool underglowOk, bool fpsOk)
        {
            StageId = stageId; Tier = tier;
            GradeOk = gradeOk; FogOk = fogOk;
            WetReflectionsOk = wetReflectionsOk; BloomOk = bloomOk;
            UnderglowOk = underglowOk; FpsOk = fpsOk;
        }

        public string StageId { get; }
        public MobileRenderTier Tier { get; }
        public bool GradeOk { get; }
        public bool FogOk { get; }
        public bool WetReflectionsOk { get; }
        public bool BloomOk { get; }
        public bool UnderglowOk { get; }
        public bool FpsOk { get; }

        /// <summary>Axes the budget cannot reach on this tier (honest
        /// gap list; empty only on High/Ultra by construction).</summary>
        public int GapCount =>
            (GradeOk ? 0 : 1) + (FogOk ? 0 : 1) +
            (WetReflectionsOk ? 0 : 1) + (BloomOk ? 0 : 1) +
            (UnderglowOk ? 0 : 1) + (FpsOk ? 0 : 1);
    }

    public static class ConceptAcceptancePolicy
    {
        // Concept palette anchors (linear-ish display values for review).
        public static readonly (float r, float g, float b) TealSky = (0.02f, 0.16f, 0.22f);
        public static readonly (float r, float g, float b) CyanNeon = (0.05f, 0.85f, 0.95f);
        public static readonly (float r, float g, float b) MagentaNeon = (0.85f, 0.15f, 0.95f);
        public static readonly (float r, float g, float b) SodiumOrange = (1.00f, 0.55f, 0.15f);
        public static readonly (float r, float g, float b) UnderglowPurple = (0.55f, 0.10f, 1.00f);

        /// <summary>
        /// Fog/wetness/emissive targets per stage. Base state at 66989c2:
        /// fog exists only via CairoNightLightingPolicy (one profile,
        /// density 0.0028, colour 0.10/0.13/0.27) — the other four stages
        /// have no per-stage fog target yet, which is a listed gap in
        /// CONCEPT_ACCEPTANCE.md. Wetness targets match
        /// StageGraphicsProfiles (corniche .85, downtown .80, ring 1.0,
        /// cairo .15, giza 0) except cairo_night, raised to 0.55: the
        /// concept is a wet neon street, a near-dry hero stage cannot
        /// match it. Giza stays dry by design (desert) — its concept
        /// match is grade/fog/bloom, not wet streaks.
        /// </summary>
        public static ConceptStageTarget TargetForStage(string stageId)
        {
            switch (NightGradePolicy.NormalizeStageId(stageId))
            {
                case NightGradePolicy.NileCornicheId: // river mist, wettest hero look
                    return new ConceptStageTarget(stageId,
                        0.05f, 0.12f, 0.20f, 0.0038f, 0.85f, 0.65f, 3.2f, 1.0f);
                case NightGradePolicy.DowntownId: // densest neon, light haze
                    return new ConceptStageTarget(stageId,
                        0.06f, 0.10f, 0.20f, 0.0032f, 0.80f, 0.55f, 3.4f, 1.0f);
                case NightGradePolicy.GizaId: // dry desert, clearer air
                    return new ConceptStageTarget(stageId,
                        0.05f, 0.09f, 0.18f, 0.0022f, 0.00f, 0.20f, 2.8f, 0.85f);
                case NightGradePolicy.RingRoadId: // rain haze, full wet deck
                    return new ConceptStageTarget(stageId,
                        0.05f, 0.11f, 0.19f, 0.0045f, 1.00f, 0.60f, 3.2f, 0.9f);
                default: // cairo_night
                    return new ConceptStageTarget(NightGradePolicy.CairoNightId,
                        0.05f, 0.12f, 0.21f, 0.0034f, 0.55f, 0.55f, 3.4f, 1.0f);
            }
        }

        /// <summary>
        /// Can this tier's budget attempt the concept on this stage?
        /// Low honestly cannot: no planar reflections (wet streaks fall
        /// back to road-material specular only), no bloom (neon has no
        /// halo), hero-only underglow. Grade/fog/FPS-30 it can.
        /// Mid: half-rate reflections + quarter-res bloom = close, not
        /// equal. High/Ultra: budget-sufficient; screenshot decides.
        /// </summary>
        public static ConceptGapReport Evaluate(string stageId, MobileRenderTier tier)
        {
            var budget = PerfBudgetPolicy.ForTier(tier);
            var target = TargetForStage(stageId);
            var dryStage = target.RoadWetnessTarget <= 0.01f;
            return new ConceptGapReport(
                target.StageId, tier,
                gradeOk: budget.CompositeGradeAlwaysOn,
                fogOk: true, // fog is free; per-stage wiring is the gap, not budget
                wetReflectionsOk: dryStage || budget.PlanarReflections,
                bloomOk: budget.Bloom,
                underglowOk: budget.UnderglowCars >= 3,
                fpsOk: budget.DefaultTargetFps == 30 ||
                       budget.DefaultTargetFps == 60);
        }

        /// <summary>
        /// Bloom headroom check for art/emissive authors: with the stage
        /// threshold/intensity, an emissive at this intensity must halo,
        /// not clip. Returns the post-bloom peak estimate; acceptance is
        /// peak &lt;= 1.95 (ACES shoulder compresses the rest to white
        /// core + coloured halo, as in the concept signs).
        /// </summary>
        public static float BloomPeakEstimate(string stageId, float emissiveIntensity)
        {
            var foldIn = NightGradePolicy.FoldInFor(
                MobileRenderTier.High, stageId, false, true);
            var exposed = emissiveIntensity * foldIn.Grade.Exposure;
            var shouldered = NightGradePolicy.AcesShoulder(
                exposed, foldIn.AcesAmount, foldIn.AcesExposure, foldIn.AcesKnee);
            var over = Math.Max(0f, emissiveIntensity - foldIn.Grade.BloomThreshold);
            return shouldered + over * foldIn.Grade.BloomIntensity * 0.08f;
        }

        public static bool BloomHeadroomOk(string stageId, float emissiveIntensity) =>
            BloomPeakEstimate(stageId, emissiveIntensity) <= 1.95f &&
            emissiveIntensity <= TargetForStage(stageId).MaxEmissiveIntensity;

        /// <summary>
        /// HUD cleanliness support from the grade side: HUD is overlay
        /// canvas (unaffected by OnRenderImage), so the grade's duties
        /// are (a) vignette must not darken HUD corners into illegibility
        /// behind panels, (b) grain/CA must stay subtle enough that HUD
        /// edges over the 3D view do not shimmer, (c) exposure must not
        /// blow the road centre where the speedometer sits.
        /// </summary>
        public static bool HudSupportOk(string stageId, MobileRenderTier tier)
        {
            var foldIn = NightGradePolicy.FoldInFor(tier, stageId, false, true);
            return foldIn.Grade.VignetteIntensity <= 0.38f &&
                   foldIn.Grain <= 0.020f &&
                   foldIn.Grade.Exposure <= 1.16f;
        }
    }
}
