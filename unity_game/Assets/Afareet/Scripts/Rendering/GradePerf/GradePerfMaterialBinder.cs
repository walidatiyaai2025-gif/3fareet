using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.GradePerf
{
    /// <summary>
    /// Fold-in API for the single post owner. AfareetPostFxPass keeps
    /// owning the chain (bloom RTs, speed lines, flash, weather deltas);
    /// the integrator replaces its grade-uniform block with one call:
    ///
    ///   var foldIn = NightGradePolicy.FoldInFor(
    ///       MobileRenderQualityController.CurrentTier, CurrentStageId,
    ///       ReducedMotion,
    ///       PlayerPrefs.GetInt(NightGradePolicy.GrainEnabledKey, 1) == 1);
    ///   GradePerfMaterialBinder.Apply(material, foldIn,
    ///       exposureScale, saturationScale, bloomScale, blueTint,
    ///       nitroBlend, guardrailStep);
    ///
    /// and swaps the material shader to Resources/GradePerfGrade
    /// (same pass indices 0/1/2 and uniform names as AfareetPostFx,
    /// plus _ShadowLift/_BlackPoint/_SplitTone/_AcesExposure/_AcesKnee).
    /// Values are absolute: do not also apply PostFxPolicy.GradeForStage
    /// or StageGraphicsProfiles.PostMergeFor on top (see MERGE_NOTES.md).
    /// </summary>
    public static class GradePerfMaterialBinder
    {
        private static readonly Dictionary<string, Texture2D> LutCache =
            new Dictionary<string, Texture2D>();

        /// <summary>Shader the owner should load instead of "AfareetPostFx".</summary>
        public const string ShaderResourcePath = "GradePerfGrade";

        public static void Apply(
            Material material, GradeFoldIn foldIn,
            float weatherExposureScale, float weatherSaturationScale,
            float weatherBloomScale, float weatherBlueTint,
            float nitroBlend01, int guardrailStep)
        {
            if (material == null) return;
            var grade = foldIn.Grade;
            var nitro = Mathf.Clamp01(nitroBlend01);

            material.SetFloat("_Exposure", grade.Exposure * weatherExposureScale);
            material.SetFloat("_Saturation", grade.Saturation * weatherSaturationScale);
            material.SetFloat("_Contrast", grade.Contrast);
            material.SetColor("_Tint", new Color(1f, 1f, 1f + weatherBlueTint, 1f));
            material.SetColor("_ShadowTint",
                new Color(grade.ShadowR, grade.ShadowG, grade.ShadowB, 1f));
            material.SetColor("_HighlightTint",
                new Color(grade.HighlightR, grade.HighlightG, grade.HighlightB, 1f));
            material.SetFloat("_ShadowLift", grade.ShadowLift);
            material.SetFloat("_BlackPoint", grade.BlackPoint);
            material.SetFloat("_SplitTone",
                grade.SplitToneStrength * NightGradePolicy.CompositeSplitShare);
            material.SetVector("_Vignette", new Vector4(
                grade.VignetteIntensity + nitro * 0.08f,
                grade.VignetteSmoothness, 0f, 0f));
            material.SetFloat("_BloomIntensity",
                grade.BloomIntensity * weatherBloomScale * (1f + nitro * 0.35f));
            material.SetFloat("_Threshold", grade.BloomThreshold);
            material.SetFloat("_AcesAmount", foldIn.AcesAmount);
            material.SetFloat("_AcesExposure", foldIn.AcesExposure);
            material.SetFloat("_AcesKnee", foldIn.AcesKnee);
            material.SetFloat("_LutAmount", foldIn.LutAmount);
            material.SetTexture("_LutTex", LutForStage(grade.StageId));
            material.SetFloat("_Grain",
                FpsGuardrailPolicy.EffectiveGrain(foldIn, guardrailStep));
            material.SetFloat("_ChromaticAberration",
                FpsGuardrailPolicy.EffectiveChromaticAberration(foldIn, guardrailStep)
                    ? 0.0016f + nitro * 0.0042f
                    : 0f);
        }

        /// <summary>Cached per-stage split-tone LUT (32^3 strip, 96 KB
        /// each, max 5 stages). Replaces AdvancedPostFxPass.CreateLut.</summary>
        public static Texture2D LutForStage(string stageId)
        {
            var id = NightGradePolicy.NormalizeStageId(stageId);
            if (LutCache.TryGetValue(id, out var cached) && cached != null)
                return cached;

            const int size = SplitToneLutPolicy.DefaultSize;
            var data = SplitToneLutPolicy.BuildLut(id, size);
            var lut = new Texture2D(size * size, size, TextureFormat.RGB24, false, true)
            {
                name = "GradePerfLut_" + id,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color[size * size * size];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = new Color(data[i * 3], data[i * 3 + 1], data[i * 3 + 2]);
            lut.SetPixels(pixels);
            lut.Apply(false, true);
            LutCache[id] = lut;
            return lut;
        }
    }
}
