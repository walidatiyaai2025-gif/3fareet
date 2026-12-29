using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    public enum PbrSurface { Asphalt, WetRoad, Concrete, BuildingFacade, CarPaint, DesertSand }

    /// <summary>One procedural PBR set. Mask packs metallic(R) AO(G) roughness(B).</summary>
    public sealed class PbrTextureSet
    {
        public Texture2D Albedo;
        public Texture2D Normal;
        public Texture2D Mask;
        public Texture2D Emission;
    }

    /// <summary>
    /// Deterministic procedural PBR texture generation (value-noise fBm,
    /// seeded per surface): albedo / tangent-space normal (from height) /
    /// metallic-AO-roughness mask / emission for facades. Same seed = same
    /// pixels on every device; tools/graphics/generate_pbr_textures.py is
    /// the offline twin for authored inspection. Cached per surface+size.
    /// </summary>
    public static class ProceduralPbrTextures
    {
        private static readonly Dictionary<string, PbrTextureSet> Cache =
            new Dictionary<string, PbrTextureSet>();

        public static PbrTextureSet Get(PbrSurface surface, AdvancedGraphicsSettings s)
        {
            int size = Mathf.Clamp(s.PbrTextureSize, 128, 1024);
            string key = surface + ":" + size;
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var set = Generate(surface, size, s);
            Cache[key] = set;
            return set;
        }

        public static void ApplyToMaterial(Material mat, PbrSurface surface,
            AdvancedGraphicsSettings s, Vector2 tiling)
        {
            if (mat == null) return;
            var set = Get(surface, s);
            mat.SetTexture("_MainTex", set.Albedo);
            mat.SetTexture("_BumpMap", set.Normal);
            mat.SetTexture("_MaskMap", set.Mask);
            if (set.Emission != null) mat.SetTexture("_EmissionMap", set.Emission);
            mat.SetTextureScale("_MainTex", tiling);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.SetTextureScale("_MaskMap", tiling);
        }

        private static PbrTextureSet Generate(PbrSurface surface, int size,
            AdvancedGraphicsSettings s)
        {
            var albedo = new Color[size * size];
            var normal = new Color[size * size];
            var mask = new Color[size * size];
            var emission = surface == PbrSurface.BuildingFacade
                ? new Color[size * size] : null;
            var height = new float[size * size];
            int seed = 1234 + (int)surface * 7919;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float grain = Fbm(u * 24f, v * 24f, seed);
                float patch = Fbm(u * 4f, v * 4f, seed + 17);
                float detail = Fbm(u * 96f, v * 96f, seed + 31);
                int i = y * size + x;
                Color alb; float rough, metal, ao, h;
                switch (surface)
                {
                    case PbrSurface.Asphalt:
                        h = grain * 0.7f + detail * 0.3f;
                        alb = Lerp(new Color(0.055f, 0.055f, 0.065f),
                            new Color(0.16f, 0.16f, 0.18f), patch) *
                            (0.8f + detail * 0.45f);
                        rough = 0.82f + grain * 0.15f; metal = 0f; ao = 0.75f + patch * 0.25f;
                        break;
                    case PbrSurface.WetRoad:
                        h = grain * 0.5f + detail * 0.2f;
                        float puddle = Smooth(0.55f, 0.75f, patch);
                        alb = Lerp(new Color(0.04f, 0.04f, 0.05f),
                            new Color(0.10f, 0.11f, 0.13f), patch) *
                            (0.85f + detail * 0.3f);
                        rough = Mathf.Lerp(0.55f, 0.08f, puddle);
                        metal = 0f; ao = 0.8f + patch * 0.2f;
                        break;
                    case PbrSurface.Concrete:
                        h = grain * 0.6f + detail * 0.4f;
                        alb = Lerp(new Color(0.32f, 0.31f, 0.29f),
                            new Color(0.48f, 0.47f, 0.44f), patch) *
                            (0.85f + detail * 0.3f);
                        // Expansion joints every quarter tile.
                        if (Mathf.Abs(u * 4f - Mathf.Round(u * 4f)) < 0.012f ||
                            Mathf.Abs(v * 4f - Mathf.Round(v * 4f)) < 0.012f)
                        { alb *= 0.55f; h -= 0.4f; }
                        rough = 0.9f; metal = 0f; ao = 0.7f + patch * 0.3f;
                        break;
                    case PbrSurface.BuildingFacade:
                        h = detail * 0.25f;
                        alb = Lerp(new Color(0.36f, 0.30f, 0.24f),
                            new Color(0.5f, 0.43f, 0.35f), patch);
                        rough = 0.85f; metal = 0f; ao = 0.8f;
                        // Window grid 6x8: dark glass, some warm-lit (emission).
                        float cx = u * 6f, cy = v * 8f;
                        float fx = cx - Mathf.Floor(cx), fy = cy - Mathf.Floor(cy);
                        bool window = fx > 0.22f && fx < 0.78f && fy > 0.25f && fy < 0.8f;
                        if (window)
                        {
                            int cell = (int)cx * 31 + (int)cy * 57 + seed;
                            bool lit = Hash(cell) > 0.55f;
                            alb = lit ? new Color(0.45f, 0.32f, 0.16f)
                                      : new Color(0.05f, 0.07f, 0.10f);
                            rough = 0.15f; metal = 0.1f; h -= 0.3f;
                            if (lit && emission != null)
                                emission[i] = new Color(1.4f, 0.85f, 0.4f, 1f) *
                                              (0.6f + Hash(cell + 9) * 0.7f);
                        }
                        break;
                    case PbrSurface.CarPaint:
                        h = detail * 0.08f;
                        float flake = detail > 0.92f ? 0.25f : 0f;
                        alb = new Color(0.9f, 0.9f, 0.92f) * (0.95f + flake);
                        rough = 0.18f + grain * 0.08f; metal = 0.35f; ao = 1f;
                        break;
                    default: // DesertSand
                        float ripple = Mathf.Sin((u * 3f + patch * 2f) * Mathf.PI * 14f) * 0.5f + 0.5f;
                        h = ripple * 0.6f + detail * 0.4f;
                        alb = Lerp(new Color(0.55f, 0.42f, 0.26f),
                            new Color(0.76f, 0.62f, 0.4f), patch) *
                            (0.85f + ripple * 0.25f);
                        rough = 0.95f; metal = 0f; ao = 0.8f + ripple * 0.2f;
                        break;
                }
                height[i] = h;
                albedo[i] = new Color(alb.r, alb.g, alb.b, 1f);
                mask[i] = new Color(metal, ao, rough, 1f);
            }

            // Tangent-space normals from height (wrapped for tiling).
            float strength = surface == PbrSurface.CarPaint ? 0.6f : 2.2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float hl = height[y * size + (x - 1 + size) % size];
                float hr = height[y * size + (x + 1) % size];
                float hd = height[((y - 1 + size) % size) * size + x];
                float hu = height[((y + 1) % size) * size + x];
                var n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                normal[y * size + x] = new Color(n.x * 0.5f + 0.5f,
                    n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }

            return new PbrTextureSet
            {
                Albedo = Make(albedo, size, s, linear: false, "PBR_Albedo_" + surface),
                Normal = Make(normal, size, s, linear: true, "PBR_Normal_" + surface),
                Mask = Make(mask, size, s, linear: true, "PBR_Mask_" + surface),
                Emission = emission == null ? null
                    : Make(emission, size, s, linear: false, "PBR_Emission_" + surface)
            };
        }

        private static Texture2D Make(Color[] pixels, int size,
            AdvancedGraphicsSettings s, bool linear, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = Mathf.Clamp(s.Anisotropy, 1, 16),
                mipMapBias = s.MipBias
            };
            tex.SetPixels(pixels);
            tex.Apply(true, true);
            return tex;
        }

        private static Color Lerp(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));
        private static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
        private static float Hash(int n)
        {
            n = (n << 13) ^ n;
            return 1f - ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 1073741824f;
        }
        private static float Noise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float xf = x - xi, yf = y - yi;
            float u = xf * xf * (3f - 2f * xf), v = yf * yf * (3f - 2f * yf);
            float a = Hash(xi * 374761393 + yi * 668265263 + seed);
            float b = Hash((xi + 1) * 374761393 + yi * 668265263 + seed);
            float c = Hash(xi * 374761393 + (yi + 1) * 668265263 + seed);
            float d = Hash((xi + 1) * 374761393 + (yi + 1) * 668265263 + seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v) * 0.5f + 0.5f;
        }
        private static float Fbm(float x, float y, int seed)
        {
            float sum = 0f, amp = 0.55f, freq = 1f;
            for (int o = 0; o < 4; o++)
            {
                sum += Noise(x * freq, y * freq, seed + o * 101) * amp;
                freq *= 2.03f; amp *= 0.5f;
            }
            return Mathf.Clamp01(sum);
        }
    }
}
