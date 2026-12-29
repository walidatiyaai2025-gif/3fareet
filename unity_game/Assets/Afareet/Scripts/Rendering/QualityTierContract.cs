using System;

namespace Afareet.Rendering
{
    /// <summary>
    /// THE tier contract other systems plug into (env/art, cars, VFX, traffic,
    /// audio-exempt). Read <see cref="MobileRenderQualityController.CurrentBudget"/>
    /// at spawn/build time and subscribe to its TierChanged event for live
    /// changes; do not read QualitySettings directly and do not invent local
    /// tier tables. Full prose contract: docs/performance/QUALITY_TIER_CONTRACT.md.
    /// Values come from Resources/Config/runtime_builtin_quality_tiers.json.
    /// </summary>
    public readonly struct QualityTierBudget
    {
        public QualityTierBudget(MobileRenderTier tier, MobileRenderProfile profile, int targetFps)
        {
            Tier = tier;
            TargetFps = targetFps;
            PixelLightCount = profile.pixelLightCount;
            VertexLightBudget = profile.vertexLightBudget;
            ShadowDistanceMeters = profile.shadowDistanceMeters;
            SoftShadows = profile.softShadows;
            PostProcessingEnabled = profile.postProcessingEnabled;
            PostResolutionScale = profile.postResolutionScale;
            TrafficDensityScale = profile.trafficDensityScale;
            MaxTrafficVehicles = profile.maxTrafficVehicles;
            EnvDetailDistanceMeters = profile.envDetailDistanceMeters;
            PropCullDistanceMeters = profile.propCullDistanceMeters;
            TrafficCullDistanceMeters = profile.trafficCullDistanceMeters;
            ParticleBudgetScale = profile.particleBudgetScale;
            MaxParticles = profile.maxParticles;
            LodBias = profile.lodBias;
            MaximumLodLevel = profile.maximumLodLevel;
            MinRenderScale = profile.minRenderScale;
            MaxRenderScale = profile.renderScale;
        }

        public MobileRenderTier Tier { get; }
        public int TargetFps { get; }
        /// <summary>Per-pixel lights incl. the directional key.</summary>
        public int PixelLightCount { get; }
        /// <summary>Extra enabled ForceVertex lights beyond the pixel set.</summary>
        public int VertexLightBudget { get; }
        public float ShadowDistanceMeters { get; }
        public bool SoftShadows { get; }
        /// <summary>Built-in RP has no post package yet: VFX owns the blit and
        /// must gate it (and its internal resolution) on these two values.</summary>
        public bool PostProcessingEnabled { get; }
        public float PostResolutionScale { get; }
        /// <summary>Multiplier on authored traffic spawn density (0..1).</summary>
        public float TrafficDensityScale { get; }
        public int MaxTrafficVehicles { get; }
        /// <summary>Camera far / env dressing visibility ceiling, metres.</summary>
        public float EnvDetailDistanceMeters { get; }
        public float PropCullDistanceMeters { get; }
        public float TrafficCullDistanceMeters { get; }
        /// <summary>Multiplier on authored particle emission/max counts.</summary>
        public float ParticleBudgetScale { get; }
        public int MaxParticles { get; }
        public float LodBias { get; }
        public int MaximumLodLevel { get; }
        public float MinRenderScale { get; }
        public float MaxRenderScale { get; }
    }

    /// <summary>Settings-UI labels (AR/EN). UI renders these; it owns no logic.</summary>
    public static class QualityLabels
    {
        public static string TierName(MobileRenderTier tier, bool arabic) => tier switch
        {
            MobileRenderTier.Low => arabic ? "منخفضة" : "Low",
            MobileRenderTier.Mid => arabic ? "متوسطة" : "Medium",
            MobileRenderTier.High => arabic ? "عالية" : "High",
            MobileRenderTier.Ultra => arabic ? "فائقة" : "Ultra",
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static string AutoName(bool arabic) => arabic ? "تلقائي" : "Auto";
        public static string QualityTitle(bool arabic) => arabic ? "جودة الرسوميات" : "Graphics quality";
        public static string FpsTitle(bool arabic) => arabic ? "معدل الإطارات" : "Frame rate";
        public static string FpsName(int fps, bool arabic) =>
            arabic ? fps + " إطار/ثانية" : fps + " FPS";
    }
}
