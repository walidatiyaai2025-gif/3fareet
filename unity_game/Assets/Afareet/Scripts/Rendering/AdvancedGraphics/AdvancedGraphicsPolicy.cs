using System;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Pure tier policy for the advanced-graphics stack: GPU procedural
    /// instancing, procedural PBR textures, planar reflections, emissive
    /// bloom, fake volumetrics and ACES/LUT colour grading. No UnityEngine
    /// dependency so EditMode tests pin every value. Low keeps the game
    /// readable and fast (features off or fake), High/Ultra get the full
    /// stack. Values are first-pass mobile budgets; device FPS is the gate.
    /// Q4: MaxVolumetricCones never exceeds the practical-light budget
    /// (CairoNightLightingPolicy.BudgetFor MaxEnabled 8/12/16/20) — cones
    /// only spawn on enabled lights, so the old High 24 / Ultra 40 caps
    /// promised volumetrics the light budget could never feed.
    /// </summary>
    public readonly struct AdvancedGraphicsSettings
    {
        public AdvancedGraphicsSettings(
            bool instancing, int maxInstancesPerBatch, float instanceCullMeters,
            int pbrTextureSize, int anisotropy, float mipBias,
            bool planarReflections, float reflectionResolutionScale, float reflectionStrength,
            bool bloom, float bloomThreshold, float bloomSoftKnee, float bloomIntensity, int bloomMips,
            bool volumetrics, int maxVolumetricCones, float volumetricIntensity,
            bool colorGrading, float exposure, float saturation, float contrast, float filmGrain)
        {
            Instancing = instancing; MaxInstancesPerBatch = maxInstancesPerBatch;
            InstanceCullMeters = instanceCullMeters;
            PbrTextureSize = pbrTextureSize; Anisotropy = anisotropy; MipBias = mipBias;
            PlanarReflections = planarReflections;
            ReflectionResolutionScale = reflectionResolutionScale;
            ReflectionStrength = reflectionStrength;
            Bloom = bloom; BloomThreshold = bloomThreshold; BloomSoftKnee = bloomSoftKnee;
            BloomIntensity = bloomIntensity; BloomMips = bloomMips;
            Volumetrics = volumetrics; MaxVolumetricCones = maxVolumetricCones;
            VolumetricIntensity = volumetricIntensity;
            ColorGrading = colorGrading; Exposure = exposure;
            Saturation = saturation; Contrast = contrast; FilmGrain = filmGrain;
        }

        public bool Instancing { get; }
        public int MaxInstancesPerBatch { get; }
        public float InstanceCullMeters { get; }
        public int PbrTextureSize { get; }
        public int Anisotropy { get; }
        public float MipBias { get; }
        public bool PlanarReflections { get; }
        public float ReflectionResolutionScale { get; }
        public float ReflectionStrength { get; }
        public bool Bloom { get; }
        public float BloomThreshold { get; }
        public float BloomSoftKnee { get; }
        public float BloomIntensity { get; }
        public int BloomMips { get; }
        public bool Volumetrics { get; }
        public int MaxVolumetricCones { get; }
        public float VolumetricIntensity { get; }
        public bool ColorGrading { get; }
        public float Exposure { get; }
        public float Saturation { get; }
        public float Contrast { get; }
        public float FilmGrain { get; }
    }

    /// <summary>Per-stage grade + bloom mood. Stage ids match StageRegistry.</summary>
    public readonly struct StageGrade
    {
        public StageGrade(string stageId, float exposure, float saturation, float contrast,
            float bloomIntensity, float reflectionStrength, float volumetricIntensity,
            float tintR, float tintG, float tintB)
        {
            StageId = stageId; Exposure = exposure; Saturation = saturation;
            Contrast = contrast; BloomIntensity = bloomIntensity;
            ReflectionStrength = reflectionStrength;
            VolumetricIntensity = volumetricIntensity;
            TintR = tintR; TintG = tintG; TintB = tintB;
        }
        public string StageId { get; }
        public float Exposure { get; }
        public float Saturation { get; }
        public float Contrast { get; }
        public float BloomIntensity { get; }
        public float ReflectionStrength { get; }
        public float VolumetricIntensity { get; }
        public float TintR { get; }
        public float TintG { get; }
        public float TintB { get; }
    }

    public static class AdvancedGraphicsPolicy
    {
        public static AdvancedGraphicsSettings ForTier(MobileRenderTier tier) => tier switch
        {
            // Low: no reflection camera, no volumetrics, cheap bloom off,
            // small PBR set, instancing still on (it SAVES draw calls).
            MobileRenderTier.Low => new AdvancedGraphicsSettings(
                true, 512, 90f, 256, 2, 0f,
                false, 0f, 0.12f,
                false, 0.85f, 0.3f, 0.4f, 2,
                false, 0, 0f,
                true, 1.02f, 1.08f, 1.05f, 0f),
            MobileRenderTier.Mid => new AdvancedGraphicsSettings(
                true, 768, 130f, 512, 4, -0.25f,
                true, 0.35f, 0.35f,
                true, 0.78f, 0.35f, 0.65f, 3,
                true, 12, 0.5f,
                true, 1.04f, 1.12f, 1.07f, 0.015f),
            MobileRenderTier.High => new AdvancedGraphicsSettings(
                true, 1023, 180f, 512, 8, -0.5f,
                true, 0.5f, 0.5f,
                true, 0.72f, 0.4f, 0.85f, 4,
                true, 16, 0.75f,
                true, 1.06f, 1.16f, 1.09f, 0.025f),
            MobileRenderTier.Ultra => new AdvancedGraphicsSettings(
                true, 1023, 240f, 1024, 8, -0.75f,
                true, 0.65f, 0.6f,
                true, 0.68f, 0.45f, 1.0f, 5,
                true, 20, 1.0f,
                true, 1.07f, 1.18f, 1.10f, 0.03f),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static StageGrade GradeForStage(string stageId) => stageId switch
        {
            "nile_corniche" => new StageGrade(stageId, 1.05f, 1.14f, 1.06f, 0.8f, 0.65f, 0.6f, 1.03f, 0.99f, 0.94f),
            "downtown" => new StageGrade(stageId, 1.04f, 1.18f, 1.10f, 1.05f, 0.45f, 0.85f, 1.02f, 0.98f, 1.04f),
            "giza" => new StageGrade(stageId, 1.08f, 1.12f, 1.05f, 0.55f, 0.2f, 0.45f, 1.06f, 1.0f, 0.9f),
            "ring_road" => new StageGrade(stageId, 1.03f, 1.15f, 1.11f, 1.1f, 0.55f, 0.9f, 0.97f, 1.0f, 1.06f),
            // cairo_night + unknown ids: neon night default.
            _ => new StageGrade("cairo_night", 1.06f, 1.17f, 1.10f, 1.0f, 0.5f, 0.8f, 1.0f, 0.98f, 1.05f)
        };

        /// <summary>Reflection RT size for a screen size + tier scale, clamped.</summary>
        public static (int width, int height) ReflectionSize(
            int screenWidth, int screenHeight, AdvancedGraphicsSettings s)
        {
            if (!s.PlanarReflections || s.ReflectionResolutionScale <= 0f) return (0, 0);
            int w = Math.Max(160, (int)(screenWidth * s.ReflectionResolutionScale));
            int h = Math.Max(90, (int)(screenHeight * s.ReflectionResolutionScale));
            return (Math.Min(w, 1280), Math.Min(h, 720));
        }

        /// <summary>Batches needed for N instances at the tier batch cap.</summary>
        public static int BatchCount(int instances, AdvancedGraphicsSettings s)
        {
            if (instances <= 0) return 0;
            int cap = Math.Max(1, Math.Min(1023, s.MaxInstancesPerBatch));
            return (instances + cap - 1) / cap;
        }
    }
}
