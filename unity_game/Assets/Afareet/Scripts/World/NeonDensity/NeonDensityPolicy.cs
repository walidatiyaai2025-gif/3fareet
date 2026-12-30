using System;
using Afareet.Rendering;
using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    /// <summary>Per-stage weather mood. Original content only: the quality
    /// bar is "dense neon night street", never any third-party game asset,
    /// name, UI or brand.</summary>
    public enum NeonWeather { Dry = 0, Damp = 1, Wet = 2, Rain = 3 }

    /// <summary>Density budget for one quality tier. Counts are caps, not
    /// targets: placement is deterministic and thinned by these values.</summary>
    public readonly struct NeonDensityBudget
    {
        public NeonDensityBudget(MobileRenderTier tier, float storefrontSpacing,
            float propKeep01, int parkedPer100m, float billboardEveryMeters,
            float gantryEveryMeters, int rainParticles, int splashRings,
            float cullDistance, float chunkLength, bool powerLines,
            bool interiorDetail, int maxChunks)
        {
            Tier = tier; StorefrontSpacing = storefrontSpacing;
            PropKeep01 = propKeep01; ParkedPer100m = parkedPer100m;
            BillboardEveryMeters = billboardEveryMeters;
            GantryEveryMeters = gantryEveryMeters;
            RainParticles = rainParticles; SplashRings = splashRings;
            CullDistance = cullDistance; ChunkLength = chunkLength;
            PowerLines = powerLines; InteriorDetail = interiorDetail;
            MaxChunks = maxChunks;
        }
        public MobileRenderTier Tier { get; }
        public float StorefrontSpacing { get; }
        public float PropKeep01 { get; }
        public int ParkedPer100m { get; }
        public float BillboardEveryMeters { get; }
        public float GantryEveryMeters { get; }
        public int RainParticles { get; }
        public int SplashRings { get; }
        public float CullDistance { get; }
        public float ChunkLength { get; }
        public bool PowerLines { get; }
        public bool InteriorDetail { get; }
        public int MaxChunks { get; }
        /// <summary>Worst-case merged draw calls: chunks x shared materials
        /// (palette is capped, see NeonDensityMaterials.MaterialCap).</summary>
        public int WorstCaseDrawCalls => MaxChunks * NeonDensityMaterials.MaterialCap;
    }

    public static class NeonDensityPolicy
    {
        /// <summary>Fictional in-game brands for billboards (invented Arabic
        /// names, generic words only, no real brands).</summary>
        public static readonly string[] BillboardBrands =
        {
            "مشروب ليل القاهرة", "زيت عفريت", "إطارات الدخان", "قهوة السهر",
            "نور المدينة", "حلوى القمر", "سرعة النيل", "عطور الليل",
            "ورشة النور", "أزياء المدينة", "هواتف الشباب", "مطعم الحارة"
        };

        /// <summary>Neon palette (shared materials, capped draw calls).</summary>
        public static readonly Color[] NeonPalette =
        {
            new Color(1f, .16f, .55f), new Color(.1f, .85f, 1f),
            new Color(1f, .62f, .08f), new Color(.35f, 1f, .45f),
            new Color(.72f, .35f, 1f), new Color(1f, .9f, .35f),
            new Color(1f, .3f, .22f), new Color(.2f, .55f, 1f)
        };

        public static readonly Color[] ParkedPaintPalette =
        {
            new Color(.75f, .78f, .82f), new Color(.12f, .13f, .16f),
            new Color(.55f, .08f, .1f), new Color(.08f, .22f, .5f),
            new Color(.85f, .6f, .12f), new Color(.15f, .4f, .3f),
            new Color(.6f, .62f, .66f), new Color(.35f, .1f, .45f)
        };

        public static NeonDensityBudget BudgetFor(MobileRenderTier tier) => tier switch
        {
            MobileRenderTier.Low => new NeonDensityBudget(tier, 26f, .35f, 2,
                220f, 420f, 0, 0, 90f, 90f, false, false, 24),
            MobileRenderTier.Mid => new NeonDensityBudget(tier, 18f, .6f, 4,
                160f, 320f, 900, 40, 140f, 75f, true, true, 32),
            MobileRenderTier.High => new NeonDensityBudget(tier, 13f, .85f, 6,
                120f, 260f, 1800, 80, 190f, 60f, true, true, 40),
            MobileRenderTier.Ultra => new NeonDensityBudget(tier, 10f, 1f, 8,
                95f, 220f, 3000, 130, 240f, 50f, true, true, 48),
            _ => BudgetFor(MobileRenderTier.Mid)
        };

        /// <summary>Current budget, honouring the tier contract: read the
        /// controller, never QualitySettings; pre-apply falls back to Mid,
        /// and culling never exceeds the contract prop-cull distance.</summary>
        /// <summary>Convergence wiring: storefront spacing from the
        /// per-stage neon sign density (signs/100 m, both sides, so
        /// per-side spacing = 200/density), clamped to [0.7x, 1.6x]
        /// the tier budget spacing so downtown (22/100 m) packs signs
        /// and Giza (3/100 m) thins out without breaking tier cost
        /// caps. Density &lt;= 0 (unknown stage) keeps the budget.</summary>
        public static float SignageSpacing(float budgetSpacing,
            float signDensityPer100m)
        {
            if (!(signDensityPer100m > 0f) || !(budgetSpacing > 0f))
                return budgetSpacing;
            var target = 200f / signDensityPer100m;
            return Mathf.Clamp(target, budgetSpacing * 0.7f,
                budgetSpacing * 1.6f);
        }

        public static NeonDensityBudget CurrentBudget() =>
            CurrentBudget(0f);

        public static NeonDensityBudget CurrentBudget(
            float signDensityPer100m)
        {
            var tier = MobileRenderQualityController.HasAppliedTier
                ? MobileRenderQualityController.CurrentTier
                : MobileRenderTier.Mid;
            var budget = BudgetFor(tier);
            var spacing = SignageSpacing(budget.StorefrontSpacing,
                signDensityPer100m);
            if (!MobileRenderQualityController.HasAppliedTier)
                return WithSpacing(budget, spacing, budget.CullDistance);
            float contractCull = MobileRenderQualityController.CurrentBudget.PropCullDistanceMeters;
            if (contractCull <= 0f || contractCull >= budget.CullDistance)
                return WithSpacing(budget, spacing, budget.CullDistance);
            return WithSpacing(budget, spacing,
                Mathf.Max(60f, contractCull));
        }

        private static NeonDensityBudget WithSpacing(
            NeonDensityBudget budget, float spacing, float cullDistance) =>
            new NeonDensityBudget(budget.Tier, spacing,
                budget.PropKeep01, budget.ParkedPer100m, budget.BillboardEveryMeters,
                budget.GantryEveryMeters, budget.RainParticles, budget.SplashRings,
                cullDistance, budget.ChunkLength, budget.PowerLines,
                budget.InteriorDetail, budget.MaxChunks);

        /// <summary>Stage weather defaults (concept bar applies to ALL
        /// tracks): Ring Road rains; Corniche, Cairo Night and Downtown
        /// are wet (full neon reflection streaks, no falling rain); Giza
        /// dusk stays damp so its golden grade keeps a sheen without
        /// turning into a rain stage.</summary>
        public static NeonWeather WeatherForStage(string stageId) => stageId switch
        {
            "ring_road" => NeonWeather.Rain,
            "nile_corniche" => NeonWeather.Wet,
            "cairo_night" => NeonWeather.Wet,
            "downtown" => NeonWeather.Wet,
            "giza" => NeonWeather.Damp,
            _ => NeonWeather.Dry
        };

        public static float Wetness01(NeonWeather weather) => weather switch
        {
            NeonWeather.Rain => 1f, NeonWeather.Wet => .8f,
            NeonWeather.Damp => .35f, _ => 0f
        };

        /// <summary>Deterministic 0..1 hash; same seed+index = same street
        /// on every device and rebuild.</summary>
        public static float Hash01(int seed, int index, int salt = 0)
        {
            unchecked
            {
                int h = seed * 374761393 + index * 668265263 + salt * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        public static bool Keep(int seed, int index, float keep01, int salt = 0) =>
            keep01 >= 1f || Hash01(seed, index, salt) < Mathf.Clamp01(keep01);

        public static int Pick(int seed, int index, int count, int salt = 0) =>
            count <= 1 ? 0 : Mathf.Min(count - 1,
                (int)(Hash01(seed, index, salt) * count));

        /// <summary>Chunk count for a route, capped so a very long stage
        /// cannot explode draw calls; chunk length grows instead.</summary>
        public static int ChunkCount(float routeLength, NeonDensityBudget budget)
        {
            if (routeLength <= 0f) return 0;
            return Mathf.Clamp(Mathf.CeilToInt(routeLength / budget.ChunkLength),
                1, budget.MaxChunks);
        }

        public static bool IsCulled(float distance, NeonDensityBudget budget) =>
            distance > budget.CullDistance;

        public static void ValidateContract()
        {
            foreach (MobileRenderTier tier in Enum.GetValues(typeof(MobileRenderTier)))
            {
                var b = BudgetFor(tier);
                if (b.StorefrontSpacing < 6f || b.CullDistance < 60f ||
                    b.ChunkLength < 30f || b.MaxChunks < 1)
                    throw new InvalidOperationException($"Neon budget invalid for {tier}");
                if (b.WorstCaseDrawCalls > 48 * NeonDensityMaterials.MaterialCap)
                    throw new InvalidOperationException($"Neon draw-call cap exceeded for {tier}");
            }
            if (BudgetFor(MobileRenderTier.Low).RainParticles != 0)
                throw new InvalidOperationException("Low tier must not pay for rain particles.");
            if (WeatherForStage("ring_road") != NeonWeather.Rain ||
                WeatherForStage("nile_corniche") != NeonWeather.Wet ||
                WeatherForStage("cairo_night") != NeonWeather.Wet ||
                WeatherForStage("downtown") != NeonWeather.Wet ||
                WeatherForStage("giza") != NeonWeather.Damp)
                throw new InvalidOperationException("Stage weather defaults changed.");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var brand in BillboardBrands)
            {
                if (!seen.Add(brand))
                    throw new InvalidOperationException($"Duplicate fictional brand: {brand}");
                foreach (var c in brand)
                    if (!ArabicSignageStrokes.HasGlyph(c))
                        throw new InvalidOperationException(
                            $"Brand '{brand}' uses unsupported character U+{(int)c:X4}.");
                if (ArabicSignageStrokes.LayoutSegments(brand).Count < 10)
                    throw new InvalidOperationException($"Brand '{brand}' draws too few strokes.");
            }
        }
    }

    /// <summary>Build-time context set by the registry so builders can
    /// add wet-reflection streaks scaled by stage wetness without every
    /// signature growing a weather parameter.</summary>
    public static class NeonDensityContext
    {
        public static float Wetness01 { get; set; }
    }

    /// <summary>Local frame for roadside placement: X = along street
    /// (right when facing the shop), Y = up, Z = out toward the road.</summary>
    public readonly struct NeonFrame
    {
        public NeonFrame(Vector3 origin, Vector3 right, Vector3 forward)
        {
            Origin = origin;
            Right = right.normalized;
            Forward = forward.normalized;
            Up = Vector3.up;
        }
        public Vector3 Origin { get; }
        public Vector3 Right { get; }
        public Vector3 Up { get; }
        public Vector3 Forward { get; }
        public Vector3 P(float x, float y, float z) =>
            Origin + Right * x + Up * y + Forward * z;
        public Quaternion Rotation => Quaternion.LookRotation(Forward, Up);
    }
}
