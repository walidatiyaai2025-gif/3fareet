using UnityEngine;
using Afareet.Rendering.GradePerf;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// SUPERSEDED as a runtime chain: bloom/ACES/LUT grading is folded
    /// into the single post owner, AfareetPostFxPass (see
    /// StageGraphicsProfiles.PostMergeFor), and AdvancedGraphicsBootstrap
    /// disables any instance of this component so the two chains never
    /// stack. The class remains as the LUT generator the owner uses and
    /// as a reference implementation of the advanced composite.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class AdvancedPostFxPass : MonoBehaviour
    {
        private Material material;
        private Texture2D lut;
        private AdvancedGraphicsSettings settings;
        private StageGrade grade;
        private bool configured;

        public void Configure(AdvancedGraphicsSettings s, StageGrade stageGrade)
        {
            settings = s;
            grade = stageGrade;
            configured = true;
            enabled = s.Bloom || s.ColorGrading;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!configured || (!settings.Bloom && !settings.ColorGrading))
            {
                Graphics.Blit(source, destination);
                return;
            }
            EnsureMaterial();
            if (material == null) { Graphics.Blit(source, destination); return; }

            RenderTexture bloom = null;
            if (settings.Bloom)
            {
                material.SetFloat("_Threshold", settings.BloomThreshold);
                material.SetFloat("_SoftKnee", settings.BloomSoftKnee);
                int w = Mathf.Max(8, source.width / 2);
                int h = Mathf.Max(8, source.height / 2);
                var current = RenderTexture.GetTemporary(w, h, 0, source.format);
                Graphics.Blit(source, current, material, 0); // bright pass
                for (int mip = 1; mip < settings.BloomMips && w > 8 && h > 8; mip++)
                {
                    w /= 2; h /= 2;
                    var next = RenderTexture.GetTemporary(w, h, 0, source.format);
                    material.SetVector("_BlurDir", new Vector4(1f, 0f, 0f, 0f));
                    Graphics.Blit(current, next, material, 1);
                    RenderTexture.ReleaseTemporary(current);
                    current = next;
                    var blurV = RenderTexture.GetTemporary(w, h, 0, source.format);
                    material.SetVector("_BlurDir", new Vector4(0f, 1f, 0f, 0f));
                    Graphics.Blit(current, blurV, material, 1);
                    RenderTexture.ReleaseTemporary(current);
                    current = blurV;
                }
                bloom = current;
            }

            material.SetTexture("_BloomTex",
                bloom != null ? (Texture)bloom : Texture2D.blackTexture);
            material.SetFloat("_BloomIntensity",
                settings.Bloom ? settings.BloomIntensity * grade.BloomIntensity : 0f);
            material.SetFloat("_Exposure", settings.Exposure * grade.Exposure);
            material.SetFloat("_Saturation", settings.Saturation * grade.Saturation);
            material.SetFloat("_Contrast", settings.Contrast * grade.Contrast);
            material.SetColor("_Tint", new Color(grade.TintR, grade.TintG, grade.TintB, 1f));
            material.SetFloat("_Grain", settings.FilmGrain);
            material.SetFloat("_TimeSeed", Time.time % 10f);
            material.SetTexture("_LutTex", EnsureLut());
            Graphics.Blit(source, destination, material, 2); // composite + grade
            if (bloom != null) RenderTexture.ReleaseTemporary(bloom);
        }

        private void EnsureMaterial()
        {
            if (material != null) return;
            var shader = Shader.Find("Afareet/AdvancedPost");
            if (shader != null)
                material = new Material(shader) { name = "AfareetAdvancedPost" };
        }

        private Texture2D EnsureLut() => lut ??= CreateLut();

        /// <summary>Procedural 32^3 LUT strip (1024x32), warm-neon
        /// identity grade. Shared with the single post owner
        /// (AfareetPostFxPass), which caches its own instance.</summary>
        public static Texture2D CreateLut()
        {
            // G95: same teal-shadow/orange-highlight LUT the single
            // post owner uses (SplitToneLutPolicy, cairo_night), not
            // the old near-identity grade. This pass stays disabled
            // at runtime; it only remains a LUT generator/reference.
            const int size = SplitToneLutPolicy.DefaultSize;
            var lut = new Texture2D(size * size, size, TextureFormat.RGB24, false, true)
            {
                name = "AfareetProceduralLut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var data = SplitToneLutPolicy.BuildLut(
                NightGradePolicy.CairoNightId, size);
            var pixels = new Color[size * size * size];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color(data[i * 3], data[i * 3 + 1], data[i * 3 + 2]);
            lut.SetPixels(pixels);
            lut.Apply(false, true);
            return lut;
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (lut != null) Destroy(lut);
        }
    }
}
