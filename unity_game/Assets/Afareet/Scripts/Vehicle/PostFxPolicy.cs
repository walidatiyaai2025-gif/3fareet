using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// AAA post-processing / camera-feel policy for the BUILT-IN render
    /// pipeline (verified 2026-12-29: GraphicsSettings has no custom render
    /// pipeline and Packages/manifest.json has no URP / post-processing
    /// package, so URP Volumes are not available; AfareetPostFxPass runs a
    /// lightweight custom OnRenderImage chain instead).
    ///
    /// Pure and UnityEngine-free (same contract as VehicleVfxBudgetPolicy) so
    /// every curve, budget and stage grade is EditMode-testable. Tier is an
    /// int (0=Low, 1=Mid, 2=High) mapped from the existing
    /// "afareet.render_quality" override / system memory, so the quality
    /// controller (worker 6) keeps owning tier selection; the hooks in
    /// AfareetPostFxPass only toggle individual effects.
    ///
    /// Full-screen pass budget (at render scale already applied by the
    /// quality controller):
    ///   Low : 1 composite pass (grade + vignette + speed lines), no bloom
    ///         render targets, no HDR, no chromatic aberration, no grain.
    ///   Mid : bright-pass at 1/4 res + 2 blur passes at 1/4 res +
    ///         composite. HDR on. No CA / grain.
    ///   High: bright-pass at 1/2 res, blur pyramid 1/2 -> 1/4 (4 blur
    ///         passes) + composite with CA + grain. HDR on.
    /// Reduced motion removes speed lines, radial/motion blur, CA, grain,
    /// shake and FOV punch;
    /// grade/vignette/bloom stay (they are not motion).
    /// </summary>
    public enum AfareetWeather
    {
        Dry = 0,
        Wet = 1,
        Rain = 2,
    }

    /// <summary>Per-stage colour grade. All values are shader-ready.</summary>
    public readonly struct StageGrade
    {
        public StageGrade(
            float exposure, float saturation, float contrast,
            float tintR, float tintG, float tintB,
            float shadowR, float shadowG, float shadowB,
            float highlightR, float highlightG, float highlightB,
            float bloomThreshold, float bloomIntensity,
            float bloomR, float bloomG, float bloomB,
            float vignetteIntensity, float vignetteSmoothness)
        {
            Exposure = exposure;
            Saturation = saturation;
            Contrast = contrast;
            TintR = tintR; TintG = tintG; TintB = tintB;
            ShadowR = shadowR; ShadowG = shadowG; ShadowB = shadowB;
            HighlightR = highlightR; HighlightG = highlightG; HighlightB = highlightB;
            BloomThreshold = bloomThreshold;
            BloomIntensity = bloomIntensity;
            BloomR = bloomR; BloomG = bloomG; BloomB = bloomB;
            VignetteIntensity = vignetteIntensity;
            VignetteSmoothness = vignetteSmoothness;
        }

        public float Exposure { get; }
        public float Saturation { get; }
        public float Contrast { get; }
        public float TintR { get; }
        public float TintG { get; }
        public float TintB { get; }
        public float ShadowR { get; }
        public float ShadowG { get; }
        public float ShadowB { get; }
        public float HighlightR { get; }
        public float HighlightG { get; }
        public float HighlightB { get; }
        public float BloomThreshold { get; }
        public float BloomIntensity { get; }
        public float BloomR { get; }
        public float BloomG { get; }
        public float BloomB { get; }
        public float VignetteIntensity { get; }
        public float VignetteSmoothness { get; }
    }

    /// <summary>Render-target / pass budget for one quality tier.</summary>
    public readonly struct PostFxBudget
    {
        public PostFxBudget(
            bool bloomEnabled, int bloomDivisor, int blurIterations,
            bool hdr, bool chromaticAberration, bool grain,
            bool speedLines, int rainMaxParticles, int headlightConeCars,
            float radialBlurScale = 0f)
        {
            BloomEnabled = bloomEnabled;
            BloomDivisor = bloomDivisor;
            BlurIterations = blurIterations;
            Hdr = hdr;
            ChromaticAberration = chromaticAberration;
            Grain = grain;
            SpeedLines = speedLines;
            RainMaxParticles = rainMaxParticles;
            HeadlightConeCars = headlightConeCars;
            RadialBlurScale = radialBlurScale;
        }

        public bool BloomEnabled { get; }
        /// <summary>Bright-pass resolution divisor (2 = half res, 4 = quarter).</summary>
        public int BloomDivisor { get; }
        public int BlurIterations { get; }
        public bool Hdr { get; }
        public bool ChromaticAberration { get; }
        public bool Grain { get; }
        public bool SpeedLines { get; }
        public int RainMaxParticles { get; }
        /// <summary>Max cars (hero first, then nearest rivals) with light cones.</summary>
        public int HeadlightConeCars { get; }
        /// <summary>Motion/radial-blur tier scale (NFS §10 motion blur by
        /// tier, §4 radial blur at nitro): Low 0 (off), Mid 0.45, High 1.
        /// Composite-pass taps only — no extra render target or pass.</summary>
        public float RadialBlurScale { get; }

        /// <summary>Full-screen passes per frame, composite included.</summary>
        public int FullScreenPasses =>
            1 + (BloomEnabled ? 1 + BlurIterations * 2 : 0);
    }

    public static class PostFxPolicy
    {
        public const string CairoNightId = "cairo_night";
        public const string NileCornicheId = "nile_corniche";
        public const string DowntownId = "downtown";
        public const string GizaId = "giza";
        public const string RingRoadId = "ring_road";

        // PlayerPrefs hooks worker 6 / settings UI can toggle without code.
        public const string EnabledKey = "afareet.postfx.enabled";
        public const string BloomKey = "afareet.postfx.bloom";
        public const string WeatherKey = "afareet.postfx.weather";
        public const string SpeedLinesKey = "afareet.postfx.speed_lines";

        public static PostFxBudget BudgetForTier(int tier, bool reducedMotion)
        {
            var budget = VehicleVfxBudgetPolicy.ClampTier(tier) switch
            {
                VehicleVfxBudgetPolicy.TierLow => new PostFxBudget(
                    bloomEnabled: false, bloomDivisor: 4, blurIterations: 0,
                    hdr: false, chromaticAberration: false, grain: false,
                    speedLines: true, rainMaxParticles: 0, headlightConeCars: 1),
                VehicleVfxBudgetPolicy.TierHigh => new PostFxBudget(
                    bloomEnabled: true, bloomDivisor: 2, blurIterations: 2,
                    hdr: true, chromaticAberration: true, grain: true,
                    speedLines: true, rainMaxParticles: 900, headlightConeCars: 6,
                    radialBlurScale: 1f),
                _ => new PostFxBudget(
                    bloomEnabled: true, bloomDivisor: 4, blurIterations: 1,
                    hdr: true, chromaticAberration: false, grain: false,
                    speedLines: true, rainMaxParticles: 450, headlightConeCars: 3,
                    radialBlurScale: 0.45f),
            };

            if (!reducedMotion) return budget;
            return new PostFxBudget(
                budget.BloomEnabled, budget.BloomDivisor, budget.BlurIterations,
                budget.Hdr, chromaticAberration: false, grain: false,
                speedLines: false, budget.RainMaxParticles / 2,
                budget.HeadlightConeCars, radialBlurScale: 0f);
        }

        /// <summary>
        /// Stage colour grades. Night Cairo is teal-shadow / sodium-highlight;
        /// the Corniche leans violet off the Nile; Downtown is neon magenta;
        /// Giza is warm amber against a deep blue night; Ring Road is cold
        /// motorway cyan. Unknown ids fall back to Cairo Night.
        /// </summary>
        public static StageGrade GradeForStage(string stageId)
        {
            switch (NormalizeStageId(stageId))
            {
                case NileCornicheId:
                    return new StageGrade(
                        1.04f, 1.12f, 1.06f,
                        0.96f, 0.98f, 1.08f,
                        0.10f, 0.06f, 0.22f,
                        1.02f, 0.94f, 1.10f,
                        0.72f, 0.85f, 0.72f, 0.62f, 1.05f,
                        0.34f, 0.55f);
                case DowntownId:
                    return new StageGrade(
                        1.03f, 1.20f, 1.10f,
                        1.04f, 0.95f, 1.06f,
                        0.16f, 0.04f, 0.24f,
                        1.10f, 0.92f, 1.06f,
                        0.68f, 1.00f, 1.05f, 0.62f, 1.10f,
                        0.40f, 0.50f);
                case GizaId:
                    return new StageGrade(
                        1.05f, 1.08f, 1.05f,
                        1.08f, 1.00f, 0.90f,
                        0.08f, 0.08f, 0.20f,
                        1.12f, 1.00f, 0.82f,
                        0.78f, 0.70f, 1.05f, 0.82f, 0.55f,
                        0.30f, 0.60f);
                case RingRoadId:
                    return new StageGrade(
                        1.02f, 1.10f, 1.09f,
                        0.92f, 1.00f, 1.10f,
                        0.05f, 0.10f, 0.20f,
                        0.94f, 1.04f, 1.10f,
                        0.70f, 0.90f, 0.60f, 0.85f, 1.10f,
                        0.38f, 0.52f);
                default:
                    return new StageGrade(
                        1.04f, 1.14f, 1.08f,
                        0.95f, 1.00f, 1.07f,
                        0.06f, 0.12f, 0.22f,
                        1.08f, 0.96f, 0.86f,
                        0.70f, 0.92f, 0.78f, 0.72f, 1.08f,
                        0.36f, 0.54f);
            }
        }

        /// <summary>
        /// Default weather per stage. The Corniche and Downtown run wet
        /// (Nile mist / neon reflections), the Ring Road runs in rain, the
        /// desert at Giza stays dry. Any stage can be overridden through
        /// <see cref="WeatherKey"/> or AfareetPostFxPass.SetWeather.
        /// </summary>
        public static AfareetWeather DefaultWeatherForStage(string stageId)
        {
            switch (NormalizeStageId(stageId))
            {
                case NileCornicheId:
                case DowntownId:
                    return AfareetWeather.Wet;
                case RingRoadId:
                    return AfareetWeather.Rain;
                default:
                    return AfareetWeather.Dry;
            }
        }

        public static AfareetWeather ResolveWeather(string stageId, string overrideValue)
        {
            if (string.Equals(overrideValue, "dry", StringComparison.OrdinalIgnoreCase))
                return AfareetWeather.Dry;
            if (string.Equals(overrideValue, "wet", StringComparison.OrdinalIgnoreCase))
                return AfareetWeather.Wet;
            if (string.Equals(overrideValue, "rain", StringComparison.OrdinalIgnoreCase))
                return AfareetWeather.Rain;
            return DefaultWeatherForStage(stageId);
        }

        /// <summary>Wet/rain grade modifiers layered over the stage grade.</summary>
        public static void WeatherGradeModifiers(
            AfareetWeather weather,
            out float exposureScale, out float saturationScale,
            out float bloomIntensityScale, out float bloomThresholdOffset,
            out float blueTint)
        {
            switch (weather)
            {
                case AfareetWeather.Wet:
                    exposureScale = 0.97f;
                    saturationScale = 1.10f;
                    bloomIntensityScale = 1.35f;
                    bloomThresholdOffset = -0.10f;
                    blueTint = 0.05f;
                    break;
                case AfareetWeather.Rain:
                    exposureScale = 0.94f;
                    saturationScale = 1.06f;
                    bloomIntensityScale = 1.55f;
                    bloomThresholdOffset = -0.14f;
                    blueTint = 0.09f;
                    break;
                default:
                    exposureScale = 1f;
                    saturationScale = 1f;
                    bloomIntensityScale = 1f;
                    bloomThresholdOffset = 0f;
                    blueTint = 0f;
                    break;
            }
        }

        /// <summary>
        /// Speed-line / edge-streak intensity 0..1. Fades in above
        /// 110 kph, saturates near top speed, nitro adds a floor so the
        /// kick reads even from a rolling start. Zero under reduced motion.
        /// </summary>
        public static float SpeedLineIntensity(
            float speedKph, bool nitroActive, bool reducedMotion, float burst01)
        {
            if (reducedMotion) return 0f;
            var speed = Clamp01((Math.Abs(speedKph) - 110f) / 90f);
            var eased = speed * speed * (3f - 2f * speed);
            var floor = nitroActive ? 0.45f : 0f;
            return Clamp01(Math.Max(eased, floor) + Clamp01(burst01) * 0.6f);
        }

        /// <summary>
        /// Chromatic aberration amount (UV scale) — NFS §10: CA ONLY on
        /// nitro/impact, never as a constant High-tier fringe. Zero when
        /// neither nitro nor a fresh impact pulse is present, on tiers
        /// without CA, and under reduced motion. Capped so a nitro +
        /// impact overlap cannot tear the frame edges apart.
        /// </summary>
        public static float ChromaticAberrationAmount(
            bool tierAllows, bool reducedMotion,
            float nitroBlend01, float impactPulse01)
        {
            if (!tierAllows || reducedMotion) return 0f;
            var amount = Clamp01(nitroBlend01) * 0.0042f +
                         Clamp01(impactPulse01) * 0.0048f;
            return Math.Min(amount, 0.006f);
        }

        /// <summary>
        /// Radial (motion) blur strength 0..1 — NFS §4 speed lines/radial
        /// blur at nitro, §10 motion blur by tier. Nitro-blend driven
        /// only (no blur in normal driving), scaled by the tier budget
        /// (Low 0 / Mid 0.45 / High 1), zero under reduced motion or
        /// when the player disabled speed lines.
        /// </summary>
        public static float RadialBlurAmount(
            float tierScale, bool reducedMotion, bool speedLinesEnabled,
            float nitroBlend01)
        {
            if (reducedMotion || !speedLinesEnabled) return 0f;
            return Clamp01(tierScale) * Clamp01(nitroBlend01);
        }

        /// <summary>Hard cap for composite bloom so grade x weather x
        /// advanced-merge x nitro stacking stays controlled (§10) instead
        /// of blowing neon/wet stages to white (raw product reaches ~2.6).</summary>
        public const float MaxBloomIntensity = 1.35f;

        public static float ControlledBloomIntensity(float rawIntensity)
        {
            if (float.IsNaN(rawIntensity) || rawIntensity <= 0f) return 0f;
            return Math.Min(rawIntensity, MaxBloomIntensity);
        }

        /// <summary>Light vignette (§10): stage value plus a small nitro
        /// squeeze, capped so corners never crush to black.</summary>
        public static float VignetteIntensity(float stageIntensity, float nitroBlend01) =>
            Math.Min(0.45f, Math.Max(0f, stageIntensity) +
                             Clamp01(nitroBlend01) * 0.06f);

        /// <summary>Extra FOV degrees from the nitro punch (decays in pass).</summary>
        public static float NitroFovPunch(float nitroBlend01, bool reducedMotion) =>
            reducedMotion ? 0f : 3.5f * Clamp01(nitroBlend01);

        /// <summary>
        /// Trauma-based shake: amplitude is trauma squared so small hits are
        /// a nudge and big hits thump. Returns metres / degrees scale 0..1.
        /// </summary>
        public static float ShakeAmplitude(float trauma01, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var trauma = Clamp01(trauma01);
            return trauma * trauma;
        }

        public static float TraumaForImpact(float impactSpeed) =>
            Clamp01((impactSpeed - 6f) / 30f) * 0.85f;

        /// <summary>Landing trauma from airtime and downward speed at touch.</summary>
        public static float TraumaForLanding(float airtimeSeconds, float fallSpeed)
        {
            if (!(airtimeSeconds >= 0.30f)) return 0f;
            return Clamp01(0.18f + fallSpeed / 22f + (airtimeSeconds - 0.30f) * 0.25f) * 0.7f;
        }

        /// <summary>
        /// Near-miss: another car passes within the lateral window while the
        /// closing speed is high and we are not touching it. Distances are
        /// in the hero car's local frame (x lateral, z longitudinal).
        /// </summary>
        public static bool IsNearMiss(
            float lateralMeters, float longitudinalMeters,
            float relativeSpeedKph, float heroSpeedKph)
        {
            var lateral = Math.Abs(lateralMeters);
            return lateral >= 1.55f && lateral <= 3.1f &&
                   Math.Abs(longitudinalMeters) <= 2.6f &&
                   Math.Abs(relativeSpeedKph) >= 35f &&
                   Math.Abs(heroSpeedKph) >= 70f;
        }

        /// <summary>Scrape spark emission rate while grinding a surface.</summary>
        public static float ScrapeSparkRate(float tangentialSpeed, int maxParticles)
        {
            if (maxParticles <= 0 || !(tangentialSpeed >= 4f)) return 0f;
            return Math.Min(maxParticles * 2.2f, tangentialSpeed * 6f);
        }

        /// <summary>
        /// Parses the selected stage id out of the StageCareerCodec payload
        /// ("v1;selected=&lt;id&gt;;...") without referencing Progression.
        /// </summary>
        public static string ParseSelectedStageId(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded)) return CairoNightId;
            foreach (var segment in encoded.Split(';'))
            {
                var trimmed = segment.Trim();
                if (trimmed.StartsWith("selected=", StringComparison.Ordinal))
                {
                    var id = trimmed.Substring("selected=".Length).Trim();
                    if (id.Length > 0) return NormalizeStageId(id);
                }
            }
            return CairoNightId;
        }

        public static string NormalizeStageId(string stageId)
        {
            if (string.IsNullOrWhiteSpace(stageId)) return CairoNightId;
            var id = stageId.Trim().ToLowerInvariant();
            switch (id)
            {
                case CairoNightId:
                case NileCornicheId:
                case DowntownId:
                case GizaId:
                case RingRoadId:
                    return id;
                default:
                    return CairoNightId;
            }
        }

        public static void ValidateContract()
        {
            var low = BudgetForTier(VehicleVfxBudgetPolicy.TierLow, false);
            var mid = BudgetForTier(VehicleVfxBudgetPolicy.TierMid, false);
            var high = BudgetForTier(VehicleVfxBudgetPolicy.TierHigh, false);
            if (low.BloomEnabled || low.Hdr)
                throw new InvalidOperationException("Low tier post must stay single-pass LDR.");
            if (!(low.FullScreenPasses < mid.FullScreenPasses &&
                  mid.FullScreenPasses < high.FullScreenPasses))
                throw new InvalidOperationException("Post pass count must grow Low < Mid < High.");
            if (high.FullScreenPasses > 7)
                throw new InvalidOperationException("Post chain exceeds 7 full-screen passes.");
            if (!(low.RainMaxParticles < mid.RainMaxParticles &&
                  mid.RainMaxParticles < high.RainMaxParticles))
                throw new InvalidOperationException("Rain budget must grow Low < Mid < High.");

            foreach (var tier in new[] { 0, 1, 2 })
            {
                var reduced = BudgetForTier(tier, true);
                if (reduced.SpeedLines || reduced.ChromaticAberration || reduced.Grain)
                    throw new InvalidOperationException(
                        "Reduced motion must remove speed lines, CA and grain.");
            }

            foreach (var id in new[]
                     { CairoNightId, NileCornicheId, DowntownId, GizaId, RingRoadId })
            {
                var grade = GradeForStage(id);
                if (!(grade.Exposure > 0.8f && grade.Exposure < 1.3f) ||
                    !(grade.BloomThreshold > 0.3f && grade.BloomThreshold < 1.2f) ||
                    !(grade.VignetteIntensity >= 0f && grade.VignetteIntensity <= 0.7f))
                    throw new InvalidOperationException("Stage grade out of range: " + id);
            }

            if (DefaultWeatherForStage(GizaId) != AfareetWeather.Dry)
                throw new InvalidOperationException("Giza desert stage must default dry.");
            if (SpeedLineIntensity(200f, true, true, 1f) != 0f)
                throw new InvalidOperationException("Reduced motion must zero speed lines.");
            // Q4 §10/§4: CA only nitro/impact; radial blur nitro + tier
            // scaled; both zero under reduced motion; bloom controlled.
            if (ChromaticAberrationAmount(true, false, 0f, 0f) != 0f ||
                ChromaticAberrationAmount(true, true, 1f, 1f) != 0f ||
                ChromaticAberrationAmount(false, false, 1f, 1f) != 0f ||
                !(ChromaticAberrationAmount(true, false, 1f, 0f) > 0f) ||
                !(ChromaticAberrationAmount(true, false, 0f, 1f) > 0f) ||
                ChromaticAberrationAmount(true, false, 1f, 1f) > 0.006f)
                throw new InvalidOperationException(
                    "CA must be nitro/impact-only, tier-gated and capped.");
            if (low.RadialBlurScale != 0f ||
                !(mid.RadialBlurScale > 0f && mid.RadialBlurScale < high.RadialBlurScale) ||
                RadialBlurAmount(high.RadialBlurScale, false, true, 0f) != 0f ||
                RadialBlurAmount(high.RadialBlurScale, true, true, 1f) != 0f ||
                RadialBlurAmount(high.RadialBlurScale, false, false, 1f) != 0f)
                throw new InvalidOperationException(
                    "Radial blur must be tier-scaled, nitro-only, RM-gated.");
            foreach (var tier in new[] { 0, 1, 2 })
                if (BudgetForTier(tier, true).RadialBlurScale != 0f)
                    throw new InvalidOperationException(
                        "Reduced motion must remove radial blur.");
            if (ControlledBloomIntensity(2.6f) != MaxBloomIntensity ||
                ControlledBloomIntensity(float.NaN) != 0f ||
                VignetteIntensity(0.40f, 1f) > 0.45f)
                throw new InvalidOperationException(
                    "Bloom/vignette must stay controlled and light.");
            // Teal/gold Cairo grade: teal (g+b>r) shadows, gold (r>g>b)
            // highlights.
            var cairo = GradeForStage(CairoNightId);
            if (!(cairo.ShadowB > cairo.ShadowG && cairo.ShadowG > cairo.ShadowR &&
                  cairo.HighlightR > cairo.HighlightG &&
                  cairo.HighlightG > cairo.HighlightB))
                throw new InvalidOperationException(
                    "Cairo grade must stay teal-shadow / gold-highlight.");
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            return Math.Max(0f, Math.Min(1f, value));
        }
    }
}
