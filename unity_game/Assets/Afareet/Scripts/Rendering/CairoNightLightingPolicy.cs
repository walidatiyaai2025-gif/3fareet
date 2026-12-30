using System;
using System.Collections.Generic;

namespace Afareet.Rendering
{
    /// <summary>
    /// U3D-LGT-001/002/003: pure night-lighting hierarchy and budget math.
    ///
    /// Audit that motivated this policy (canonical head 6d448456):
    /// - Bootstrap set one flat ambient colour; the runtime lit shaders used a
    ///   hardcoded diffuse floor, had no ForwardAdd pass (street/shop/headlight
    ///   practical point lights never lit RuntimeMaterials surfaces) and no fog.
    /// - Practical lights were unbounded (one per authored lamp, start line,
    ///   vehicle accents) while pixelLightCount is only 2/4/6 by tier, and
    ///   CairoAmbientPulse pulsed every non-vehicle light uniformly, flattening
    ///   the bright/medium/dark hierarchy.
    /// - No contact grounding existed under vehicles beyond the moon shadow map.
    ///
    /// This policy owns the numbers so the runtime pass stays a thin applier and
    /// every rule is EditMode-testable without a scene.
    /// </summary>
    public readonly struct NightLightingHierarchy
    {
        public NightLightingHierarchy(
            float ambientSkyR, float ambientSkyG, float ambientSkyB,
            float ambientEquatorR, float ambientEquatorG, float ambientEquatorB,
            float ambientGroundR, float ambientGroundG, float ambientGroundB,
            float moonR, float moonG, float moonB, float moonIntensity,
            float fogR, float fogG, float fogB, float fogDensity,
            float reflectionIntensity,
            float skyR, float skyG, float skyB)
        {
            AmbientSkyR = ambientSkyR; AmbientSkyG = ambientSkyG; AmbientSkyB = ambientSkyB;
            AmbientEquatorR = ambientEquatorR; AmbientEquatorG = ambientEquatorG; AmbientEquatorB = ambientEquatorB;
            AmbientGroundR = ambientGroundR; AmbientGroundG = ambientGroundG; AmbientGroundB = ambientGroundB;
            MoonR = moonR; MoonG = moonG; MoonB = moonB; MoonIntensity = moonIntensity;
            FogR = fogR; FogG = fogG; FogB = fogB; FogDensity = fogDensity;
            ReflectionIntensity = reflectionIntensity;
            SkyR = skyR; SkyG = skyG; SkyB = skyB;
        }

        public float AmbientSkyR { get; }
        public float AmbientSkyG { get; }
        public float AmbientSkyB { get; }
        public float AmbientEquatorR { get; }
        public float AmbientEquatorG { get; }
        public float AmbientEquatorB { get; }
        public float AmbientGroundR { get; }
        public float AmbientGroundG { get; }
        public float AmbientGroundB { get; }
        public float MoonR { get; }
        public float MoonG { get; }
        public float MoonB { get; }
        public float MoonIntensity { get; }
        public float FogR { get; }
        public float FogG { get; }
        public float FogB { get; }
        public float FogDensity { get; }
        public float ReflectionIntensity { get; }
        /// <summary>Camera clear / night-sky colour: deep blue, never pitch black.</summary>
        public float SkyR { get; }
        public float SkyG { get; }
        public float SkyB { get; }
    }

    public readonly struct PracticalLightBudget
    {
        public PracticalLightBudget(int maxEnabled, int maxPixel, float cullDistanceMeters)
        {
            MaxEnabled = maxEnabled;
            MaxPixel = maxPixel;
            CullDistanceMeters = cullDistanceMeters;
        }

        /// <summary>Hard cap on enabled non-vehicle point/spot practicals.</summary>
        public int MaxEnabled { get; }

        /// <summary>Of the enabled set, how many may render per-pixel (ForcePixel).</summary>
        public int MaxPixel { get; }

        /// <summary>Practicals farther than this from the camera are disabled.</summary>
        public float CullDistanceMeters { get; }
    }

    public readonly struct PracticalLightCandidate
    {
        public PracticalLightCandidate(ulong id, float distanceMeters, float intensity, float rangeMeters)
        {
            Id = id;
            DistanceMeters = distanceMeters;
            Intensity = intensity;
            RangeMeters = rangeMeters;
        }

        /// <summary>Full 64-bit Unity EntityId raw value (EntityId.ToULong); never truncated to int.</summary>
        public ulong Id { get; }
        public float DistanceMeters { get; }
        public float Intensity { get; }
        public float RangeMeters { get; }
    }

    public static class CairoNightLightingPolicy
    {
        // Readability retune after the first device video (extremely dark
        // scene, facades readable only as neon wireframe). Root cause was
        // arithmetic, not a missing pass: Gamma colour space (no linear
        // lift), equator ambient luminance ~0.07 on vertical facades and
        // near-black fog/sky meant a 0.23-albedo facade rendered at ~0.02
        // and only HDR neon emission (3.5-4.8x) survived. Cairo at night is
        // sodium-lit and readable, so ambient is now a real city-glow fill:
        // sky > equator > warm ground bounce, moon stays the medium key,
        // practicals (lamps 3.4, start line 4.2) stay brightest. Fog colour
        // matches the sky glow and density drops so distance fades to blue
        // haze instead of black.
        public static NightLightingHierarchy Hierarchy => new NightLightingHierarchy(
            ambientSkyR: 0.38f, ambientSkyG: 0.44f, ambientSkyB: 0.70f,
            ambientEquatorR: 0.28f, ambientEquatorG: 0.30f, ambientEquatorB: 0.46f,
            ambientGroundR: 0.16f, ambientGroundG: 0.12f, ambientGroundB: 0.13f,
            moonR: 0.55f, moonG: 0.68f, moonB: 1.0f, moonIntensity: 1.6f,
            fogR: 0.10f, fogG: 0.13f, fogB: 0.27f, fogDensity: 0.0028f,
            reflectionIntensity: 0.6f,
            skyR: 0.06f, skyG: 0.09f, skyB: 0.22f);

        // Streetlight practicals: warm sodium pools wide enough to overlap
        // along the road. CairoAuthoredStreetKit mirrors these literals
        // (World asmdef does not reference Rendering).
        public const float StreetLampIntensity = 3.4f;
        public const float StreetLampRangeMeters = 14f;

        public static PracticalLightBudget BudgetFor(MobileRenderTier tier) => tier switch
        {
            // Aligned with runtime_builtin_quality_tiers pixelLightCount 2/4/6:
            // pixel practicals never exceed the tier pixel budget (moon takes
            // the directional slot), the rest of the enabled set is vertex-lit.
            // Vehicle lights are excluded from this budget by design: hero
            // underglow + nitro glow are the only Auto (per-pixel eligible)
            // vehicle lights; rival underglows, hero spirit lamps and the
            // four signature accents are ForceVertex at creation. The pass
            // reserves one per-pixel slot for the hero pair, so practicals
            // use at most MaxPixel - 1 ForcePixel slots and the rest of
            // the enabled set is vertex-lit (both custom shaders evaluate
            // Shade4PointLights in ForwardBase). True enabled point-light
            // ceiling is MaxEnabled + 11 vehicle accents.
            MobileRenderTier.Low => new PracticalLightBudget(maxEnabled: 8, maxPixel: 2, cullDistanceMeters: 70f),
            MobileRenderTier.Mid => new PracticalLightBudget(maxEnabled: 12, maxPixel: 4, cullDistanceMeters: 95f),
            MobileRenderTier.High => new PracticalLightBudget(maxEnabled: 16, maxPixel: 6, cullDistanceMeters: 130f),
            MobileRenderTier.Ultra => new PracticalLightBudget(maxEnabled: 20, maxPixel: 8, cullDistanceMeters: 160f),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static float Luminance(float r, float g, float b) =>
            0.2126f * r + 0.7152f * g + 0.0722f * b;

        /// <summary>Bright practical &gt; moon key &gt; ambient sky &gt; equator &gt; ground.</summary>
        public static bool HierarchyIsOrdered(NightLightingHierarchy h, float brightestPracticalIntensity)
        {
            var moon = Luminance(h.MoonR, h.MoonG, h.MoonB) * h.MoonIntensity;
            var sky = Luminance(h.AmbientSkyR, h.AmbientSkyG, h.AmbientSkyB);
            var equator = Luminance(h.AmbientEquatorR, h.AmbientEquatorG, h.AmbientEquatorB);
            var ground = Luminance(h.AmbientGroundR, h.AmbientGroundG, h.AmbientGroundB);
            return brightestPracticalIntensity > moon && moon > sky && sky > equator && equator > ground && ground > 0f;
        }

        /// <summary>
        /// Deterministic importance score: strong, long-range, near practicals
        /// win the budget. Non-finite or negative inputs score zero so a broken
        /// light can never evict a healthy one.
        /// </summary>
        public static float Score(PracticalLightCandidate candidate)
        {
            if (!IsFinite(candidate.DistanceMeters) || !IsFinite(candidate.Intensity) ||
                !IsFinite(candidate.RangeMeters))
                return 0f;
            if (candidate.DistanceMeters < 0f || candidate.Intensity <= 0f || candidate.RangeMeters <= 0f)
                return 0f;
            var reach = Math.Min(candidate.RangeMeters, 20f);
            return candidate.Intensity * reach / (1f + candidate.DistanceMeters);
        }

        /// <summary>
        /// Returns the ids to keep enabled, best first, capped by the budget
        /// and culled beyond its distance. Ties break by lower id so the set
        /// is stable frame to frame for identical inputs.
        /// </summary>
        public static List<ulong> SelectEnabled(
            IReadOnlyList<PracticalLightCandidate> candidates, PracticalLightBudget budget)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            var scored = new List<(ulong id, float score)>();
            for (var i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                if (!IsFinite(candidate.DistanceMeters) || candidate.DistanceMeters > budget.CullDistanceMeters)
                    continue;
                var score = Score(candidate);
                if (score <= 0f) continue;
                scored.Add((candidate.Id, score));
            }

            scored.Sort((a, b) =>
            {
                var byScore = b.score.CompareTo(a.score);
                return byScore != 0 ? byScore : a.id.CompareTo(b.id);
            });

            var count = Math.Min(scored.Count, Math.Max(0, budget.MaxEnabled));
            var selected = new List<ulong>(count);
            for (var i = 0; i < count; i++) selected.Add(scored[i].id);
            return selected;
        }

        // U3D-LGT-003 contact grounding: a pooled blob shadow that is darkest
        // and tightest at ground contact and fades/spreads as the vehicle
        // leaves the ground, so jumps read as height instead of floating.
        public const float ContactShadowBaseAlpha = 0.42f;
        public const float ContactShadowFadeHeightMeters = 2.5f;
        public const float ContactShadowBaseScale = 1f;
        public const float ContactShadowMaxScale = 1.45f;

        public static float ContactShadowAlpha(float heightAboveGroundMeters)
        {
            if (!IsFinite(heightAboveGroundMeters)) return 0f;
            var t = Clamp01(heightAboveGroundMeters / ContactShadowFadeHeightMeters);
            return ContactShadowBaseAlpha * (1f - t);
        }

        public static float ContactShadowScale(float heightAboveGroundMeters)
        {
            if (!IsFinite(heightAboveGroundMeters)) return ContactShadowMaxScale;
            var t = Clamp01(heightAboveGroundMeters / ContactShadowFadeHeightMeters);
            return ContactShadowBaseScale + (ContactShadowMaxScale - ContactShadowBaseScale) * t;
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
