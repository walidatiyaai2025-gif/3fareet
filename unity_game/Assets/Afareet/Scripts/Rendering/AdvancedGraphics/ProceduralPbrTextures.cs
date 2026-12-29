using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    // Water/Glass, then Metal/NeonStrip, appended (not inserted) so
    // existing surfaces keep their deterministic seeds (seed derives
    // from the enum value) and any serialised surface ints stay valid.
    public enum PbrSurface { Asphalt, WetRoad, Concrete, BuildingFacade, CarPaint, DesertSand, Water, Glass, Metal, NeonStrip }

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

        /// <summary>Test hook: when true, generated textures stay CPU-
        /// readable (Apply without makeNoLongerReadable) so EditMode
        /// tests can assert pixel ranges. Set BEFORE the first Get for
        /// a surface (or ClearCacheForTests after toggling); production
        /// leaves it false so textures are GPU-only.</summary>
        public static bool KeepReadableForTests;

        /// <summary>Test hook: drop cached sets (does not destroy the
        /// textures) so a readable regeneration can be observed.</summary>
        public static void ClearCacheForTests() => Cache.Clear();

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
            SetTex(mat, "_MainTex", set.Albedo, tiling);
            SetTex(mat, "_BumpMap", set.Normal, tiling);
            SetTex(mat, "_MaskMap", set.Mask, tiling);
            // Emission tiles with the rest of the set: facade/glass/neon
            // window/strip patterns must stay registered with albedo at
            // any tiling, not repeat at 1x1 underneath it.
            if (set.Emission != null)
                SetTex(mat, "_EmissionMap", set.Emission, tiling);
        }

        private static void SetTex(Material mat, string property,
            Texture tex, Vector2 tiling)
        {
            if (!mat.HasProperty(property)) return;
            mat.SetTexture(property, tex);
            mat.SetTextureScale(property, tiling);
        }

        private static PbrTextureSet Generate(PbrSurface surface, int size,
            AdvancedGraphicsSettings s)
        {
            var albedo = new Color[size * size];
            var normal = new Color[size * size];
            var mask = new Color[size * size];
            // Facade, curtain glass and neon strip carry an emission
            // pattern; other surfaces emit flat via the white-map
            // fallback in PbrMaterialFactory.
            var emission = surface == PbrSurface.BuildingFacade ||
                           surface == PbrSurface.Glass ||
                           surface == PbrSurface.NeonStrip
                ? new Color[size * size] : null;
            var height = new float[size * size];
            int seed = 1234 + (int)surface * 7919;

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                // Periodic (toroidal) noise: lattice wraps at an integer
                // period, so every map tiles seamlessly. The previous
                // free-running fBm (freq x2.03) seamed at tile edges.
                float grain = PeriodicFbm(u, v, 24, 24, seed);
                float patch = PeriodicFbm(u, v, 4, 4, seed + 17);
                float detail = PeriodicFbm(u, v, 96, 96, seed + 31);
                int i = y * size + x;
                Color alb; float rough, metal, ao, h;
                switch (surface)
                {
                    case PbrSurface.Asphalt:
                        h = grain * 0.7f + detail * 0.3f;
                        float asphaltLum = Mathf.Lerp(0.62f, 0.98f, patch) *
                            (0.85f + detail * 0.3f);
                        alb = new Color(asphaltLum, asphaltLum, asphaltLum * 1.04f);
                        rough = 0.82f + grain * 0.15f; metal = 0f; ao = 0.75f + patch * 0.25f;
                        break;
                    case PbrSurface.WetRoad:
                        h = grain * 0.5f + detail * 0.2f;
                        float puddle = Smooth(0.55f, 0.75f, patch);
                        float wetLum = Mathf.Lerp(0.5f, 0.85f, patch) *
                            (0.85f + detail * 0.3f) * Mathf.Lerp(1f, 0.72f, puddle);
                        alb = new Color(wetLum, wetLum, wetLum * 1.06f);
                        rough = Mathf.Lerp(0.55f, 0.08f, puddle);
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
                        // Uneven roughness: worn patches polish, grain stays matte.
                        rough = 0.76f + patch * 0.14f + grain * 0.07f;
                        metal = 0f; ao = 0.7f + patch * 0.3f;
                        break;
                    case PbrSurface.BuildingFacade:
                        h = detail * 0.25f;
                        alb = Lerp(new Color(0.36f, 0.30f, 0.24f),
                            new Color(0.5f, 0.43f, 0.35f), patch);
                        rough = 0.76f + patch * 0.15f + grain * 0.05f;
                        metal = 0f; ao = 0.72f + patch * 0.2f;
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
                                // LDR map (RGBA32 clamps to 0..1): HDR
                                // intensity belongs in _EmissionColor,
                                // which the factory leaves unclamped.
                                emission[i] = new Color(0.95f, 0.58f, 0.27f, 1f) *
                                              (0.55f + Hash(cell + 9) * 0.45f);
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
                        // A sparse lit-window grid rides in the emission
                        // map (opt-in: it only shows when the caller
                        // passes a non-black emission colour, so dark
                        // showroom glass stays dark).
                        h = detail * 0.06f;
                        float streak = PeriodicFbm(u, v, 48, 3, seed + 47);
                        float glassLum = Mathf.Lerp(0.7f, 0.95f, streak);
                        alb = new Color(glassLum * 0.94f, glassLum, glassLum * 1.05f);
                        rough = 0.06f + streak * 0.07f; metal = 0.1f; ao = 1f;
                        float gx = u * 4f, gy = v * 6f;
                        float gfx = gx - Mathf.Floor(gx), gfy = gy - Mathf.Floor(gy);
                        if (gfx > 0.14f && gfx < 0.86f && gfy > 0.16f && gfy < 0.84f)
                        {
                            int cell = (int)gx * 41 + (int)gy * 67 + seed;
                            alb *= 0.72f; rough = 0.05f; h -= 0.05f;
                            if (emission != null && Hash(cell) > 0.62f)
                            {
                                bool warm = Hash(cell + 5) > 0.35f;
                                emission[i] = (warm
                                    ? new Color(0.95f, 0.62f, 0.30f, 1f)
                                    : new Color(0.45f, 0.68f, 0.95f, 1f)) *
                                    (0.45f + Hash(cell + 11) * 0.45f);
                            }
                        }
                        break;
                    case PbrSurface.Metal:
                        // Brushed bare metal (trim/rails/brake steel):
                        // long horizontal streaks, mask metallic near 1
                        // so _Metallic scale and reflections read as
                        // metal, roughness uneven along the brush.
                        float brush = PeriodicFbm(u, v, 3, 64, seed + 53);
                        h = detail * 0.05f + brush * 0.05f;
                        float metalLum = 0.76f + brush * 0.24f;
                        alb = new Color(metalLum * 0.97f, metalLum,
                            metalLum * 1.03f);
                        rough = 0.22f + grain * 0.16f + brush * 0.10f;
                        metal = 0.92f; ao = 0.85f + patch * 0.15f;
                        break;
                    case PbrSurface.NeonStrip:
                        // Emissive edge strip: dark housing with a bright
                        // central core in the emission map (white; the
                        // material emission colour owns the hue/HDR
                        // intensity) and segment gaps along U so a long
                        // strip reads as joined modules, not a tube.
                        float core = 1f - Smooth(0.16f, 0.30f,
                            Mathf.Abs(v - 0.5f));
                        float segFx = u * 8f - Mathf.Floor(u * 8f);
                        float segment = (segFx < 0.03f || segFx > 0.97f)
                            ? 0.2f : 1f;
                        h = core * 0.15f;
                        float housing = Mathf.Lerp(0.10f, 0.92f, core);
                        alb = new Color(housing, housing, housing);
                        rough = Mathf.Lerp(0.55f, 0.18f, core);
                        metal = Mathf.Lerp(0.35f, 0.0f, core);
                        ao = 0.9f;
                        if (emission != null)
                            emission[i] = new Color(1f, 1f, 1f, 1f) *
                                          (core * segment);
                        break;
                    default: // DesertSand
                        float ripple = Mathf.Sin((u * 3f + patch * 2f) * Mathf.PI * 14f) * 0.5f + 0.5f;
                        h = ripple * 0.6f + detail * 0.4f;
                        float sandLum = Mathf.Lerp(0.82f, 1.0f, patch) *
                            (0.88f + ripple * 0.22f);
                        alb = new Color(sandLum, sandLum * 0.96f, sandLum * 0.88f);
                        rough = 0.86f + patch * 0.10f + grain * 0.04f;
                        metal = 0f; ao = 0.8f + ripple * 0.2f;
                        break;
                }
                height[i] = h;
                // RGBA32 storage clamps anyway; clamp explicitly so the
                // authored ranges above are the stored ranges (no
                // pretend-HDR albedo/mask values).
                albedo[i] = new Color(Mathf.Clamp01(alb.r),
                    Mathf.Clamp01(alb.g), Mathf.Clamp01(alb.b), 1f);
                mask[i] = new Color(Mathf.Clamp01(metal),
                    Mathf.Clamp01(ao), Mathf.Clamp01(rough), 1f);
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
            tex.Apply(true, !KeepReadableForTests);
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
        // Toroidal value noise: lattice coordinates wrap modulo the
        // integer period, so f(0,v) == f(1,v) and f(u,0) == f(u,1)
        // exactly and generated maps tile without seams. Octaves
        // double the period (staying integer), never scale by a
        // non-integer factor.
        private static float PeriodicNoise(float u, float v,
            int periodX, int periodY, int seed)
        {
            float x = u * periodX, y = v * periodY;
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float xf = x - xi, yf = y - yi;
            float su = xf * xf * (3f - 2f * xf);
            float sv = yf * yf * (3f - 2f * yf);
            float a = Hash(Wrap(xi, periodX) * 374761393 +
                           Wrap(yi, periodY) * 668265263 + seed);
            float b = Hash(Wrap(xi + 1, periodX) * 374761393 +
                           Wrap(yi, periodY) * 668265263 + seed);
            float c = Hash(Wrap(xi, periodX) * 374761393 +
                           Wrap(yi + 1, periodY) * 668265263 + seed);
            float d = Hash(Wrap(xi + 1, periodX) * 374761393 +
                           Wrap(yi + 1, periodY) * 668265263 + seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, su),
                Mathf.Lerp(c, d, su), sv) * 0.5f + 0.5f;
        }
        private static int Wrap(int value, int period) =>
            ((value % period) + period) % period;
        private static float PeriodicFbm(float u, float v,
            int periodX, int periodY, int seed)
        {
            float sum = 0f, amp = 0.55f;
            int px = periodX, py = periodY;
            for (int o = 0; o < 4; o++)
            {
                sum += PeriodicNoise(u, v, px, py, seed + o * 101) * amp;
                px *= 2; py *= 2; amp *= 0.5f;
            }
            return Mathf.Clamp01(sum);
        }
    }
}
