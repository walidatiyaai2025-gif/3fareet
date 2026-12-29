using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    public static class RuntimeMaterials
    {
        private static readonly Dictionary<LitKey, Material> LitCache = new();
        private static readonly Dictionary<string, Material> NamedCache = new();
        private static readonly Dictionary<Color32, Material> TrailCache = new();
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

        /// <summary>Cached named AfareetLit material. Name is the cache
        /// key and the material name (car-builder slots are documented by
        /// name: CarPaintVertexColor, CarBrightTrim, ...), so callers must
        /// fold colour variants into the name.</summary>
        public static Material Lit(in LitParams p)
        {
            if (NamedCache.TryGetValue(p.Name, out var cached) && cached != null) return cached;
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
            material.SetFloat("_UseVertexColor", p.UseVertexColor ? 1f : 0f);
            material.SetFloat("_Clearcoat", p.Clearcoat);
            material.SetFloat("_ClearcoatSmoothness", p.ClearcoatSmoothness);
            material.SetColor("_FresnelColor", p.FresnelColor);
            material.SetFloat("_FresnelPower", p.FresnelPower <= 0f ? 3f : p.FresnelPower);
            NamedCache[p.Name] = material;
            return material;
        }

        /// <summary>Cached named AfareetGlass material (transparent,
        /// fresnel alpha; see AfareetGlass.shader).</summary>
        public static Material Glass(string name, Color tint, Color reflection,
            float fresnelPower = 2.6f, float smoothness = .96f, bool useVertexColor = false)
        {
            if (NamedCache.TryGetValue(name, out var cached) && cached != null) return cached;
            glassShader ??= Resources.Load<Shader>("AfareetGlass");
            if (glassShader == null) throw new MissingReferenceException("AfareetGlass shader is missing from Resources.");
            var material = new Material(glassShader) { name = name };
            material.SetColor("_Color", tint);
            material.SetColor("_ReflectionColor", reflection);
            material.SetFloat("_FresnelPower", fresnelPower);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_UseVertexColor", useVertexColor ? 1f : 0f);
            NamedCache[name] = material;
            return material;
        }

        public static Material Lit(Color color, float metallic = .2f, float smoothness = .55f, float emission = 0f)
        {
            var key = new LitKey((Color32)color, metallic, smoothness, emission);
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
            var key = (Color32)color;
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

        private readonly struct LitKey : IEquatable<LitKey>
        {
            private readonly Color32 color;
            private readonly int metallic;
            private readonly int smoothness;
            private readonly int emission;

            public LitKey(Color32 color, float metallic, float smoothness, float emission)
            {
                this.color = color;
                this.metallic = Mathf.RoundToInt(metallic * 1000f);
                this.smoothness = Mathf.RoundToInt(smoothness * 1000f);
                this.emission = Mathf.RoundToInt(emission * 1000f);
            }

            public bool Equals(LitKey other) =>
                color.Equals(other.color) &&
                metallic == other.metallic &&
                smoothness == other.smoothness &&
                emission == other.emission;

            public override bool Equals(object obj) => obj is LitKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = color.GetHashCode();
                    hash = (hash * 397) ^ metallic;
                    hash = (hash * 397) ^ smoothness;
                    hash = (hash * 397) ^ emission;
                    return hash;
                }
            }
        }
    }
}
