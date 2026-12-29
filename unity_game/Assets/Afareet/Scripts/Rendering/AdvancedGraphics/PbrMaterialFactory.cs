using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Creates cached Afareet/Pbr materials with the procedural PBR
    /// texture set for a surface applied. Single creation site stage
    /// palettes / MaterialLibrary / the instanced-prop collector use to
    /// switch road, water and glass (and emissive props) onto the
    /// advanced shader. Returns null when the shader is unavailable so
    /// callers keep their Afareet/RuntimeLit fallback.
    /// Cache keys fingerprint EVERY parameter (colour, emission,
    /// metallic, smoothness, reflection, clearcoat/fresnel hooks,
    /// tiling, tier texture size), not just the name: two callers that
    /// reuse a name with different parameters get different materials
    /// instead of silently sharing the first one. A tier change is
    /// picked up on the next stage build (live materials are not
    /// re-textured mid-race).
    ///
    /// Clearcoat/fresnel/vertex-colour are hooks: Afareet/Pbr does not
    /// declare those properties yet (Afareet/RuntimeLit does), so they
    /// are applied only behind HasProperty guards and become live with
    /// no call-site change if/when the PBR shader gains them. The
    /// values still enter the cache key so materials differing only by
    /// a hook never collide once the shader supports it.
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
            Color emissionColor, Vector2 tiling, float reflectionStrength = 0.6f,
            float clearcoat = 0f, float clearcoatSmoothness = 0.92f,
            Color fresnelColor = default, float fresnelPower = 3f,
            bool useVertexColor = false)
        {
            var shader = PbrShader();
            if (shader == null) return null;
            var settings = CurrentSettings;
            Vector2 tile = tiling == Vector2.zero ? Vector2.one : tiling;
            string key = CacheKey(name, color, surface, settings.PbrTextureSize,
                wetness, metallic, smoothness, emissionColor, tile,
                reflectionStrength, clearcoat, clearcoatSmoothness,
                fresnelColor, fresnelPower, useVertexColor);
            if (Cache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var material = new Material(shader) { name = name };
            material.SetColor("_Color", color);
            material.SetFloat("_Wetness", Mathf.Clamp01(wetness));
            material.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            material.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            material.SetFloat("_ReflectionStrength", Mathf.Clamp01(reflectionStrength));
            // Emission colour is intentionally NOT clamped: values > 1
            // are the HDR multiplier over the LDR (RGBA32, clamped to
            // 0..1) emission map. Clamping here would kill bloom feed.
            material.SetColor("_EmissionColor", emissionColor);
            SetFloatIf(material, "_Clearcoat", Mathf.Clamp01(clearcoat));
            SetFloatIf(material, "_ClearcoatSmoothness",
                Mathf.Clamp01(clearcoatSmoothness));
            SetColorIf(material, "_FresnelColor", fresnelColor);
            SetFloatIf(material, "_FresnelPower",
                fresnelPower <= 0f ? 3f : fresnelPower);
            SetFloatIf(material, "_UseVertexColor", useVertexColor ? 1f : 0f);
            ProceduralPbrTextures.ApplyToMaterial(material, surface, settings, tile);
            // Emissive props (lamp lanterns, windows, neon) whose set has
            // no emission map: a white map keeps the flat emission
            // colour instead of multiplying it by the shader's black
            // default. Sets WITH a map (facade/glass/neon strip) keep
            // their pattern; ApplyToMaterial already tiled it.
            if (emissionColor.maxColorComponent > 0.001f &&
                material.HasProperty("_EmissionMap") &&
                material.GetTexture("_EmissionMap") == null)
            {
                material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                material.SetTextureScale("_EmissionMap", tile);
            }
            Cache[key] = material;
            return material;
        }

        /// <summary>Deterministic full-parameter cache fingerprint.
        /// Quantised to 1/1000 so float noise does not mint duplicates,
        /// but HDR emission (&gt; 1) and alpha survive quantisation.</summary>
        public static string CacheKey(string name, Color color, PbrSurface surface,
            int textureSize, float wetness, float metallic, float smoothness,
            Color emissionColor, Vector2 tiling, float reflectionStrength,
            float clearcoat, float clearcoatSmoothness, Color fresnelColor,
            float fresnelPower, bool useVertexColor)
        {
            return string.Concat(
                name, "|", ((int)surface).ToString(CultureInfo.InvariantCulture),
                "|", textureSize.ToString(CultureInfo.InvariantCulture),
                "|c", Q(color), "|e", Q(emissionColor), "|f", Q(fresnelColor),
                "|", Q(wetness), ",", Q(metallic), ",", Q(smoothness), ",",
                Q(reflectionStrength), ",", Q(clearcoat), ",",
                Q(clearcoatSmoothness), ",", Q(fresnelPower),
                "|t", Q(tiling.x), "x", Q(tiling.y),
                useVertexColor ? "|vc" : "");
        }

        private static string Q(float v) =>
            Mathf.RoundToInt(v * 1000f).ToString(CultureInfo.InvariantCulture);

        private static string Q(Color c) =>
            Q(c.r) + "," + Q(c.g) + "," + Q(c.b) + "," + Q(c.a);

        private static void SetFloatIf(Material m, string property, float value)
        {
            if (m.HasProperty(property)) m.SetFloat(property, value);
        }

        private static void SetColorIf(Material m, string property, Color value)
        {
            if (m.HasProperty(property)) m.SetColor(property, value);
        }

        /// <summary>
        /// PBR twin of an existing RuntimeLit palette material, for
        /// instanced props: colour / emission / metallic / smoothness /
        /// tiling and the clearcoat/fresnel/vertex-colour hooks carry
        /// over, and the PBR surface is inferred (see InferSurface)
        /// instead of forcing every prop onto the concrete set. The
        /// source albedo/emission MAPS do not carry over: the inferred
        /// procedural set replaces them, so a bespoke painted map is
        /// lost (its flat colours are not). Null if no PBR shader.
        /// </summary>
        public static Material FromLitMaterial(Material source, float wetness)
        {
            if (source == null) return null;
            float metallic = GetFloat(source, "_Metallic", 0f);
            float smoothness = GetFloat(source, "_Glossiness", 0.5f);
            float clearcoat = GetFloat(source, "_Clearcoat", 0f);
            return FromLitMaterial(source, wetness,
                InferSurface(source.name, metallic, smoothness, clearcoat, wetness));
        }

        /// <summary>FromLitMaterial with an explicit surface, for callers
        /// that know the prop's role better than the name heuristic.</summary>
        public static Material FromLitMaterial(Material source, float wetness,
            PbrSurface surface)
        {
            if (source == null) return null;
            Color color = source.HasProperty("_Color")
                ? source.GetColor("_Color") : Color.white;
            Color emission = source.HasProperty("_EmissionColor")
                ? source.GetColor("_EmissionColor") : Color.black;
            float metallic = GetFloat(source, "_Metallic", 0f);
            float smoothness = GetFloat(source, "_Glossiness", 0.5f);
            Vector2 tiling = source.HasProperty("_MainTex")
                ? source.GetTextureScale("_MainTex") : Vector2.one;
            return Create("PBR_PROP_" + source.name, color, surface,
                wetness, metallic, smoothness, emission, tiling, 0.45f,
                clearcoat: GetFloat(source, "_Clearcoat", 0f),
                clearcoatSmoothness: GetFloat(source, "_ClearcoatSmoothness", 0.92f),
                fresnelColor: source.HasProperty("_FresnelColor")
                    ? source.GetColor("_FresnelColor") : Color.black,
                fresnelPower: GetFloat(source, "_FresnelPower", 3f),
                useVertexColor: GetFloat(source, "_UseVertexColor", 0f) > 0.5f);
        }

        /// <summary>Name/parameter heuristic for a prop's PBR surface.
        /// Explicit role words win; otherwise high metallic reads as
        /// bare metal and clearcoat+gloss as paint. Concrete is the
        /// neutral fallback, no longer the only outcome.</summary>
        public static PbrSurface InferSurface(string materialName, float metallic,
            float smoothness, float clearcoat, float wetness)
        {
            string n = (materialName ?? "").ToLowerInvariant();
            if (n.Contains("neon") || n.Contains("edgestrip") ||
                n.Contains("edge_strip") || n.Contains("lightstrip"))
                return PbrSurface.NeonStrip;
            if (n.Contains("glass") || n.Contains("window"))
                return PbrSurface.Glass;
            if (n.Contains("facade") || n.Contains("building"))
                return PbrSurface.BuildingFacade;
            if (n.Contains("water") || n.Contains("river") || n.Contains("nile"))
                return PbrSurface.Water;
            if (n.Contains("asphalt") || n.Contains("road"))
                return wetness > 0.5f ? PbrSurface.WetRoad : PbrSurface.Asphalt;
            if (n.Contains("sand") || n.Contains("desert"))
                return PbrSurface.DesertSand;
            if (n.Contains("paint")) return PbrSurface.CarPaint;
            if (n.Contains("metal") || n.Contains("steel") ||
                n.Contains("trim") || n.Contains("rim") ||
                n.Contains("brake") || n.Contains("chrome") ||
                n.Contains("iron") || n.Contains("rail"))
                return PbrSurface.Metal;
            if (metallic >= 0.7f) return PbrSurface.Metal;
            if (clearcoat > 0.05f && smoothness >= 0.8f)
                return PbrSurface.CarPaint;
            return PbrSurface.Concrete;
        }

        private static float GetFloat(Material m, string property, float fallback) =>
            m.HasProperty(property) ? m.GetFloat(property) : fallback;

        /// <summary>Test hook: drop cached materials (does not destroy
        /// them) so a test can observe fresh creation. Production code
        /// must not call this mid-race.</summary>
        public static void ClearCacheForTests() => Cache.Clear();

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
