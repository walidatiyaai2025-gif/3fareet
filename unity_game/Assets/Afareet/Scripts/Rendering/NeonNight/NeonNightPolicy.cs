using System;

namespace Afareet.Rendering.NeonNight
{
    /// <summary>
    /// Pure tuning for the neon-night city look: saturated signage,
    /// wet-asphalt reflections on EVERY stage (the dry cairo_night road
    /// at _Wetness 0.15 is why the playtest city read as a dark slab),
    /// light streaks at speed, bloom that glows without blowing out,
    /// blue-haze fog and a skyline glow layer. Original look only —
    /// quality/feel target, no third-party assets, names or branding.
    /// No UnityEngine dependency so EditMode tests pin every value.
    /// Owners this feeds (merge points, see NeonNightBootstrap):
    /// PlanarReflectionPass globals, Afareet/Pbr road materials,
    /// AfareetPostFxPass bloom (single post owner), CairoNightLighting
    /// fog hierarchy.
    /// </summary>
    public readonly struct NeonNightSettings
    {
        public NeonNightSettings(
            float wetness, float reflectionStrength, float reflectionDistort,
            float neonEmission, float bloomThreshold, float bloomSoftKnee,
            float bloomIntensity, float fogR, float fogG, float fogB,
            float fogDensity, float skylineGlow, int streakMax,
            float streakIntensity, float signFlicker,
            float signDensityPer100m, float volumetricIntensity,
            float gradeSaturation, float gradeContrast,
            float gradeTealShadow, float gradeOrangeHighlight,
            float vignette, float underglowR, float underglowG,
            float underglowB, float underglowIntensity,
            float horizonWarmth)
        {
            Wetness = wetness; ReflectionStrength = reflectionStrength;
            ReflectionDistort = reflectionDistort; NeonEmission = neonEmission;
            BloomThreshold = bloomThreshold; BloomSoftKnee = bloomSoftKnee;
            BloomIntensity = bloomIntensity;
            FogR = fogR; FogG = fogG; FogB = fogB; FogDensity = fogDensity;
            SkylineGlow = skylineGlow; StreakMax = streakMax;
            StreakIntensity = streakIntensity; SignFlicker = signFlicker;
            SignDensityPer100m = signDensityPer100m;
            VolumetricIntensity = volumetricIntensity;
            GradeSaturation = gradeSaturation;
            GradeContrast = gradeContrast;
            GradeTealShadow = gradeTealShadow;
            GradeOrangeHighlight = gradeOrangeHighlight;
            Vignette = vignette;
            UnderglowR = underglowR; UnderglowG = underglowG;
            UnderglowB = underglowB;
            UnderglowIntensity = underglowIntensity;
            HorizonWarmth = horizonWarmth;
        }
        /// <summary>Road _Wetness target 0..1 (never 0 on a city stage).</summary>
        public float Wetness { get; }
        /// <summary>Road material _ReflectionStrength target 0..1.</summary>
        public float ReflectionStrength { get; }
        /// <summary>Reflection UV distortion (roughness feel) 0..0.2.</summary>
        public float ReflectionDistort { get; }
        /// <summary>HDR multiplier for neon sign emission. Capped so the
        /// brightest palette colour stays under the blow-out ceiling.</summary>
        public float NeonEmission { get; }
        public float BloomThreshold { get; }
        public float BloomSoftKnee { get; }
        public float BloomIntensity { get; }
        public float FogR { get; } public float FogG { get; } public float FogB { get; }
        public float FogDensity { get; }
        /// <summary>Skyline horizon-glow intensity 0..1.2.</summary>
        public float SkylineGlow { get; }
        /// <summary>Max simultaneous light streaks (0 on Low).</summary>
        public int StreakMax { get; }
        public float StreakIntensity { get; }
        /// <summary>Sign flicker depth 0..0.25 (subtle, never strobing).</summary>
        public float SignFlicker { get; }
        /// <summary>Target lit Arabic signs per 100 m of street frontage
        /// (concept corniche/downtown = continuous facade signage).</summary>
        public float SignDensityPer100m { get; }
        /// <summary>Fog-shaft / spray-haze volumetric support 0..1.2,
        /// published for the volumetric pass owner.</summary>
        public float VolumetricIntensity { get; }
        /// <summary>Teal-orange grade support for the post owner:
        /// saturation/contrast multipliers, teal-in-shadows and
        /// orange-in-highlights split-tone strengths, vignette.</summary>
        public float GradeSaturation { get; }
        public float GradeContrast { get; }
        public float GradeTealShadow { get; }
        public float GradeOrangeHighlight { get; }
        public float Vignette { get; }
        /// <summary>Hero underglow pool colour/intensity (concept:
        /// violet pool under the purple/gold car), for the vehicle
        /// lighting owner; this slice only publishes the globals.</summary>
        public float UnderglowR { get; } public float UnderglowG { get; }
        public float UnderglowB { get; }
        public float UnderglowIntensity { get; }
        /// <summary>Sodium/orange horizon core strength 0..1.2
        /// (concept: orange glow behind the bridge/skyline).</summary>
        public float HorizonWarmth { get; }
    }

    public static class NeonNightPolicy
    {
        /// <summary>Emission ceiling: palette max component (1.0) times
        /// NeonEmission must stay at/below this or bloom whites out.</summary>
        public const float EmissionCeiling = 4.2f;
        public const float StreakStartKph = 45f;
        public const float StreakFullKph = 160f;

        public static string NormalizeStageId(string stageId)
        {
            switch ((stageId ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "nile_corniche": case "downtown":
                case "ring_road": case "giza":
                    return stageId.Trim().ToLowerInvariant();
                default: return "cairo_night";
            }
        }

        /// <summary>Infer the stage from a road material name the stage
        /// builders already create, so the bootstrap self-installs with
        /// no shared-file edit. Null when the name says nothing.</summary>
        public static string StageIdFromRoadMaterialName(string materialName)
        {
            if (string.IsNullOrEmpty(materialName)) return null;
            if (materialName.IndexOf("Downtown", StringComparison.OrdinalIgnoreCase) >= 0) return "downtown";
            if (materialName.IndexOf("Corniche", StringComparison.OrdinalIgnoreCase) >= 0) return "nile_corniche";
            if (materialName.IndexOf("RingRoad", StringComparison.OrdinalIgnoreCase) >= 0) return "ring_road";
            if (materialName.IndexOf("Giza", StringComparison.OrdinalIgnoreCase) >= 0) return "giza";
            if (materialName.IndexOf("Asphalt", StringComparison.OrdinalIgnoreCase) >= 0) return "cairo_night";
            return null;
        }

        public static bool IsRoadMaterialName(string materialName) =>
            !string.IsNullOrEmpty(materialName) &&
            (materialName.IndexOf("Asphalt", StringComparison.OrdinalIgnoreCase) >= 0 ||
             materialName.IndexOf("RoadPbr", StringComparison.OrdinalIgnoreCase) >= 0);

        public static bool IsNeonMaterialName(string materialName) =>
            !string.IsNullOrEmpty(materialName) &&
            materialName.IndexOf("Neon", StringComparison.OrdinalIgnoreCase) >= 0;

        public static NeonNightSettings For(MobileRenderTier tier, string stageId)
        {
            // Stage base (High): wet everywhere, Giza only damp-polished
            // (desert plateau after a hose-down, not a flooded street).
            float wet, refl, distort, thr, bloom, fogR, fogG, fogB, fogD, sky;
            float density, vol, sat, con, teal, orange, vig;
            float ugR, ugG, ugB, ugI, warmth;
            // Concept frame is nile_corniche (bridge + corniche neon +
            // mirror-wet road): it tops wet/reflection/bloom/skyline.
            // cairo_night hero street second; downtown densest signs;
            // ring_road sodium billboards; giza golden-night variant
            // (warm haze + gold, honestly NOT a flooded neon street).
            switch (NormalizeStageId(stageId))
            {
                case "nile_corniche":
                    wet = 0.97f; refl = 0.98f; distort = 0.055f; thr = 0.58f; bloom = 1.15f;
                    fogR = 0.05f; fogG = 0.13f; fogB = 0.26f; fogD = 0.0034f; sky = 1.05f;
                    density = 14f; vol = 0.85f; sat = 1.28f; con = 1.12f;
                    teal = 0.55f; orange = 0.60f; vig = 0.32f;
                    ugR = 0.55f; ugG = 0.15f; ugB = 1.00f; ugI = 1.00f; warmth = 0.75f; break;
                case "downtown":
                    wet = 0.93f; refl = 0.92f; distort = 0.070f; thr = 0.60f; bloom = 1.10f;
                    fogR = 0.10f; fogG = 0.08f; fogB = 0.25f; fogD = 0.0042f; sky = 1.00f;
                    density = 22f; vol = 0.90f; sat = 1.30f; con = 1.12f;
                    teal = 0.45f; orange = 0.50f; vig = 0.34f;
                    ugR = 0.10f; ugG = 0.80f; ugB = 1.00f; ugI = 0.85f; warmth = 0.55f; break;
                case "ring_road":
                    wet = 0.95f; refl = 0.90f; distort = 0.085f; thr = 0.62f; bloom = 1.00f;
                    fogR = 0.09f; fogG = 0.11f; fogB = 0.25f; fogD = 0.0048f; sky = 0.85f;
                    density = 5f; vol = 0.70f; sat = 1.18f; con = 1.08f;
                    teal = 0.50f; orange = 0.65f; vig = 0.28f;
                    ugR = 1.00f; ugG = 0.15f; ugB = 0.55f; ugI = 0.90f; warmth = 0.80f; break;
                case "giza":
                    wet = 0.38f; refl = 0.52f; distort = 0.030f; thr = 0.66f; bloom = 0.80f;
                    fogR = 0.16f; fogG = 0.11f; fogB = 0.14f; fogD = 0.0024f; sky = 0.65f;
                    density = 3f; vol = 0.55f; sat = 1.15f; con = 1.10f;
                    teal = 0.35f; orange = 0.85f; vig = 0.30f;
                    ugR = 1.00f; ugG = 0.72f; ugB = 0.10f; ugI = 0.80f; warmth = 1.00f; break;
                default: // cairo_night: hero wet-neon street
                    wet = 0.95f; refl = 0.95f; distort = 0.060f; thr = 0.60f; bloom = 1.08f;
                    fogR = 0.07f; fogG = 0.10f; fogB = 0.27f; fogD = 0.0036f; sky = 0.95f;
                    density = 16f; vol = 0.80f; sat = 1.25f; con = 1.10f;
                    teal = 0.50f; orange = 0.55f; vig = 0.30f;
                    ugR = 0.55f; ugG = 0.15f; ugB = 1.00f; ugI = 0.95f; warmth = 0.60f; break;
            }

            switch (tier)
            {
                case MobileRenderTier.Low:
                    // No planar camera / streaks / strong bloom on Low:
                    // fake env reflection only, signs still saturated.
                    return new NeonNightSettings(
                        wet * 0.88f, refl * 0.55f, distort,
                        2.2f, 0.85f, 0.30f, bloom * 0.35f,
                        fogR, fogG, fogB, fogD, sky * 0.55f,
                        8, 0.40f, 0f,
                        density * 0.5f, vol * 0.30f, sat, con, teal, orange,
                        vig, ugR, ugG, ugB, ugI * 0.6f, warmth * 0.7f);
                case MobileRenderTier.Mid:
                    return new NeonNightSettings(
                        wet, refl * 0.93f, distort,
                        2.8f, Math.Max(thr, 0.66f), 0.40f, bloom * 0.80f,
                        fogR, fogG, fogB, fogD, sky * 0.80f,
                        16, 0.70f, 0.06f,
                        density * 0.8f, vol * 0.70f, sat, con, teal, orange,
                        vig, ugR, ugG, ugB, ugI * 0.85f, warmth * 0.9f);
                case MobileRenderTier.Ultra:
                    return new NeonNightSettings(
                        wet, refl, distort,
                        3.8f, thr - 0.02f, 0.50f, bloom * 1.08f,
                        fogR, fogG, fogB, fogD, sky * 1.10f,
                        40, 1.0f, 0.10f,
                        density * 1.15f, vol * 1.15f, sat, con, teal, orange,
                        vig, ugR, ugG, ugB, ugI * 1.1f, warmth * 1.1f);
                default: // High
                    return new NeonNightSettings(
                        wet, refl, distort,
                        3.4f, thr, 0.45f, bloom,
                        fogR, fogG, fogB, fogD, sky,
                        28, 0.95f, 0.08f,
                        density, vol, sat, con, teal, orange,
                        vig, ugR, ugG, ugB, ugI, warmth);
            }
        }

        /// <summary>Relative frame-cost score of this slice's stack
        /// (NOT milliseconds): planar reflection dominates, then
        /// volumetrics/bloom/streaks/sign density. Budgets keep the
        /// concept stack inside a 60 fps High / 30 fps Low envelope;
        /// device profiling is the real gate (see acceptance doc).</summary>
        public static float EstimatedCostScore(
            MobileRenderTier tier, NeonNightSettings s)
        {
            float planar = tier == MobileRenderTier.Low ? 0f
                : tier == MobileRenderTier.Mid ? 18f * s.ReflectionStrength
                : tier == MobileRenderTier.Ultra ? 38f * s.ReflectionStrength
                : 26f * s.ReflectionStrength;
            return planar + 8f * s.BloomIntensity + 0.25f * s.StreakMax
                + 10f * s.VolumetricIntensity
                + 0.35f * s.SignDensityPer100m
                + 2f * s.SkylineGlow + 3f; // skyline dome + grade/vignette
        }

        public static float CostBudget(MobileRenderTier tier) =>
            tier == MobileRenderTier.Low ? 30f
            : tier == MobileRenderTier.Mid ? 55f
            : tier == MobileRenderTier.Ultra ? 100f : 75f;

        /// <summary>Mirror of AfareetPostFx bright-pass soft knee: the
        /// fraction of a pixel's colour that enters bloom. Neon at
        /// NeonEmission must land in (0.5, 1) — glowing, not clipped —
        /// while a 0.3-luma facade stays out.</summary>
        public static float SoftKneeWeight(float luma, float threshold, float softKnee)
        {
            if (luma <= 0f) return 0f;
            float knee = threshold * softKnee;
            float soft = Clamp(luma - threshold + knee, 0f, 2f * knee);
            soft = soft * soft / (4f * knee + 0.00001f);
            return Math.Max(soft, luma - threshold) / Math.Max(luma, 0.00001f);
        }

        /// <summary>Wet-road reflection amount: grazing angles mirror,
        /// head-on stays asphalt. Mirrors the NeonNightWetAsphalt shader.</summary>
        public static float WetReflectionAmount(float wetness, float smoothness, float viewDotNormal)
        {
            float fresnel = (float)Math.Pow(1f - Clamp(viewDotNormal, 0f, 1f), 2.2f);
            return Clamp(wetness, 0f, 1f) * Clamp(smoothness, 0f, 1f) *
                   (0.45f + 0.55f * fresnel);
        }

        /// <summary>Streak length in metres for a camera speed. Zero in
        /// town, long smears at full speed; capped per tier via settings.</summary>
        public static float StreakLengthMeters(float speedKph, NeonNightSettings s)
        {
            if (s.StreakMax <= 0) return 0f;
            float t = Clamp((speedKph - StreakStartKph) /
                            (StreakFullKph - StreakStartKph), 0f, 1f);
            return t * t * 6.0f;
        }

        public static float StreakAlpha(float speedKph, NeonNightSettings s)
        {
            if (s.StreakMax <= 0) return 0f;
            float t = Clamp((speedKph - StreakStartKph) /
                            (StreakFullKph - StreakStartKph), 0f, 1f);
            return t * s.StreakIntensity;
        }

        /// <summary>Ground reflection streak under a sign/lamp: length
        /// of the additive wet-road quad stretched toward the camera.
        /// Always on (concept streaks show at standstill too); Low
        /// keeps a short pool as its only reflection cue.</summary>
        public static float GroundStreakLengthMeters(NeonNightSettings s) =>
            s.StreakMax <= 0 ? 0f : 6f + 8f * Clamp(s.StreakIntensity, 0f, 1f);

        public static float GroundStreakAlpha(NeonNightSettings s, float distanceMeters)
        {
            if (s.StreakMax <= 0) return 0f;
            float fade = Clamp(1f - distanceMeters / 90f, 0f, 1f);
            return 0.85f * Clamp(s.StreakIntensity, 0f, 1f) * fade;
        }

        /// <summary>Deterministic subtle sign flicker in
        /// [1-amount, 1]. Slow hash steps, never a strobe.</summary>
        public static float Flicker(int seed, float timeSeconds, float amount)
        {
            if (amount <= 0f) return 1f;
            float step = (float)Math.Floor(timeSeconds * 7f);
            float h = Hash(seed * 31 + (int)step);
            // Only the occasional step dips; most steps are full bright.
            float dip = h > 0.82f ? (h - 0.82f) / 0.18f : 0f;
            return 1f - Clamp(amount, 0f, 0.25f) * dip;
        }

        public static float Hash(int n)
        {
            unchecked
            {
                uint x = (uint)(n * 2654435761u);
                x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
                return (x & 0xFFFFFF) / 16777215f;
            }
        }

        public static float Clamp(float v, float lo, float hi) =>
            v < lo ? lo : v > hi ? hi : v;
    }
}
