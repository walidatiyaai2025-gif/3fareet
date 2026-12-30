using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Creates cached Afareet/Pbr materials with the procedural PBR
    /// texture set for a surface applied. This is the single creation
    /// site stage palettes / MaterialLibrary / the instanced-prop
    /// collector use to switch road, water and glass (and emissive
    /// props) onto the advanced shader. Returns null when the shader is
    /// unavailable so callers keep their Afareet/RuntimeLit fallback.
    /// Cache keys include the tier texture size, so a tier change is
    /// picked up on the next stage build (live materials are not
    /// re-textured mid-race).
    /// </summary>
    public static class PbrMaterialFactory
    {
        private static readonly Dictionary<string, Material> Cache =
            new Dictionary<string, Material>();
        private static Shader pbrShader;
        private static bool shaderSearched;

        public static AdvancedGraphicsSettings CurrentSettings =>
            AdvancedGraphicsPolicy.ForTier(MobileRenderQualityController.CurrentTier);

        public static Material Create(string name, Color color, PbrSurface surface,
            float wetness, float metallic, float smoothness,
            Color emissionColor, Vector2 tiling, float reflectionStrength = 0.85f)
        {
            var shader = PbrShader();
            if (shader == null) return null;
            var settings = CurrentSettings;
            string key = name + "|" + surface + "|" + settings.PbrTextureSize +
                "|" + wetness.ToString("0.00") + "|" + tiling.x.ToString("0.0") +
                "x" + tiling.y.ToString("0.0");
            if (Cache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var material = new Material(shader) { name = name };
            material.SetColor("_Color", color);
            material.SetFloat("_Wetness", Mathf.Clamp01(wetness));
            material.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            material.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            material.SetFloat("_ReflectionStrength", Mathf.Clamp01(reflectionStrength));
            material.SetColor("_EmissionColor", emissionColor);
            ProceduralPbrTextures.ApplyToMaterial(material, surface, settings,
                tiling == Vector2.zero ? Vector2.one : tiling);
            // Emissive props (lamp lanterns, windows, neon) have no
            // emission map in their PBR set; a white map keeps the flat
            // emission colour instead of multiplying it by black.
            if (emissionColor.maxColorComponent > 0.001f &&
                material.GetTexture("_EmissionMap") == null)
                material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
            Cache[key] = material;
            return material;
        }

        /// <summary>
        /// PBR twin of an existing RuntimeLit palette material, for
        /// instanced props: colour / emission / metallic / smoothness
        /// carry over, detail comes from a neutral concrete set at low
        /// tiling so emissive boxes stay clean. Null if no PBR shader.
        /// </summary>
        public static Material FromLitMaterial(Material source, float wetness)
        {
            if (source == null) return null;
            Color color = source.HasProperty("_Color")
                ? source.GetColor("_Color") : Color.white;
            Color emission = source.HasProperty("_EmissionColor")
                ? source.GetColor("_EmissionColor") : Color.black;
            float metallic = source.HasProperty("_Metallic")
                ? source.GetFloat("_Metallic") : 0f;
            float smoothness = source.HasProperty("_Glossiness")
                ? source.GetFloat("_Glossiness") : 0.5f;
            return Create("PBR_PROP_" + source.name, color, PbrSurface.Concrete,
                wetness, metallic, smoothness, emission, Vector2.one, 0.60f);
        }

        private static Shader PbrShader()
        {
            if (!shaderSearched)
            {
                shaderSearched = true;
                pbrShader = Shader.Find("Afareet/Pbr") ??
                    Resources.Load<Shader>("AfareetPbr");
            }
            return pbrShader;
        }
    }
}
