using System;

namespace Afareet.Rendering.GradePerf
{
    public enum UnderglowMode
    {
        /// <summary>Additive ground blob only (cheapest, no light).</summary>
        BlobOnly = 0,
        /// <summary>Blob for every budgeted car + one vertex light on hero.</summary>
        BlobPlusHeroLight = 1,
    }

    /// <summary>
    /// One tier's full graphics budget in one place. Values reconcile the
    /// three tables that exist at base 66989c2 and disagreed in places:
    /// AdvancedGraphicsPolicy (reflections/bloom mips/volumetrics/
    /// instancing), Vehicle PostFxPolicy (bloom divisor/blur/rain/cones,
    /// 3 tiers — Ultra silently clamped to High), and
    /// runtime_builtin_quality_tiers.json (render scale/FPS/post on-off).
    /// Where they agreed, values are kept; changes are called out in
    /// MERGE_NOTES.md. This struct is the contract other slices read;
    /// nothing here reads UnityEngine, so tests pin the whole table.
    /// </summary>
    public readonly struct PerfBudget
    {
        public PerfBudget(
            MobileRenderTier tier, int defaultTargetFps,
            float minRenderScale, float maxRenderScale,
            bool planarReflections, float reflectionResolutionScale,
            int reflectionMaxWidth, int reflectionMaxHeight,
            int reflectionUpdateEveryNFrames,
            bool bloom, int bloomDivisor, int bloomBlurIterations,
            float bloomBlurStepScale,
            bool volumetrics, int maxVolumetricCones,
            int maxInstancesPerBatch, float instanceCullMeters,
            int rainMaxParticles, float rainDensityScale,
            int underglowCars, UnderglowMode underglowMode,
            int headlightConeCars, bool compositeGradeAlwaysOn)
        {
            Tier = tier; DefaultTargetFps = defaultTargetFps;
            MinRenderScale = minRenderScale; MaxRenderScale = maxRenderScale;
            PlanarReflections = planarReflections;
            ReflectionResolutionScale = reflectionResolutionScale;
            ReflectionMaxWidth = reflectionMaxWidth;
            ReflectionMaxHeight = reflectionMaxHeight;
            ReflectionUpdateEveryNFrames = reflectionUpdateEveryNFrames;
            Bloom = bloom; BloomDivisor = bloomDivisor;
            BloomBlurIterations = bloomBlurIterations;
            BloomBlurStepScale = bloomBlurStepScale;
            Volumetrics = volumetrics; MaxVolumetricCones = maxVolumetricCones;
            MaxInstancesPerBatch = maxInstancesPerBatch;
            InstanceCullMeters = instanceCullMeters;
            RainMaxParticles = rainMaxParticles;
            RainDensityScale = rainDensityScale;
            UnderglowCars = underglowCars; UnderglowMode = underglowMode;
            HeadlightConeCars = headlightConeCars;
            CompositeGradeAlwaysOn = compositeGradeAlwaysOn;
        }

        public MobileRenderTier Tier { get; }
        /// <summary>30 on Low, 60 above; the player's 30/60 choice
        /// (afareet.fps_target) always overrides this default.</summary>
        public int DefaultTargetFps { get; }
        public float MinRenderScale { get; }
        public float MaxRenderScale { get; }
        public bool PlanarReflections { get; }
        public float ReflectionResolutionScale { get; }
        public int ReflectionMaxWidth { get; }
        public int ReflectionMaxHeight { get; }
        /// <summary>2 = half-rate reflection camera (Mid): wet-road
        /// reflections tolerate one frame of lag, halving their cost.</summary>
        public int ReflectionUpdateEveryNFrames { get; }
        public bool Bloom { get; }
        public int BloomDivisor { get; }
        public int BloomBlurIterations { get; }
        /// <summary>Blur texel step multiplier. Ultra widens the glow
        /// (2.2) instead of adding a blur iteration, so the full-screen
        /// pass count stays inside the owner's existing cap of 7.</summary>
        public float BloomBlurStepScale { get; }
        /// <summary>Effective bloom pyramid depth (bright + blur levels).</summary>
        public int BloomMips => Bloom ? BloomBlurIterations + 1 : 0;
        public bool Volumetrics { get; }
        public int MaxVolumetricCones { get; }
        /// <summary>Hard cap 1023 = DrawMeshInstanced per-call limit.</summary>
        public int MaxInstancesPerBatch { get; }
        public float InstanceCullMeters { get; }
        public int RainMaxParticles { get; }
        public float RainDensityScale { get; }
        /// <summary>Hero first, then nearest rivals.</summary>
        public int UnderglowCars { get; }
        public UnderglowMode UnderglowMode { get; }
        public int HeadlightConeCars { get; }
        /// <summary>Grade composite runs on every tier (see
        /// NightGradePolicy); Low sheds bloom, not the grade.</summary>
        public bool CompositeGradeAlwaysOn { get; }

        /// <summary>Full-screen passes/frame incl. composite. Cap 7,
        /// matching PostFxPolicy.ValidateContract.</summary>
        public int FullScreenPasses =>
            1 + (Bloom ? 1 + BloomBlurIterations * 2 : 0);

        /// <summary>
        /// Rough relative GPU cost index (Low = 1) for guardrail logging
        /// and sanity checks only — not a frame-time prediction. Weights:
        /// render-scale area, reflection area/rate, bloom area, cones.
        /// </summary>
        public float RelativeCostIndex
        {
            get
            {
                var area = MaxRenderScale * MaxRenderScale;
                var cost = area * 1.0f;                       // scene
                if (PlanarReflections)
                    cost += area * ReflectionResolutionScale *
                            ReflectionResolutionScale * 0.85f /
                            Math.Max(1, ReflectionUpdateEveryNFrames);
                if (Bloom)
                    cost += area * (1f / BloomDivisor) * (1f / BloomDivisor) *
                            (1 + BloomBlurIterations * 2) * 1.6f;
                cost += area * 0.06f;                          // composite
                if (Volumetrics) cost += MaxVolumetricCones * 0.004f;
                cost += RainMaxParticles * 0.00002f;
                return cost;
            }
        }
    }

    public static class PerfBudgetPolicy
    {
        public const int MaxFullScreenPasses = 7;
        public const int MaxInstancesHardCap = 1023;

        public static PerfBudget ForTier(MobileRenderTier tier) => tier switch
        {
            // Low: readable night grade, no second camera, no bloom RTs,
            // no rain particles (wet look comes from road material),
            // hero underglow blob + hero headlight cone only. 30 FPS.
            MobileRenderTier.Low => new PerfBudget(
                tier, 30, 0.55f, 0.80f,
                false, 0f, 0, 0, 0,
                false, 4, 0, 1.6f,
                false, 0,
                512, 90f,
                0, 0f,
                1, UnderglowMode.BlobOnly,
                1, true),
            // Mid: half-rate 0.35-scale reflections capped 768x432,
            // quarter-res bloom, 12 cones, rain at half density.
            MobileRenderTier.Mid => new PerfBudget(
                tier, 60, 0.60f, 0.90f,
                true, 0.35f, 768, 432, 2,
                true, 4, 1, 1.6f,
                true, 12,
                768, 130f,
                450, 0.50f,
                3, UnderglowMode.BlobOnly,
                3, true),
            // High: the design target (Adreno-710 class). Half-res
            // reflections capped 960x540 every frame, half-res bloom
            // pyramid, 24 cones.
            MobileRenderTier.High => new PerfBudget(
                tier, 60, 0.70f, 1.00f,
                true, 0.50f, 960, 540, 1,
                true, 2, 2, 1.6f,
                true, 24,
                1023, 180f,
                900, 0.85f,
                6, UnderglowMode.BlobPlusHeroLight,
                6, true),
            // Ultra: same pass count as High; wider bloom step, bigger
            // reflection cap, more cones/rain/underglow cars.
            MobileRenderTier.Ultra => new PerfBudget(
                tier, 60, 0.80f, 1.00f,
                true, 0.65f, 1280, 720, 1,
                true, 2, 2, 2.2f,
                true, 40,
                1023, 240f,
                1200, 1.00f,
                8, UnderglowMode.BlobPlusHeroLight,
                8, true),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        /// <summary>Reflection RT size for a screen size under this budget.</summary>
        public static (int width, int height) ReflectionSize(
            PerfBudget budget, int screenWidth, int screenHeight)
        {
            if (!budget.PlanarReflections || budget.ReflectionResolutionScale <= 0f ||
                screenWidth <= 0 || screenHeight <= 0)
                return (0, 0);
            var w = Math.Max(160, (int)(screenWidth * budget.ReflectionResolutionScale));
            var h = Math.Max(90, (int)(screenHeight * budget.ReflectionResolutionScale));
            return (Math.Min(w, budget.ReflectionMaxWidth),
                    Math.Min(h, budget.ReflectionMaxHeight));
        }

        /// <summary>Player FPS choice (30/60) wins; anything else = tier default.</summary>
        public static int ResolveTargetFps(PerfBudget budget, int playerChoice) =>
            playerChoice == 30 || playerChoice == 60
                ? playerChoice
                : budget.DefaultTargetFps;

        public static void ValidateContract()
        {
            var tiers = new[]
            {
                MobileRenderTier.Low, MobileRenderTier.Mid,
                MobileRenderTier.High, MobileRenderTier.Ultra
            };
            PerfBudget previous = default;
            for (var i = 0; i < tiers.Length; i++)
            {
                var b = ForTier(tiers[i]);
                if (!b.CompositeGradeAlwaysOn)
                    throw new InvalidOperationException(b.Tier + ": grade must stay on.");
                if (b.FullScreenPasses > MaxFullScreenPasses)
                    throw new InvalidOperationException(b.Tier + ": too many full-screen passes.");
                if (b.MaxInstancesPerBatch > MaxInstancesHardCap)
                    throw new InvalidOperationException(b.Tier + ": instancing batch over hard cap.");
                if (b.MinRenderScale > b.MaxRenderScale ||
                    b.MinRenderScale < DynamicResolutionPolicy.MinAllowedScale)
                    throw new InvalidOperationException(b.Tier + ": render-scale range invalid.");
                if (b.DefaultTargetFps != 30 && b.DefaultTargetFps != 60)
                    throw new InvalidOperationException(b.Tier + ": FPS default must be 30/60.");
                if (i > 0)
                {
                    if (b.MaxRenderScale < previous.MaxRenderScale ||
                        b.MaxVolumetricCones < previous.MaxVolumetricCones ||
                        b.RainMaxParticles < previous.RainMaxParticles ||
                        b.UnderglowCars < previous.UnderglowCars ||
                        b.HeadlightConeCars < previous.HeadlightConeCars ||
                        b.MaxInstancesPerBatch < previous.MaxInstancesPerBatch ||
                        b.InstanceCullMeters < previous.InstanceCullMeters ||
                        b.RelativeCostIndex <= previous.RelativeCostIndex)
                        throw new InvalidOperationException(
                            "Budgets must grow monotonically Low<Mid<High<Ultra.");
                    if (previous.Bloom && !b.Bloom)
                        throw new InvalidOperationException("Bloom must not turn off at higher tier.");
                    if (previous.PlanarReflections && !b.PlanarReflections)
                        throw new InvalidOperationException("Reflections must not turn off at higher tier.");
                }
                previous = b;
            }

            var low = ForTier(MobileRenderTier.Low);
            if (low.Bloom || low.PlanarReflections || low.Volumetrics ||
                low.RainMaxParticles != 0 || low.FullScreenPasses != 1)
                throw new InvalidOperationException("Low must stay single-pass, no second camera.");
        }
    }
}
