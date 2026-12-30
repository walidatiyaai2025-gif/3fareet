using UnityEngine;
using Afareet.Vehicle;

namespace Afareet.World
{
    /// <summary>
    /// Per-stage colour-grading hooks (AAA materials, worker1), compatible
    /// with the built-in-RP post chain (AfareetPostFx shader /
    /// PostFxPolicy.StageGrade in the AAA integration): the numeric grade
    /// fields and shader property names below mirror that contract
    /// exactly, so <see cref="ApplyToPostMaterial"/> can drive the
    /// composite pass directly. Final integration: the numeric grade
    /// delegates to PostFxPolicy.GradeForStage (single source of truth;
    /// this file lives in the Vehicle assembly because Vehicle refs
    /// World, not vice versa) and only the fog/ambient/key-light/wet
    /// fields are kept here. Stage ids match StageRegistry.
    /// </summary>
    public readonly struct StageMaterialGrade
    {
        public StageMaterialGrade(
            float exposure, float saturation, float contrast,
            Color tint, Color shadowTint, Color highlightTint,
            float bloomThreshold, float bloomIntensity, Color bloomTint,
            float vignetteIntensity, float vignetteSmoothness,
            Color fogColor, Color ambientTint, Color keyLightColor, bool wetRoads)
        {
            Exposure = exposure;
            Saturation = saturation;
            Contrast = contrast;
            Tint = tint;
            ShadowTint = shadowTint;
            HighlightTint = highlightTint;
            BloomThreshold = bloomThreshold;
            BloomIntensity = bloomIntensity;
            BloomTint = bloomTint;
            VignetteIntensity = vignetteIntensity;
            VignetteSmoothness = vignetteSmoothness;
            FogColor = fogColor;
            AmbientTint = ambientTint;
            KeyLightColor = keyLightColor;
            WetRoads = wetRoads;
        }

        public float Exposure { get; }
        public float Saturation { get; }
        public float Contrast { get; }
        public Color Tint { get; }
        public Color ShadowTint { get; }
        public Color HighlightTint { get; }
        public float BloomThreshold { get; }
        public float BloomIntensity { get; }
        public Color BloomTint { get; }
        public float VignetteIntensity { get; }
        public float VignetteSmoothness { get; }
        public Color FogColor { get; }
        public Color AmbientTint { get; }
        public Color KeyLightColor { get; }
        /// <summary>True when the stage should use MaterialLibrary.Asphalt(wet).</summary>
        public bool WetRoads { get; }
    }

    public static class StageGradeHooks
    {
        public const string CairoNightId = "cairo_night";
        public const string NileCornicheId = "nile_corniche";
        public const string DowntownId = "downtown";
        public const string GizaId = "giza";
        public const string RingRoadId = "ring_road";

        public static StageMaterialGrade GradeForStage(string stageId)
        {
            var g = PostFxPolicy.GradeForStage(stageId);
            Color fog, ambient, key;
            bool wet;
            switch (Normalize(stageId))
            {
                case NileCornicheId:
                    fog = new Color(.05f, .05f, .12f); ambient = new Color(.30f, .28f, .48f);
                    key = new Color(.75f, .80f, 1f); wet = true; break;
                case DowntownId:
                    fog = new Color(.07f, .04f, .12f); ambient = new Color(.38f, .26f, .48f);
                    key = new Color(1f, .85f, .95f); wet = true; break;
                case GizaId:
                    fog = new Color(.06f, .05f, .10f); ambient = new Color(.34f, .30f, .40f);
                    key = new Color(1f, .82f, .60f); wet = false; break;
                case RingRoadId:
                    fog = new Color(.04f, .07f, .12f); ambient = new Color(.26f, .36f, .50f);
                    key = new Color(.80f, .92f, 1f); wet = true; break;
                default:
                    fog = new Color(.04f, .06f, .11f); ambient = new Color(.28f, .36f, .50f);
                    key = new Color(.85f, .90f, 1f); wet = false; break;
            }
            return new StageMaterialGrade(
                g.Exposure, g.Saturation, g.Contrast,
                new Color(g.TintR, g.TintG, g.TintB),
                new Color(g.ShadowR, g.ShadowG, g.ShadowB),
                new Color(g.HighlightR, g.HighlightG, g.HighlightB),
                g.BloomThreshold, g.BloomIntensity,
                new Color(g.BloomR, g.BloomG, g.BloomB),
                g.VignetteIntensity, g.VignetteSmoothness,
                fog, ambient, key, wet);
        }

        /// <summary>Push the grade into an AfareetPostFx composite
        /// material. Property names are the post shader's contract;
        /// missing properties are ignored by Unity, so this is also safe
        /// against a plain blit material.</summary>
        public static void ApplyToPostMaterial(Material postMaterial, in StageMaterialGrade grade)
        {
            if (postMaterial == null) return;
            postMaterial.SetFloat("_Exposure", grade.Exposure);
            postMaterial.SetFloat("_Saturation", grade.Saturation);
            postMaterial.SetFloat("_Contrast", grade.Contrast);
            postMaterial.SetColor("_Tint", grade.Tint);
            postMaterial.SetColor("_ShadowTint", grade.ShadowTint);
            postMaterial.SetColor("_HighlightTint", grade.HighlightTint);
            postMaterial.SetFloat("_Threshold", grade.BloomThreshold);
            postMaterial.SetFloat("_BloomIntensity", grade.BloomIntensity);
            postMaterial.SetColor("_BloomTint", grade.BloomTint);
            postMaterial.SetVector("_Vignette",
                new Vector4(grade.VignetteIntensity, grade.VignetteSmoothness, 0f, 0f));
        }

        /// <summary>No-post fallback: fog + ambient toward the grade.
        /// Callers own restoring previous RenderSettings values.</summary>
        public static void ApplyToSceneLighting(in StageMaterialGrade grade)
        {
            RenderSettings.fogColor = grade.FogColor;
            RenderSettings.ambientLight = grade.AmbientTint;
        }

        private static string Normalize(string stageId)
        {
            if (string.IsNullOrWhiteSpace(stageId)) return CairoNightId;
            return stageId.Trim().ToLowerInvariant();
        }
    }
}
