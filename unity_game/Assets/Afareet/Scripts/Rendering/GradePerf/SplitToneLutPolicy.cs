using System;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>
    /// Procedural split-tone LUT generation (pure math, no UnityEngine).
    /// Replaces AdvancedPostFxPass.CreateLut's near-identity grade
    /// (S-curve 0.045, split tone 0.04/0.05 — too subtle to read as a
    /// night grade, yet still blended at LutAmount 1.0 on High) with a
    /// deliberate teal-shadow / orange-highlight LUT per stage, blended
    /// at the capped amounts in NightGradePolicy.FoldInFor.
    ///
    /// Layout matches the existing strip LUT and the shader's ApplyLut:
    /// size^3 entries, index = g*size*size + b*size + r, uploaded as a
    /// (size*size) x size texture. GradePerfLutFactory does the upload;
    /// the owner caches one texture per stage (32^3 RGB24 = 96 KB).
    /// </summary>
    public static class SplitToneLutPolicy
    {
        public const int DefaultSize = 32;

        /// <summary>
        /// Builds the LUT for a stage as interleaved RGB floats in [0,1].
        /// Per texel: gentle S-curve -> saturation lift -> split tone
        /// (teal weighted (1-luma)^2, orange weighted luma^2, both scaled
        /// by the stage SplitToneStrength). Neutral greys stay close to
        /// neutral in the midtones so white headlights/HUD-adjacent
        /// brights do not tint; shadows lean teal, highlights lean warm.
        /// </summary>
        public static float[] BuildLut(string stageId, int size = DefaultSize)
        {
            if (size < 4 || size > 64)
                throw new ArgumentOutOfRangeException(nameof(size), "LUT size must be 4..64.");
            var grade = NightGradePolicy.GradeForStage(stageId);
            var lut = new float[size * size * size * 3];
            var inv = 1f / (size - 1);

            for (var b = 0; b < size; b++)
            for (var g = 0; g < size; g++)
            for (var r = 0; r < size; r++)
            {
                float fr = SCurve(r * inv), fg = SCurve(g * inv), fb = SCurve(b * inv);

                var luma = NightGradePolicy.Luma(fr, fg, fb);
                const float lutSaturation = 1.12f; // G95
                fr = luma + (fr - luma) * lutSaturation;
                fg = luma + (fg - luma) * lutSaturation;
                fb = luma + (fb - luma) * lutSaturation;

                luma = NightGradePolicy.Clamp01(NightGradePolicy.Luma(fr, fg, fb));
                var shadowW = (1f - luma) * (1f - luma) * grade.SplitToneStrength;
                var highlightW = luma * luma * grade.SplitToneStrength;
                // Half the composite split-tone weights: LUT + composite
                // together reach the authored strength, neither alone
                // doubles it (single-owner, no stacked grade).
                fr += grade.ShadowR * shadowW * 0.55f;
                fg += grade.ShadowG * shadowW * 0.55f;
                fb += grade.ShadowB * shadowW * 0.55f;
                fr *= 1f + (grade.HighlightR - 1f) * highlightW * 0.55f;
                fg *= 1f + (grade.HighlightG - 1f) * highlightW * 0.55f;
                fb *= 1f + (grade.HighlightB - 1f) * highlightW * 0.55f;

                var i = (g * size * size + b * size + r) * 3;
                lut[i] = NightGradePolicy.Clamp01(fr);
                lut[i + 1] = NightGradePolicy.Clamp01(fg);
                lut[i + 2] = NightGradePolicy.Clamp01(fb);
            }
            return lut;
        }

        /// <summary>Sample with the same trilinear-ish strip interpolation
        /// the shader performs (bilinear in RG, lerp between blue slices),
        /// for tests and CPU previews.</summary>
        public static void Sample(
            float[] lut, int size, float r, float g, float b,
            out float outR, out float outG, out float outB)
        {
            if (lut == null) throw new ArgumentNullException(nameof(lut));
            r = NightGradePolicy.Clamp01(r) * (size - 1);
            g = NightGradePolicy.Clamp01(g) * (size - 1);
            b = NightGradePolicy.Clamp01(b) * (size - 1);
            int r0 = (int)r, g0 = (int)g, b0 = (int)b;
            int r1 = Math.Min(r0 + 1, size - 1);
            int g1 = Math.Min(g0 + 1, size - 1);
            int b1 = Math.Min(b0 + 1, size - 1);
            float tr = r - r0, tg = g - g0, tb = b - b0;

            outR = Trilinear(lut, size, 0, r0, r1, g0, g1, b0, b1, tr, tg, tb);
            outG = Trilinear(lut, size, 1, r0, r1, g0, g1, b0, b1, tr, tg, tb);
            outB = Trilinear(lut, size, 2, r0, r1, g0, g1, b0, b1, tr, tg, tb);
        }

        private static float Trilinear(
            float[] lut, int size, int channel,
            int r0, int r1, int g0, int g1, int b0, int b1,
            float tr, float tg, float tb)
        {
            float At(int r, int g, int b) =>
                lut[(g * size * size + b * size + r) * 3 + channel];
            var c00 = At(r0, g0, b0) + (At(r1, g0, b0) - At(r0, g0, b0)) * tr;
            var c10 = At(r0, g1, b0) + (At(r1, g1, b0) - At(r0, g1, b0)) * tr;
            var c01 = At(r0, g0, b1) + (At(r1, g0, b1) - At(r0, g0, b1)) * tr;
            var c11 = At(r0, g1, b1) + (At(r1, g1, b1) - At(r0, g1, b1)) * tr;
            var c0 = c00 + (c10 - c00) * tg;
            var c1 = c01 + (c11 - c01) * tg;
            return c0 + (c1 - c0) * tb;
        }

        /// <summary>Gentle filmic S: opens lower-mids slightly, rolls
        /// upper-mids; endpoints pinned (0->0, 1->1).</summary>
        public static float SCurve(float x)
        {
            x = NightGradePolicy.Clamp01(x);
            return NightGradePolicy.Clamp01(
                x + (float)Math.Sin((x - 0.5f) * Math.PI) * 0.07f);
        }
    }
}
