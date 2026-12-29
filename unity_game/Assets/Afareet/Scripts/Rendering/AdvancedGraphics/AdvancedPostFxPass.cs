using UnityEngine;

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
            // Single post owner (AfareetPostFxPass): Configure must never
            // re-enable this superseded chain, or bloom/ACES/grade stack
            // double. Values are kept only for the shared LUT/reference.
            enabled = false;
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
            const int size = 32;
            var lut = new Texture2D(size * size, size, TextureFormat.RGB24, false, true)
            {
                name = "AfareetProceduralLut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size * size];
            for (int b = 0; b < size; b++)
            for (int g = 0; g < size; g++)
            for (int r = 0; r < size; r++)
            {
                float fr = r / (size - 1f), fg = g / (size - 1f), fb = b / (size - 1f);
                // Gentle S-curve + teal-shadow / warm-highlight split tone.
                fr = SCurve(fr); fg = SCurve(fg); fb = SCurve(fb);
                float lum = fr * 0.299f + fg * 0.587f + fb * 0.114f;
                // Teal/gold split tone (§10): gold highlights (r up),
                // teal shadows (g+b up, b most).
                fr += (lum - 0.5f) * 0.04f;
                fg += (0.5f - lum) * 0.025f;
                fb += (0.5f - lum) * 0.05f;
                pixels[g * size * size + b * size + r] =
                    new Color(Mathf.Clamp01(fr), Mathf.Clamp01(fg), Mathf.Clamp01(fb));
            }
            lut.SetPixels(pixels);
            lut.Apply(false, true);
            return lut;
        }

        private static float SCurve(float x) =>
            Mathf.Clamp01(x + Mathf.Sin((x - 0.5f) * Mathf.PI) * 0.045f);

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (lut != null) Destroy(lut);
        }
    }
}
