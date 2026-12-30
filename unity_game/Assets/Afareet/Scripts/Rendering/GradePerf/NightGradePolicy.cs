using System;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>
    /// Teal-orange night grade for the single post owner (AfareetPostFxPass),
    /// tuned against the two defects in the 2026-12-30 device video: frames
    /// that read as a dark slab (crushed shadows, heavy vignette, grade
    /// switched off entirely on Low) and frames that read washed (full-
    /// strength ACES applied in gamma space lifts midtones toward grey and
    /// dulls emissive highlights; flat shadow-tint addition greys blacks).
    ///
    /// ORIGINAL grade only: the quality bar is "rich night-racer grade",
    /// no third-party assets, names, UI or music are referenced anywhere.
    ///
    /// Pipeline facts this is tuned for (verified at base 66989c2):
    /// Built-in RP, Gamma color space (m_ActiveColorSpace: 0), one
    /// OnRenderImage owner whose composite shader is Resources/AfareetPostFx
    /// (passes: 0 bright, 1 blur, 2 composite). This policy returns ABSOLUTE
    /// uniform values for that composite (plus the extra uniforms of the
    /// drop-in Resources/GradePerfGrade shader). They REPLACE the owner's
    /// current grade lines; they must never be multiplied on top of
    /// PostFxPolicy.GradeForStage + StageGraphicsProfiles.PostMergeFor,
    /// or exposure/saturation/ACES would stack twice. See MERGE_NOTES.md.
    ///
    /// Pure and UnityEngine-free: GradeRgb mirrors the GradePerfGrade
    /// composite math so EditMode tests can pin readability (shadow floor,
    /// midtone preservation, highlight roll-off, split-tone direction)
    /// without a GPU. Device look is still the gate.
    /// </summary>
    public readonly struct NightStageGrade
    {
        public NightStageGrade(
            string stageId, float exposure, float saturation, float contrast,
            float shadowLift, float blackPoint, float splitToneStrength,
            float shadowR, float shadowG, float shadowB,
            float highlightR, float highlightG, float highlightB,
            float vignetteIntensity, float vignetteSmoothness,
            float bloomThreshold, float bloomIntensity)
        {
            StageId = stageId;
            Exposure = exposure; Saturation = saturation; Contrast = contrast;
            ShadowLift = shadowLift; BlackPoint = blackPoint;
            SplitToneStrength = splitToneStrength;
            ShadowR = shadowR; ShadowG = shadowG; ShadowB = shadowB;
            HighlightR = highlightR; HighlightG = highlightG; HighlightB = highlightB;
            VignetteIntensity = vignetteIntensity;
            VignetteSmoothness = vignetteSmoothness;
            BloomThreshold = bloomThreshold; BloomIntensity = bloomIntensity;
        }

        public string StageId { get; }
        public float Exposure { get; }
        public float Saturation { get; }
        public float Contrast { get; }
        /// <summary>Additive floor under the darkest pixels (before split
        /// tone): road/kerb detail survives instead of a black slab.</summary>
        public float ShadowLift { get; }
        /// <summary>Subtracted after lift so blacks stay black, not grey:
        /// lift + black point together open shadows without washing.</summary>
        public float BlackPoint { get; }
        public float SplitToneStrength { get; }
        /// <summary>Teal shadow tint (additive, weighted by (1-luma)^2).</summary>
        public float ShadowR { get; } public float ShadowG { get; } public float ShadowB { get; }
        /// <summary>Orange/sodium highlight tint (multiplicative, by luma^2).</summary>
        public float HighlightR { get; } public float HighlightG { get; } public float HighlightB { get; }
        public float VignetteIntensity { get; }
        public float VignetteSmoothness { get; }
        public float BloomThreshold { get; }
        public float BloomIntensity { get; }
    }

    /// <summary>
    /// Absolute composite uniforms for one tier + stage. The owner sets
    /// these verbatim (GradePerfMaterialBinder.Apply); weather modifiers
    /// from PostFxPolicy may still scale Exposure/Saturation/Bloom on top
    /// because those are relative weather deltas, not a second grade.
    /// </summary>
    public readonly struct GradeFoldIn
    {
        public GradeFoldIn(
            NightStageGrade grade, float acesAmount, float acesExposure,
            float acesKnee, float lutAmount, float grain,
            bool chromaticAberration, bool compositeAlwaysOn)
        {
            Grade = grade;
            AcesAmount = acesAmount; AcesExposure = acesExposure;
            AcesKnee = acesKnee; LutAmount = lutAmount; Grain = grain;
            ChromaticAberration = chromaticAberration;
            CompositeAlwaysOn = compositeAlwaysOn;
        }

        public NightStageGrade Grade { get; }
        /// <summary>Shoulder-only ACES blend (see NightGradePolicy.AcesShoulder).
        /// Never 1: full ACES in gamma space is what washed the video.</summary>
        public float AcesAmount { get; }
        public float AcesExposure { get; }
        /// <summary>Luma below which ACES does not touch the image at all,
        /// so midtones keep their authored value.</summary>
        public float AcesKnee { get; }
        public float LutAmount { get; }
        /// <summary>0 when tier-gated off, reduced-motion, or user toggle off.</summary>
        public float Grain { get; }
        public bool ChromaticAberration { get; }
        /// <summary>True on every tier incl. Low: the composite is one pass
        /// and carries the whole grade identity; bloom is what Low sheds,
        /// not the grade. (Base config has low.postProcessingEnabled=false,
        /// which removes grade+vignette+LUT on Low — the dark/washed look.)</summary>
        public bool CompositeAlwaysOn { get; }
    }

    public static class NightGradePolicy
    {
        public const string CairoNightId = "cairo_night";
        public const string NileCornicheId = "nile_corniche";
        public const string DowntownId = "downtown";
        public const string GizaId = "giza";
        public const string RingRoadId = "ring_road";

        public static readonly string[] StageIds =
            { CairoNightId, NileCornicheId, DowntownId, GizaId, RingRoadId };

        /// <summary>Settings toggle: 1 = grain allowed (tier still gates),
        /// 0 = grain off. Reduced-motion always wins over this.</summary>
        public const string GrainEnabledKey = "afareet.postfx.grain";

        // Readability guardrails every stage grade must stay inside.
        public const float MinExposure = 1.04f;   // below: dark-slab risk
        public const float MaxExposure = 1.20f;   // above: washed/blown risk
        public const float MinSaturation = 1.06f; // below: grey/washed risk
        public const float MaxSaturation = 1.34f; // G95 concept saturation
        public const float MaxVignette = 0.42f;   // above: corner crush
        public const float MaxGrain = 0.022f;     // subtle, never noisy
        /// <summary>Share of split-tone applied in the composite; the
        /// LUT carries the rest (half-strength texels x LutAmount), so
        /// composite + LUT together equal SplitToneStrength, not 1.4x it.</summary>
        public const float CompositeSplitShare = 0.6f;

        /// <summary>
        /// Per-stage exposure/grade. Exposure is higher than the base
        /// PostFxPolicy grades (1.02-1.05) because the video read dark, but
        /// saturation/contrast floors and the black point keep it from
        /// washing; Downtown (brightest neon) gets the least exposure and
        /// the most saturation/contrast, Giza (dark desert, few practicals)
        /// the most exposure and shadow lift so the road edge stays readable.
        /// Unknown ids fall back to cairo_night.
        /// </summary>
        public static NightStageGrade GradeForStage(string stageId)
        {
            switch (NormalizeStageId(stageId))
            {
                case NileCornicheId: // violet-teal river mist, wet road
                    return new NightStageGrade(NileCornicheId,
                        1.07f, 1.22f, 1.09f, 0.046f, 0.016f, 1.15f,
                        0.008f, 0.052f, 0.092f, 1.10f, 0.96f, 0.92f,
                        0.36f, 0.58f, 0.60f, 1.20f);
                case DowntownId: // magenta/cyan neon, brightest stage
                    return new NightStageGrade(DowntownId,
                        1.05f, 1.30f, 1.14f, 0.040f, 0.019f, 1.30f,
                        0.030f, 0.038f, 0.100f, 1.13f, 0.94f, 0.96f,
                        0.40f, 0.52f, 0.56f, 1.35f);
                case GizaId: // amber floodlight vs deep blue desert night
                    return new NightStageGrade(GizaId,
                        1.11f, 1.16f, 1.08f, 0.056f, 0.014f, 1.05f,
                        0.012f, 0.042f, 0.082f, 1.16f, 1.00f, 0.78f,
                        0.34f, 0.60f, 0.66f, 0.95f);
                case RingRoadId: // cold motorway cyan, sodium gantries
                    return new NightStageGrade(RingRoadId,
                        1.07f, 1.22f, 1.12f, 0.044f, 0.017f, 1.15f,
                        0.006f, 0.058f, 0.090f, 1.08f, 1.00f, 0.86f,
                        0.37f, 0.55f, 0.59f, 1.15f);
                default: // cairo_night: teal shadows, sodium-orange highlights
                    return new NightStageGrade(CairoNightId,
                        1.09f, 1.26f, 1.10f, 0.048f, 0.016f, 1.25f,
                        0.006f, 0.055f, 0.095f, 1.14f, 0.97f, 0.80f,
                        0.38f, 0.55f, 0.58f, 1.25f);
            }
        }

        /// <summary>
        /// Tier fold-in. ACES/LUT amounts grow with tier but cap below the
        /// base merge values (ACES 1.0 / LUT 1.0 on High+): in gamma space
        /// that full blend is the washed look. Low keeps a real grade
        /// (ACES shoulder 0.35, LUT 0.50, composite always on) because the
        /// composite is a single pass; Low sheds bloom/reflections instead.
        /// Grain is tier-gated (off Low, subtle Mid+) and always off under
        /// reduced-motion or the user toggle.
        /// </summary>
        public static GradeFoldIn FoldInFor(
            MobileRenderTier tier, string stageId,
            bool reducedMotion, bool grainUserEnabled)
        {
            float aces, lut, grain, bloomScale, thresholdOffset;
            bool ca;
            switch (tier)
            {
                // G95 tier gating: Low keeps the full grade identity
                // (composite always on) with reduced bloom; bloom
                // grows with tier. HUD is screen-space overlay, drawn
                // after OnRenderImage, so bloom never washes it.
                case MobileRenderTier.Low:
                    aces = 0.35f; lut = 0.50f; grain = 0f; ca = false;
                    bloomScale = 0.45f; thresholdOffset = 0.10f; break;
                case MobileRenderTier.Mid:
                    aces = 0.60f; lut = 0.70f; grain = 0.008f; ca = false;
                    bloomScale = 0.80f; thresholdOffset = 0.04f; break;
                case MobileRenderTier.High:
                    aces = 0.80f; lut = 0.82f; grain = 0.016f; ca = true;
                    bloomScale = 1.0f; thresholdOffset = 0f; break;
                case MobileRenderTier.Ultra:
                    aces = 0.85f; lut = 0.85f; grain = 0.020f; ca = true;
                    bloomScale = 1.12f; thresholdOffset = -0.02f; break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tier));
            }
            if (reducedMotion || !grainUserEnabled) grain = 0f;
            var g = GradeForStage(stageId);
            var tierGrade = new NightStageGrade(
                g.StageId, g.Exposure, g.Saturation, g.Contrast,
                g.ShadowLift, g.BlackPoint, g.SplitToneStrength,
                g.ShadowR, g.ShadowG, g.ShadowB,
                g.HighlightR, g.HighlightG, g.HighlightB,
                g.VignetteIntensity, g.VignetteSmoothness,
                g.BloomThreshold + thresholdOffset,
                g.BloomIntensity * bloomScale);
            return new GradeFoldIn(
                tierGrade, aces, acesExposure: 1.25f,
                acesKnee: 0.55f, lut, grain, ca, compositeAlwaysOn: true);
        }

        /// <summary>Narkowicz ACES approximation, same curve as the base
        /// shader, exposed for tests/tuning. AcesFilm(0.5) = 0.616: applied
        /// full-frame in gamma space it lifts midtones +23% toward grey,
        /// which is why FoldInFor only blends it above the knee.</summary>
        public static float AcesFilm(float x)
        {
            if (!(x > 0f)) return 0f;
            var y = x * (2.51f * x + 0.03f) / (x * (2.43f * x + 0.59f) + 0.14f);
            return y < 0f ? 0f : y > 1f ? 1f : y;
        }

        /// <summary>
        /// Shoulder-only ACES: identity below the knee, filmic roll-off
        /// above it, normalised so 1.0 stays 1.0 (emissives &gt;1 compress
        /// toward white instead of clipping flat). Mirrored in the
        /// GradePerfGrade shader; keep the two in sync.
        /// </summary>
        public static float AcesShoulder(float x, float amount, float exposure, float knee)
        {
            if (amount <= 0f || x <= knee) return x;
            var norm = AcesFilm(exposure);
            var filmic = norm > 0.0001f ? AcesFilm(x * exposure) / norm : x;
            var t = SmoothStep(knee, 1.0f, x) * Clamp01(amount);
            return x + (filmic - x) * t;
        }

        /// <summary>
        /// CPU mirror of the GradePerfGrade composite grade section
        /// (bloom/vignette/speed-lines/flash/grain excluded: they are
        /// spatial/temporal). Order: exposure -> shadow lift/black point
        /// -> split tone -> contrast about a night pivot (0.42, so shadows
        /// are not crushed by the contrast slope) -> saturation ->
        /// ACES shoulder. LUT is applied by the shader after this; the LUT
        /// math itself is pinned in SplitToneLutPolicy.
        /// </summary>
        public static void GradeRgb(
            GradeFoldIn foldIn, float r, float g, float b,
            out float outR, out float outG, out float outB)
        {
            var grade = foldIn.Grade;
            r *= grade.Exposure; g *= grade.Exposure; b *= grade.Exposure;

            r = LiftBlack(r, grade); g = LiftBlack(g, grade); b = LiftBlack(b, grade);

            var luma = Luma(r, g, b);
            var shadowW = (1f - Clamp01(luma));
            shadowW *= shadowW * grade.SplitToneStrength * CompositeSplitShare;
            var highlightW = Clamp01(luma);
            highlightW *= highlightW * grade.SplitToneStrength * CompositeSplitShare;
            r += grade.ShadowR * shadowW;
            g += grade.ShadowG * shadowW;
            b += grade.ShadowB * shadowW;
            r *= 1f + (grade.HighlightR - 1f) * highlightW;
            g *= 1f + (grade.HighlightG - 1f) * highlightW;
            b *= 1f + (grade.HighlightB - 1f) * highlightW;

            const float pivot = 0.42f;
            r = (r - pivot) * grade.Contrast + pivot;
            g = (g - pivot) * grade.Contrast + pivot;
            b = (b - pivot) * grade.Contrast + pivot;

            luma = Luma(r, g, b);
            r = luma + (r - luma) * grade.Saturation;
            g = luma + (g - luma) * grade.Saturation;
            b = luma + (b - luma) * grade.Saturation;

            outR = AcesShoulder(r, foldIn.AcesAmount, foldIn.AcesExposure, foldIn.AcesKnee);
            outG = AcesShoulder(g, foldIn.AcesAmount, foldIn.AcesExposure, foldIn.AcesKnee);
            outB = AcesShoulder(b, foldIn.AcesAmount, foldIn.AcesExposure, foldIn.AcesKnee);
        }

        private static float LiftBlack(float x, NightStageGrade grade)
        {
            // Lift fades out as the pixel brightens so only true shadows
            // open up; black point then re-anchors the floor.
            var lifted = x + grade.ShadowLift * (1f - Clamp01(x));
            return (lifted - grade.BlackPoint) / (1f - grade.BlackPoint);
        }

        public static float Luma(float r, float g, float b) =>
            r * 0.2126f + g * 0.7152f + b * 0.0722f;

        public static string NormalizeStageId(string stageId)
        {
            if (string.IsNullOrWhiteSpace(stageId)) return CairoNightId;
            var id = stageId.Trim().ToLowerInvariant();
            foreach (var known in StageIds)
                if (id == known) return id;
            return CairoNightId;
        }

        /// <summary>Throws if any stage/tier value leaves the readability
        /// guardrails. Called from tests; safe to call at boot in debug.</summary>
        public static void ValidateContract()
        {
            foreach (var id in StageIds)
            {
                var grade = GradeForStage(id);
                if (grade.StageId != id)
                    throw new InvalidOperationException("Stage grade id mismatch: " + id);
                if (grade.Exposure < MinExposure || grade.Exposure > MaxExposure)
                    throw new InvalidOperationException(id + ": exposure outside readable band.");
                if (grade.Saturation < MinSaturation || grade.Saturation > MaxSaturation)
                    throw new InvalidOperationException(id + ": saturation outside band.");
                if (grade.VignetteIntensity > MaxVignette)
                    throw new InvalidOperationException(id + ": vignette crushes corners.");
                // Split-tone direction: teal shadows (B>G>R), warm highlights.
                if (!(grade.ShadowB > grade.ShadowG && grade.ShadowG >= grade.ShadowR))
                    throw new InvalidOperationException(id + ": shadow tint is not teal.");
                if (!(grade.HighlightR >= grade.HighlightG && grade.HighlightR > grade.HighlightB) &&
                    id != NileCornicheId && id != DowntownId)
                    throw new InvalidOperationException(id + ": highlight tint is not warm.");
                if (grade.BloomThreshold < 0.50f || grade.BloomThreshold > 0.75f)
                    throw new InvalidOperationException(id + ": bloom threshold outside neon band.");
                if (grade.BloomIntensity < 0.80f || grade.BloomIntensity > 1.45f)
                    throw new InvalidOperationException(id + ": bloom intensity outside neon band.");
                if (grade.SplitToneStrength < 0.90f || grade.SplitToneStrength > 1.40f)
                    throw new InvalidOperationException(id + ": split tone outside teal-orange band.");
                if (grade.ShadowLift <= grade.BlackPoint)
                    throw new InvalidOperationException(id + ": shadow lift must beat black point.");
            }

            var previousAces = -1f;
            foreach (var tier in new[]
                     { MobileRenderTier.Low, MobileRenderTier.Mid,
                       MobileRenderTier.High, MobileRenderTier.Ultra })
            {
                var foldIn = FoldInFor(tier, CairoNightId, false, true);
                if (!foldIn.CompositeAlwaysOn)
                    throw new InvalidOperationException(tier + ": grade composite must stay on.");
                if (foldIn.AcesAmount >= 1f || foldIn.LutAmount >= 1f)
                    throw new InvalidOperationException(tier + ": full ACES/LUT blend washes gamma.");
                if (foldIn.AcesAmount < previousAces)
                    throw new InvalidOperationException("ACES amount must grow with tier.");
                previousAces = foldIn.AcesAmount;
                if (foldIn.Grain > MaxGrain)
                    throw new InvalidOperationException(tier + ": grain too strong.");
                if (FoldInFor(tier, CairoNightId, true, true).Grain != 0f)
                    throw new InvalidOperationException(tier + ": reduced-motion must kill grain.");
                if (FoldInFor(tier, CairoNightId, false, false).Grain != 0f)
                    throw new InvalidOperationException(tier + ": user toggle must kill grain.");
            }
            if (FoldInFor(MobileRenderTier.Low, CairoNightId, false, true).Grain != 0f)
                throw new InvalidOperationException("Low tier grain must be off.");
        }

        internal static float Clamp01(float v)
        {
            if (float.IsNaN(v)) return 0f;
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            var t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
