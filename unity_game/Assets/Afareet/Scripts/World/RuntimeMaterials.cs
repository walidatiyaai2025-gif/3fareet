using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    public static class RuntimeMaterials
    {
        private static readonly Dictionary<LitKey, Material> LitCache = new();
        // Named materials are keyed by a full-parameter fingerprint
        // (see LitCacheKey/GlassCacheKey), NOT by name alone: reusing a
        // name with a different colour/emission/etc. must not silently
        // return the first material, and a Lit and a Glass material
        // sharing a name must not collide. Material.name still carries
        // the documented slot name.
        private static readonly Dictionary<string, Material> NamedCache = new();
        private static readonly Dictionary<LitKey, Material> TrailCache = new();
        private static Shader litShader;
        private static Shader trailShader;
        private static Shader glassShader;

        public static int CachedMaterialCount => LitCache.Count + NamedCache.Count + TrailCache.Count;

        /// <summary>Full AfareetLit parameter set (AAA materials). The
        /// plain Lit() overload below is the legacy subset; defaults here
        /// reproduce it exactly.</summary>
        public struct LitParams
        {
            public string Name;
            public Color Color;
            public float Metallic;
            public float Smoothness;
            public float Emission;
            public Color EmissionColor;   // used when EmissionIsColor
            public bool EmissionIsColor;
            public Texture AlbedoMap;
            public Texture EmissionMap;
            public Vector2 Tiling;
            public bool UseVertexColor;
            public float Clearcoat;
            public float ClearcoatSmoothness;
            public Color FresnelColor;
            public float FresnelPower;

            public static LitParams Create(string name, Color color, float metallic, float smoothness) =>
                new()
                {
                    Name = name, Color = color, Metallic = metallic, Smoothness = smoothness,
                    Tiling = Vector2.one, ClearcoatSmoothness = .92f, FresnelPower = 3f,
                };
        }

        /// <summary>Cached named AfareetLit material. Name is the
        /// material name (car-builder slots are documented by name:
        /// CarPaintVertexColor, CarBrightTrim, ...); the cache key
        /// additionally fingerprints every parameter, so colour/emission
        /// variants under one name stay distinct even if a caller
        /// forgets to fold the variant into the name.</summary>
        public static Material Lit(in LitParams p)
        {
            string key = LitCacheKey(p);
            if (NamedCache.TryGetValue(key, out var cached) && cached != null) return cached;
            litShader ??= Resources.Load<Shader>("AfareetLit");
            if (litShader == null) throw new MissingReferenceException("AfareetLit shader is missing from Resources.");
            var material = new Material(litShader) { name = p.Name };
            material.SetColor("_Color", p.Color);
            material.SetColor("_EmissionColor",
                p.EmissionIsColor ? p.EmissionColor : p.Color * p.Emission);
            material.SetFloat("_Metallic", p.Metallic);
            material.SetFloat("_Glossiness", p.Smoothness);
            if (p.AlbedoMap != null) material.SetTexture("_MainTex", p.AlbedoMap);
            if (p.EmissionMap != null) material.SetTexture("_EmissionMap", p.EmissionMap);
            material.SetTextureScale("_MainTex", p.Tiling == Vector2.zero ? Vector2.one : p.Tiling);
            material.SetTextureScale("_EmissionMap", p.Tiling == Vector2.zero ? Vector2.one : p.Tiling);
            // Hooks behind HasProperty: live on Afareet/RuntimeLit
            // today, harmless if a shader variant drops them.
            SetFloatIf(material, "_UseVertexColor", p.UseVertexColor ? 1f : 0f);
            SetFloatIf(material, "_Clearcoat", p.Clearcoat);
            SetFloatIf(material, "_ClearcoatSmoothness", p.ClearcoatSmoothness);
            if (material.HasProperty("_FresnelColor"))
                material.SetColor("_FresnelColor", p.FresnelColor);
            SetFloatIf(material, "_FresnelPower",
                p.FresnelPower <= 0f ? 3f : p.FresnelPower);
            NamedCache[key] = material;
            return material;
        }

        /// <summary>Cached named AfareetGlass material (transparent,
        /// fresnel alpha; see AfareetGlass.shader).</summary>
        public static Material Glass(string name, Color tint, Color reflection,
            float fresnelPower = 2.6f, float smoothness = .96f, bool useVertexColor = false)
        {
            string key = GlassCacheKey(name, tint, reflection,
                fresnelPower, smoothness, useVertexColor);
            if (NamedCache.TryGetValue(key, out var cached) && cached != null) return cached;
            glassShader ??= Resources.Load<Shader>("AfareetGlass");
            if (glassShader == null) throw new MissingReferenceException("AfareetGlass shader is missing from Resources.");
            var material = new Material(glassShader) { name = name };
            material.SetColor("_Color", tint);
            material.SetColor("_ReflectionColor", reflection);
            material.SetFloat("_FresnelPower", fresnelPower);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_UseVertexColor", useVertexColor ? 1f : 0f);
            NamedCache[key] = material;
            return material;
        }

        public static Material Lit(Color color, float metallic = .2f, float smoothness = .55f, float emission = 0f)
        {
            var key = new LitKey(color, metallic, smoothness, emission);
            if (LitCache.TryGetValue(key, out var cached) && cached != null) return cached;

            litShader ??= Resources.Load<Shader>("AfareetLit");
            if (litShader == null) throw new MissingReferenceException("AfareetLit shader is missing from Resources.");

            var material = new Material(litShader)
            {
                name = $"AFAREET_LIT_{key.GetHashCode():X8}"
            };
            material.SetColor("_Color", color);
            material.SetColor("_EmissionColor", color * emission);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Glossiness", smoothness);
            LitCache[key] = material;
            return material;
        }

        public static Material Trail(Color color)
        {
            var key = new LitKey(color, 0f, 0f, 0f);
            if (TrailCache.TryGetValue(key, out var cached) && cached != null) return cached;

            trailShader ??= Resources.Load<Shader>("AfareetTrail");
            if (trailShader == null) throw new MissingReferenceException("AfareetTrail shader is missing from Resources.");

            var material = new Material(trailShader)
            {
                name = $"AFAREET_TRAIL_{key.GetHashCode():X8}"
            };
            material.SetColor("_Color", color);
            TrailCache[key] = material;
            return material;
        }

        private static void SetFloatIf(Material m, string property, float value)
        {
            if (m.HasProperty(property)) m.SetFloat(property, value);
        }

        // Quantised fingerprints (1/10000): HDR emission colours (> 1)
        // and alpha survive, unlike a Color32 key which clamps both.
        private static int Q(float v) => Mathf.RoundToInt(v * 10000f);
        private static string Q(Color c) =>
            Q(c.r) + "," + Q(c.g) + "," + Q(c.b) + "," + Q(c.a);
        private static string TexId(Texture t) =>
            t == null ? "-" : t.GetInstanceID().ToString();

        private static string LitCacheKey(in LitParams p) => string.Concat(
            "lit|", p.Name, "|c", Q(p.Color),
            "|e", p.EmissionIsColor ? Q(p.EmissionColor) : Q(p.Emission),
            "|", Q(p.Metallic), ",", Q(p.Smoothness), ",",
            Q(p.Clearcoat), ",", Q(p.ClearcoatSmoothness), ",",
            Q(p.FresnelColor), ",", Q(p.FresnelPower),
            "|t", Q(p.Tiling.x), "x", Q(p.Tiling.y),
            p.UseVertexColor ? "|vc" : "",
            "|a", TexId(p.AlbedoMap), "|m", TexId(p.EmissionMap));

        private static string GlassCacheKey(string name, Color tint,
            Color reflection, float fresnelPower, float smoothness,
            bool useVertexColor) => string.Concat(
            "glass|", name, "|c", Q(tint), "|r", Q(reflection),
            "|", Q(fresnelPower), ",", Q(smoothness),
            useVertexColor ? "|vc" : "");

        /// <summary>Test hook: drop all cached materials (does not
        /// destroy them). Production code must not call this mid-race.</summary>
        public static void ClearCachesForTests()
        {
            LitCache.Clear();
            NamedCache.Clear();
            TrailCache.Clear();
        }

        private readonly struct LitKey : IEquatable<LitKey>
        {
            // Quantised float colour, not Color32: HDR (> 1) and
            // sub-1/255 variants must not collide in the cache.
            private readonly int r, g, b, a;
            private readonly int metallic;
            private readonly int smoothness;
            private readonly int emission;

            public LitKey(Color color, float metallic, float smoothness, float emission)
            {
                r = Q(color.r); g = Q(color.g); b = Q(color.b); a = Q(color.a);
                this.metallic = Mathf.RoundToInt(metallic * 1000f);
                this.smoothness = Mathf.RoundToInt(smoothness * 1000f);
                this.emission = Mathf.RoundToInt(emission * 1000f);
            }

            public bool Equals(LitKey other) =>
                r == other.r && g == other.g && b == other.b && a == other.a &&
                metallic == other.metallic &&
                smoothness == other.smoothness &&
                emission == other.emission;

            public override bool Equals(object obj) => obj is LitKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = r;
                    hash = (hash * 397) ^ g;
                    hash = (hash * 397) ^ b;
                    hash = (hash * 397) ^ a;
                    hash = (hash * 397) ^ metallic;
                    hash = (hash * 397) ^ smoothness;
                    hash = (hash * 397) ^ emission;
                    return hash;
                }
            }
        }
    }
}
