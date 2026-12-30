using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    // Water/Glass appended (not inserted) so existing surfaces keep their
    // deterministic seeds.
    public enum PbrSurface { Asphalt, WetRoad, Concrete, BuildingFacade, CarPaint, DesertSand, Water, Glass }

    /// <summary>One procedural PBR set. Mask packs metallic(R) AO(G) roughness(B).</summary>
    public sealed class PbrTextureSet
    {
        public Texture2D Albedo;
        public Texture2D Normal;
        public Texture2D Mask;
        public Texture2D Emission;
    }

    /// <summary>
    /// Albedo sets are near-neutral luminance variation (roughly
    /// 0.55..1.0) rather than baked surface colour: the material _Color
    /// carries the palette tint, so switching a palette material to
    /// Afareet/Pbr does not double-darken it. BuildingFacade is the
    /// exception (its window grid is coloured/emissive by design).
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
                        // Dark: the night road is wet-boosted in place,
                        // a bright albedo washes reflections to grey.
                        float asphaltLum = Mathf.Lerp(0.40f, 0.72f, patch) *
                            (0.85f + detail * 0.3f);
                        alb = new Color(asphaltLum, asphaltLum, asphaltLum * 1.04f);
                        rough = 0.68f + grain * 0.18f; metal = 0f; ao = 0.75f + patch * 0.25f;
                        break;
                    case PbrSurface.WetRoad:
                        h = grain * 0.5f + detail * 0.2f;
                        // Wide puddle coverage, near-mirror inside
                        // (rough 0.03), damp-rough between (0.38):
                        // the contrast is what reads as standing water.
                        float puddle = Smooth(0.46f, 0.70f, patch);
                        float wetLum = Mathf.Lerp(0.34f, 0.62f, patch) *
                            (0.85f + detail * 0.3f) * Mathf.Lerp(1f, 0.55f, puddle);
                        alb = new Color(wetLum, wetLum, wetLum * 1.06f);
                        rough = Mathf.Lerp(0.38f, 0.03f, puddle);
                        metal = 0f; ao = 0.8f + patch * 0.2f;
                        break;
                    case PbrSurface.Concrete:
                        h = grain * 0.6f + detail * 0.4f;
                        float concreteLum = Mathf.Lerp(0.78f, 1.0f, patch) *
                            (0.88f + detail * 0.24f);
                        alb = new Color(concreteLum, concreteLum * 0.99f,
                            concreteLum * 0.96f);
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
                    case PbrSurface.Water:
                        // Long swell + chop in the height field drives the
                        // normal map; albedo stays neutral so _Color owns
                        // the river/fountain tint.
                        float swell = Mathf.Sin((u * 2f + patch * 1.5f) * Mathf.PI * 6f) * 0.5f + 0.5f;
                        h = swell * 0.55f + detail * 0.45f;
                        float waterLum = Mathf.Lerp(0.55f, 0.9f, patch) *
                            (0.9f + detail * 0.2f);
                        alb = new Color(waterLum * 0.92f, waterLum, waterLum * 1.05f);
                        rough = 0.06f + grain * 0.08f; metal = 0f;
                        ao = 0.9f + patch * 0.1f;
                        break;
                    case PbrSurface.Glass:
                        // Curtain glass: near-flat, very smooth, slight
                        // vertical streaking; reflection does the work.
                        h = detail * 0.06f;
                        float streak = Fbm(u * 48f, v * 3f, seed + 47);
                        float glassLum = Mathf.Lerp(0.7f, 0.95f, streak);
                        alb = new Color(glassLum * 0.94f, glassLum, glassLum * 1.05f);
                        rough = 0.07f + streak * 0.06f; metal = 0.1f; ao = 1f;
                        break;
                    default: // DesertSand
                        float ripple = Mathf.Sin((u * 3f + patch * 2f) * Mathf.PI * 14f) * 0.5f + 0.5f;
                        h = ripple * 0.6f + detail * 0.4f;
                        float sandLum = Mathf.Lerp(0.82f, 1.0f, patch) *
                            (0.88f + ripple * 0.22f);
                        alb = new Color(sandLum, sandLum * 0.96f, sandLum * 0.88f);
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
