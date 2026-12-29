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
            TextureMipmapLimit = QualityCeilings.TextureMipmapLimit(tier);
            AnisotropicMode = profile.anisotropicMode;
            RealtimeReflectionProbes = profile.realtimeReflectionProbes;
            SoftParticles = profile.softParticles;
            ShadowCascades = profile.shadowCascades;
            ShadowResolution = profile.shadowResolution;
            AntiAliasing = profile.antiAliasing;
            MemoryCeilingMb = QualityCeilings.MemoryCeilingMb(tier);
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
        /// <summary>0=full texture res, 1=half (Low). Applied by controller.</summary>
        public int TextureMipmapLimit { get; }
        public int AnisotropicMode { get; }
        /// <summary>False = baked probes only (Low/Mid); true = realtime
        /// reflection probes (High/Ultra). Planar/SSR passes must gate on it.</summary>
        public bool RealtimeReflectionProbes { get; }
        public bool SoftParticles { get; }
        public int ShadowCascades { get; }
        public int ShadowResolution { get; }
        public int AntiAliasing { get; }
        /// <summary>Reserved-memory budget ceiling for this tier, MB.</summary>
        public int MemoryCeilingMb { get; }
    }

    public enum ThermalState { Unknown, Nominal, Fair, Serious, Critical }
    public enum ThermalResponse { None, BlockTierUp, StepDownOrCapFps, ForceLow30 }

    /// <summary>
    /// Q6 ceilings that are code-owned (not in the tier JSON): texture
    /// resolution step, reserved-memory budget ceiling and thermal
    /// response per tier. Memory values are BUDGET ceilings to measure
    /// against on device (Profiler reserved memory), not measured claims;
    /// exceeding one sustainedly steps Auto down / caps manual at 30 FPS.
    /// </summary>
    public static class QualityCeilings
    {
        public static int MemoryCeilingMb(MobileRenderTier tier) => tier switch
        {
            MobileRenderTier.Low => 1024,
            MobileRenderTier.Mid => 1536,
            MobileRenderTier.High => 2048,
            MobileRenderTier.Ultra => 2560,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        /// <summary>QualitySettings.globalTextureMipmapLimit: 0=full res,
        /// 1=half. Low genuinely drops texture resolution; Mid+ keep full
        /// textures and differentiate via anisotropicMode in the profile.</summary>
        public static int TextureMipmapLimit(MobileRenderTier tier) =>
            tier == MobileRenderTier.Low ? 1 : 0;

        public static ThermalResponse ResponseFor(ThermalState state) => state switch
        {
            ThermalState.Fair => ThermalResponse.BlockTierUp,
            ThermalState.Serious => ThermalResponse.StepDownOrCapFps,
            ThermalState.Critical => ThermalResponse.ForceLow30,
            _ => ThermalResponse.None
        };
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
