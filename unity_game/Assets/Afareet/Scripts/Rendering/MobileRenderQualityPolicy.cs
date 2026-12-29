using System;

namespace Afareet.Rendering
{
    // Ordered: comparisons (tier >= High) are meaningful. Mid is the
    // user-facing "Medium" (name kept for save/config compatibility).
    public enum MobileRenderTier
    {
        Low,
        Mid,
        High,
        Ultra
    }

    [Serializable]
    public sealed class MobileRenderSelection
    {
        public int lowBelowSystemMemoryMb;
        public int highAtOrAboveSystemMemoryMb;
        public int lowBelowGraphicsMemoryMb;
        public int highAtOrAboveGraphicsMemoryMb;
        public int lowBelowShaderLevel;
        public int highAtOrAboveShaderLevel;
        // Schema v2: RAM floor for Ultra (GPU class gates it in
        // DeviceTierPolicy; this only caps low-RAM flagships).
        public int ultraAtOrAboveSystemMemoryMb;
    }

    [Serializable]
    public sealed class MobileRenderProfile
    {
        public int targetFps;
        public float renderScale;
        public int pixelLightCount;
        public float shadowDistanceMeters;
        public bool softShadows;
        public int shadowCascades;
        public int shadowResolution;
        public int antiAliasing;
        public int anisotropicMode;
        public float lodBias;
        public int maximumLodLevel;
        public int shaderMaximumLod;
        public bool softParticles;
        public bool realtimeReflectionProbes;
        // --- Schema v2 tier-contract budgets (see QualityTierContract) ---
        public float minRenderScale;
        public int vertexLightBudget;
        public bool postProcessingEnabled;
        public float postResolutionScale;
        public float trafficDensityScale;
        public int maxTrafficVehicles;
        public float envDetailDistanceMeters;
        public float propCullDistanceMeters;
        public float trafficCullDistanceMeters;
        public float particleBudgetScale;
        public int maxParticles;
    }

    [Serializable]
    public sealed class MobileRenderQualityConfig
    {
        public int schemaVersion;
        public MobileRenderSelection selection;
        public MobileRenderProfile low;
        public MobileRenderProfile mid;
        public MobileRenderProfile high;
        public MobileRenderProfile ultra;

        public MobileRenderProfile Profile(MobileRenderTier tier) => tier switch
        {
            MobileRenderTier.Low => low,
            MobileRenderTier.Mid => mid,
            MobileRenderTier.High => high,
            // v1 configs have no ultra block: fall back to high, never crash.
            MobileRenderTier.Ultra => ultra ?? high,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };
    }

    public static class MobileRenderQualityPolicy
    {
        public const string ResourcePath = "Config/runtime_builtin_quality_tiers";
        public const string OverridePlayerPrefsKey = "afareet.render_quality";
        // "auto" (default) or a tier name; manual override persisted by settings UI.
        public const string ModePlayerPrefsKey = "afareet.render_quality_mode";
        // 30 or 60; 0/absent = tier default.
        public const string FpsTargetPlayerPrefsKey = "afareet.fps_target";
        // 1 = show the opt-in QA perf overlay.
        public const string QaOverlayPlayerPrefsKey = "afareet.qa_perf_overlay";

        public static MobileRenderTier Select(
            MobileRenderSelection selection,
            int systemMemoryMb,
            int graphicsMemoryMb,
            int shaderLevel)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            ValidateSelection(selection);

            if (KnownBelow(systemMemoryMb, selection.lowBelowSystemMemoryMb) ||
                KnownBelow(graphicsMemoryMb, selection.lowBelowGraphicsMemoryMb) ||
                KnownBelow(shaderLevel, selection.lowBelowShaderLevel))
                return MobileRenderTier.Low;

            if (KnownAtLeast(systemMemoryMb, selection.highAtOrAboveSystemMemoryMb) &&
                KnownAtLeast(graphicsMemoryMb, selection.highAtOrAboveGraphicsMemoryMb) &&
                KnownAtLeast(shaderLevel, selection.highAtOrAboveShaderLevel))
                return MobileRenderTier.High;

            return MobileRenderTier.Mid;
        }

        /// <summary>
        /// FPS policy (NFS §14): Low is the stable-30 floor tier,
        /// Mid/High/Ultra target 60. A persisted FPS override is a CAP
        /// (battery/thermal choice), never a raise: picking 60 cannot
        /// defeat the Low tier, picking 30 caps any tier at 30.
        /// </summary>
        public static int EffectiveFps(int profileTargetFps, int fpsOverride)
        {
            if (fpsOverride == 30) return 30;
            return profileTargetFps == 30 ? 30 : 60;
        }

        public static bool TryParseOverride(string value, out MobileRenderTier tier)
        {
            if (string.Equals(value, "low", StringComparison.OrdinalIgnoreCase))
            {
                tier = MobileRenderTier.Low;
                return true;
            }
            if (string.Equals(value, "mid", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "medium", StringComparison.OrdinalIgnoreCase))
            {
                tier = MobileRenderTier.Mid;
                return true;
            }
            if (string.Equals(value, "high", StringComparison.OrdinalIgnoreCase))
            {
                tier = MobileRenderTier.High;
                return true;
            }
            if (string.Equals(value, "ultra", StringComparison.OrdinalIgnoreCase))
            {
                tier = MobileRenderTier.Ultra;
                return true;
            }

            tier = MobileRenderTier.Mid;
            return false;
        }

        public static void ValidateConfig(MobileRenderQualityConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (config.schemaVersion != 1 && config.schemaVersion != 2)
                throw new InvalidOperationException("Unsupported render-quality schema version.");
            ValidateSelection(config.selection);
            ValidateProfile("low", config.low);
            ValidateProfile("mid", config.mid);
            ValidateProfile("high", config.high);
            if (config.schemaVersion >= 2)
            {
                if (config.ultra == null)
                    throw new InvalidOperationException("Render profile 'ultra' is missing.");
                ValidateProfile("ultra", config.ultra);
                ValidateBudgetProfile("low", config.low);
                ValidateBudgetProfile("mid", config.mid);
                ValidateBudgetProfile("high", config.high);
                ValidateBudgetProfile("ultra", config.ultra);
                ValidateBudgetMonotonic(config);
                // §14 exact: Low stable 30, Mid/High/Ultra 60.
                if (config.low.targetFps != 30 || config.mid.targetFps != 60 ||
                    config.high.targetFps != 60 || config.ultra.targetFps != 60)
                    throw new InvalidOperationException(
                        "Tier FPS must be Low=30, Mid/High/Ultra=60.");
            }

            if (!(config.low.targetFps <= config.mid.targetFps && config.mid.targetFps <= config.high.targetFps))
                throw new InvalidOperationException("Render target FPS must be monotonic Low <= Mid <= High.");
            if (!(config.low.renderScale <= config.mid.renderScale && config.mid.renderScale <= config.high.renderScale))
                throw new InvalidOperationException("Render scale must be monotonic Low <= Mid <= High.");
            if (!(config.low.pixelLightCount <= config.mid.pixelLightCount && config.mid.pixelLightCount <= config.high.pixelLightCount))
                throw new InvalidOperationException("Pixel-light budget must be monotonic Low <= Mid <= High.");
            if (!(config.low.shadowDistanceMeters <= config.mid.shadowDistanceMeters && config.mid.shadowDistanceMeters <= config.high.shadowDistanceMeters))
                throw new InvalidOperationException("Shadow distance must be monotonic Low <= Mid <= High.");
            if (!(config.low.lodBias <= config.mid.lodBias && config.mid.lodBias <= config.high.lodBias))
                throw new InvalidOperationException("LOD bias must be monotonic Low <= Mid <= High.");
        }

        private static void ValidateBudgetProfile(string name, MobileRenderProfile p)
        {
            if (p.minRenderScale < DynamicResolutionPolicy.MinAllowedScale || p.minRenderScale > p.renderScale)
                throw new InvalidOperationException($"{name}: minRenderScale is invalid.");
            if (p.vertexLightBudget < 0 || p.vertexLightBudget > 32)
                throw new InvalidOperationException($"{name}: vertexLightBudget is invalid.");
            if (p.postResolutionScale <= 0f || p.postResolutionScale > 1f)
                throw new InvalidOperationException($"{name}: postResolutionScale is invalid.");
            if (p.trafficDensityScale <= 0f || p.trafficDensityScale > 1f)
                throw new InvalidOperationException($"{name}: trafficDensityScale is invalid.");
            if (p.maxTrafficVehicles < 0 || p.maxTrafficVehicles > 64)
                throw new InvalidOperationException($"{name}: maxTrafficVehicles is invalid.");
            if (p.envDetailDistanceMeters < 100f || p.envDetailDistanceMeters > 1000f)
                throw new InvalidOperationException($"{name}: envDetailDistanceMeters is invalid.");
            if (p.propCullDistanceMeters <= 0f || p.propCullDistanceMeters > p.envDetailDistanceMeters)
                throw new InvalidOperationException($"{name}: propCullDistanceMeters is invalid.");
            if (p.trafficCullDistanceMeters <= 0f || p.trafficCullDistanceMeters > p.envDetailDistanceMeters)
                throw new InvalidOperationException($"{name}: trafficCullDistanceMeters is invalid.");
            if (p.particleBudgetScale <= 0f || p.particleBudgetScale > 1f)
                throw new InvalidOperationException($"{name}: particleBudgetScale is invalid.");
            if (p.maxParticles < 0 || p.maxParticles > 20000)
                throw new InvalidOperationException($"{name}: maxParticles is invalid.");
        }

        private static void ValidateBudgetMonotonic(MobileRenderQualityConfig c)
        {
            var tiers = new[] { c.low, c.mid, c.high, c.ultra };
            for (var i = 1; i < tiers.Length; i++)
            {
                var a = tiers[i - 1];
                var b = tiers[i];
                if (a.renderScale > b.renderScale || a.pixelLightCount > b.pixelLightCount ||
                    a.vertexLightBudget > b.vertexLightBudget ||
                    a.shadowDistanceMeters > b.shadowDistanceMeters ||
                    a.trafficDensityScale > b.trafficDensityScale ||
                    a.maxTrafficVehicles > b.maxTrafficVehicles ||
                    a.envDetailDistanceMeters > b.envDetailDistanceMeters ||
                    a.particleBudgetScale > b.particleBudgetScale ||
                    a.maxParticles > b.maxParticles || a.lodBias > b.lodBias)
                    throw new InvalidOperationException(
                        "Tier budgets must be monotonic Low <= Medium <= High <= Ultra.");
                if (a.postProcessingEnabled && !b.postProcessingEnabled)
                    throw new InvalidOperationException("Post-processing must not turn off at a higher tier.");
                // Every axis a tier claims to switch must be monotonic:
                // shadows, reflections, post, particles, textures, traffic.
                if (a.shadowCascades > b.shadowCascades || a.shadowResolution > b.shadowResolution ||
                    a.antiAliasing > b.antiAliasing || a.anisotropicMode > b.anisotropicMode ||
                    a.shaderMaximumLod > b.shaderMaximumLod || a.minRenderScale > b.minRenderScale ||
                    a.postResolutionScale > b.postResolutionScale ||
                    a.propCullDistanceMeters > b.propCullDistanceMeters ||
                    a.trafficCullDistanceMeters > b.trafficCullDistanceMeters ||
                    a.maximumLodLevel < b.maximumLodLevel)
                    throw new InvalidOperationException(
                        "Shadow/reflection/post/particle/texture/traffic axes must be monotonic per tier.");
                if ((a.softShadows && !b.softShadows) || (a.softParticles && !b.softParticles) ||
                    (a.realtimeReflectionProbes && !b.realtimeReflectionProbes))
                    throw new InvalidOperationException(
                        "Soft shadows/particles/reflection probes must not turn off at a higher tier.");
                // Honest tiers: adjacent tiers must actually differ on
                // several axes, not be a relabelled copy.
                var differing = 0;
                if (a.shadowDistanceMeters != b.shadowDistanceMeters) differing++;
                if (a.pixelLightCount != b.pixelLightCount) differing++;
                if (a.postProcessingEnabled != b.postProcessingEnabled ||
                    a.postResolutionScale != b.postResolutionScale) differing++;
                if (a.realtimeReflectionProbes != b.realtimeReflectionProbes) differing++;
                if (a.particleBudgetScale != b.particleBudgetScale) differing++;
                if (a.trafficDensityScale != b.trafficDensityScale) differing++;
                if (a.anisotropicMode != b.anisotropicMode ||
                    a.shaderMaximumLod != b.shaderMaximumLod) differing++;
                if (a.renderScale != b.renderScale || a.minRenderScale != b.minRenderScale) differing++;
                if (differing < 4)
                    throw new InvalidOperationException(
                        "Adjacent quality tiers must differ on at least 4 axes (honest tiers).");
            }
        }

        private static void ValidateSelection(MobileRenderSelection selection)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            if (selection.lowBelowSystemMemoryMb <= 0 ||
                selection.highAtOrAboveSystemMemoryMb <= selection.lowBelowSystemMemoryMb)
                throw new InvalidOperationException("System-memory tier thresholds are invalid.");
            if (selection.lowBelowGraphicsMemoryMb <= 0 ||
                selection.highAtOrAboveGraphicsMemoryMb <= selection.lowBelowGraphicsMemoryMb)
                throw new InvalidOperationException("Graphics-memory tier thresholds are invalid.");
            if (selection.lowBelowShaderLevel <= 0 ||
                selection.highAtOrAboveShaderLevel <= selection.lowBelowShaderLevel)
                throw new InvalidOperationException("Shader-level tier thresholds are invalid.");
        }

        private static void ValidateProfile(string name, MobileRenderProfile profile)
        {
            if (profile == null) throw new InvalidOperationException($"Render profile '{name}' is missing.");
            if (profile.targetFps < 20 || profile.targetFps > 240) throw new InvalidOperationException($"{name}: targetFps is invalid.");
            if (profile.renderScale < .5f || profile.renderScale > 1f) throw new InvalidOperationException($"{name}: renderScale is invalid.");
            if (profile.pixelLightCount < 0 || profile.pixelLightCount > 8) throw new InvalidOperationException($"{name}: pixelLightCount is invalid.");
            if (profile.shadowDistanceMeters < 0f || profile.shadowDistanceMeters > 150f) throw new InvalidOperationException($"{name}: shadowDistanceMeters is invalid.");
            if (profile.shadowCascades != 0 && profile.shadowCascades != 2 && profile.shadowCascades != 4) throw new InvalidOperationException($"{name}: shadowCascades must be 0, 2 or 4.");
            if (profile.shadowResolution < 0 || profile.shadowResolution > 3) throw new InvalidOperationException($"{name}: shadowResolution is invalid.");
            if (profile.antiAliasing != 0 && profile.antiAliasing != 2 && profile.antiAliasing != 4 && profile.antiAliasing != 8) throw new InvalidOperationException($"{name}: antiAliasing is invalid.");
            if (profile.anisotropicMode < 0 || profile.anisotropicMode > 2) throw new InvalidOperationException($"{name}: anisotropicMode is invalid.");
            if (profile.lodBias < .25f || profile.lodBias > 2f) throw new InvalidOperationException($"{name}: lodBias is invalid.");
            if (profile.maximumLodLevel < 0 || profile.maximumLodLevel > 2) throw new InvalidOperationException($"{name}: maximumLodLevel is invalid.");
            if (profile.shaderMaximumLod < 100 || profile.shaderMaximumLod > 1000) throw new InvalidOperationException($"{name}: shaderMaximumLod is invalid.");
        }

        private static bool KnownBelow(int value, int threshold) => value > 0 && value < threshold;
        private static bool KnownAtLeast(int value, int threshold) => value > 0 && value >= threshold;
    }
}
