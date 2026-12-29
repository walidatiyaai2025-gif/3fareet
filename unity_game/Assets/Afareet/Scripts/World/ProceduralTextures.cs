using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Code-generated albedo/emission textures (AAA materials, worker1).
    /// No binary assets: every map is synthesised once at runtime from a
    /// fixed seed (deterministic across devices/sessions), cached, and
    /// shared by every material that asks for it. Maps are authored near
    /// white where they only modulate a material tint, so stage palettes
    /// keep owning colour. All generators tile seamlessly (value noise is
    /// sampled on a torus) except the facade window grid, which tiles by
    /// construction. Original work; no third-party imagery.
    /// </summary>
    public static class ProceduralTextures
    {
        private static readonly Dictionary<string, Texture2D> Cache = new();

        public static int CachedTextureCount => Cache.Count;

        /// <summary>Test hook: keep generated textures CPU-readable so
        /// EditMode tests can assert pixel ranges. Set before the first
        /// request for a map (or ClearCacheForTests after toggling);
        /// production leaves it false (GPU-only textures).</summary>
        public static bool KeepReadableForTests;

        /// <summary>Test hook: drop cached textures (does not destroy
        /// them) so a readable regeneration can be observed.</summary>
        public static void ClearCacheForTests() => Cache.Clear();

        /// <summary>Asphalt aggregate: fine stone speckle over patched,
        /// slightly blotchy bitumen. Near-white luminance variation.</summary>
        public static Texture2D Asphalt(int size = 256) => Get($"asphalt{size}", () =>
            Build(size, (u, v) =>
            {
                var patch = Fbm(u, v, 4, 11);
                var grain = HashNoise(u, v, size, 23);
                var stone = HashNoise(u, v, size / 2, 37);
                var lum = .72f + patch * .28f + (grain - .5f) * .34f;
                if (stone > .93f) lum += .30f;          // pale aggregate flecks
                if (stone < .06f) lum -= .22f;          // tar-dark flecks
                return Gray(Mathf.Clamp01(lum));
            }));

        /// <summary>Cast concrete: panel joints, formwork streaks, grime.</summary>
        public static Texture2D Concrete(int size = 256) => Get($"concrete{size}", () =>
            Build(size, (u, v) =>
            {
                var baseTone = .80f + Fbm(u, v, 5, 41) * .20f;
                var streak = Fbm(u, 0f, 24, 43) * .10f * (1f - v);
                var joint = JointLine(u, 2) * JointLine(v, 2);
                var lum = (baseTone - streak) * (.55f + .45f * joint);
                return Gray(Mathf.Clamp01(lum));
            }));

        /// <summary>Desert sand / sandstone: wind ripples + coarse grain.</summary>
        public static Texture2D Sand(int size = 256) => Get($"sand{size}", () =>
            Build(size, (u, v) =>
            {
                var ripple = Mathf.Sin((v * 18f + Fbm(u, v, 3, 53) * 2.2f) * Mathf.PI * 2f) * .05f;
                var grain = (HashNoise(u, v, size, 59) - .5f) * .16f;
                var lum = .86f + Fbm(u, v, 4, 61) * .14f + ripple + grain;
                return new Color(Mathf.Clamp01(lum), Mathf.Clamp01(lum * .97f), Mathf.Clamp01(lum * .92f));
            }));

        /// <summary>Brushed metal for bright trim / brake steel: long
        /// horizontal streaks so highlights smear along the part.</summary>
        public static Texture2D BrushedMetal(int size = 256) => Get($"brushed{size}", () =>
            Build(size, (u, v) =>
            {
                var streak = Fbm(0f, v, 64, 67);
                var fine = HashNoise(u, v, size, 71) * .06f;
                var lum = .82f + streak * .18f + fine;
                return Gray(Mathf.Clamp01(lum));
            }));

        /// <summary>Subtle woven fabric / carbon-style checker for the
        /// matte interior and dark trim (reads as texture, not pattern).</summary>
        public static Texture2D Weave(int size = 128) => Get($"weave{size}", () =>
            Build(size, (u, v) =>
            {
                var cell = 16;
                var over = ((int)(u * cell) + (int)(v * cell)) % 2 == 0;
                var thread = Mathf.Sin((over ? u : v) * cell * Mathf.PI * 2f) * .07f;
                var lum = .84f + thread + (HashNoise(u, v, size, 73) - .5f) * .05f;
                return Gray(Mathf.Clamp01(lum));
            }));

        /// <summary>Metallic-flake paint base: near-white with sparse
        /// bright flakes that sparkle under the clearcoat lobe.</summary>
        public static Texture2D PaintFlake(int size = 256) => Get($"flake{size}", () =>
            Build(size, (u, v) =>
            {
                var flake = HashNoise(u, v, size, 79);
                var lum = .94f + Fbm(u, v, 6, 83) * .06f;
                // Sparkle texels saturate to 1.0: RGBA32 albedo cannot
                // store HDR, so the glint comes from the clearcoat lobe
                // over a white flake, not from an >1 albedo value.
                if (flake > .985f) lum = 1f;
                return Gray(Mathf.Clamp01(lum));
            }));

        /// <summary>
        /// Building facade pair. Albedo: rendered masonry with a regular
        /// window grid (dark glass by day value). Emission: only the lit
        /// windows, warm/cool mixed, black elsewhere -- bind both maps and
        /// a white emission colour scaled by strength. Variant seeds give
        /// distinct buildings from the same generator.
        /// </summary>
        public static void Facade(int variant, out Texture2D albedo, out Texture2D emission, int size = 256)
        {
            var seed = 100 + variant * 17;
            albedo = Get($"facadeA{variant}_{size}", () =>
                Build(size, (u, v) => FacadePixel(u, v, seed, false)));
            emission = Get($"facadeE{variant}_{size}", () =>
                Build(size, (u, v) => FacadePixel(u, v, seed, true)));
        }

        /// <summary>Emissive edge-strip mask: bright central core with
        /// segment gaps along U, black housing. White so the material
        /// emission colour owns hue and HDR intensity. Lit-shader
        /// fallback twin of the PBR NeonStrip set.</summary>
        public static Texture2D EdgeStripEmission(int size = 128) =>
            Get($"edgestrip{size}", () =>
            Build(size, (u, v) =>
            {
                var core = 1f - Smooth01((Mathf.Abs(v - .5f) - .16f) / .14f);
                var seg = u * 8f % 1f;
                var segment = seg < .03f || seg > .97f ? .2f : 1f;
                return Gray(core * segment);
            }));

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static Color FacadePixel(float u, float v, int seed, bool emissionPass)
        {
            const int cols = 6, rows = 8;
            var col = Mathf.Min(cols - 1, (int)(u * cols));
            var row = Mathf.Min(rows - 1, (int)(v * rows));
            var fu = u * cols - col;
            var fv = v * rows - row;
            var inWindow = fu > .22f && fu < .78f && fv > .25f && fv < .82f;
            var mullion = inWindow && (Mathf.Abs(fu - .5f) < .03f || Mathf.Abs(fv - .53f) < .035f);
            var litRoll = Hash01(col * 31 + seed, row * 57 + seed);
            var lit = litRoll > .45f;
            if (emissionPass)
            {
                // LDR map (0..1); HDR window intensity is the material
                // emission colour multiplier (Facade windowGlow).
                if (!inWindow || mullion || !lit) return Color.black;
                var warm = Hash01(col + seed, row * 3 + seed) > .3f;
                var strength = .55f + Hash01(col * 7 + seed, row + seed) * .45f;
                return (warm ? new Color(1f, .62f, .28f) : new Color(.55f, .75f, 1f)) * strength;
            }
            if (inWindow && !mullion)
                return lit ? new Color(.30f, .24f, .18f) : new Color(.05f, .08f, .13f);
            var masonry = .78f + Fbm(u, v, 6, seed) * .22f;
            var floorBand = fv < .08f ? .82f : 1f;      // slab shadow line
            var grime = 1f - (1f - v) * .18f;           // street-level dirt
            var lum = masonry * floorBand * grime;
            return new Color(lum, lum * .96f, lum * .92f);
        }

        // ---- deterministic tiling noise ---------------------------------

        private static float JointLine(float t, int panels)
        {
            var f = t * panels % 1f;
            var d = Mathf.Min(f, 1f - f);
            return Mathf.Clamp01(d * panels * 14f);
        }

        private static Color Gray(float lum) => new(lum, lum, lum);

        private static Texture2D Get(string key, Func<Texture2D> build)
        {
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var texture = build();
            texture.name = $"AFAREET_PROC_{key}";
            Cache[key] = texture;
            return texture;
        }

        private static Texture2D Build(int size, Func<float, float, Color> pixel)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                pixels[y * size + x] = pixel(x / (float)size, y / (float)size);
            texture.SetPixels32(pixels);
            texture.Apply(true, !KeepReadableForTests);
            return texture;
        }

        /// <summary>Per-texel hash noise at a given texel grid (tiles).</summary>
        private static float HashNoise(float u, float v, int grid, int seed)
        {
            var x = (int)(u * grid) % grid;
            var y = (int)(v * grid) % grid;
            return Hash01(x + seed * 131, y + seed * 17);
        }

        /// <summary>Tiling value-noise fbm; frequency = lattice cells.</summary>
        private static float Fbm(float u, float v, int frequency, int seed)
        {
            var sum = 0f;
            var amp = .55f;
            var freq = frequency;
            for (var octave = 0; octave < 3; octave++)
            {
                sum += ValueNoise(u, v, freq, seed + octave * 101) * amp;
                freq *= 2;
                amp *= .5f;
            }
            return Mathf.Clamp01(sum);
        }

        private static float ValueNoise(float u, float v, int freq, int seed)
        {
            var x = u * freq;
            var y = v * freq;
            var xi = Mathf.FloorToInt(x);
            var yi = Mathf.FloorToInt(y);
            var xf = Smooth(x - xi);
            var yf = Smooth(y - yi);
            var a = Hash01(Wrap(xi, freq) + seed, Wrap(yi, freq));
            var b = Hash01(Wrap(xi + 1, freq) + seed, Wrap(yi, freq));
            var c = Hash01(Wrap(xi, freq) + seed, Wrap(yi + 1, freq));
            var d = Hash01(Wrap(xi + 1, freq) + seed, Wrap(yi + 1, freq));
            return Mathf.Lerp(Mathf.Lerp(a, b, xf), Mathf.Lerp(c, d, xf), yf);
        }

        private static int Wrap(int value, int freq) => ((value % freq) + freq) % freq;
        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private static float Hash01(int x, int y)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
