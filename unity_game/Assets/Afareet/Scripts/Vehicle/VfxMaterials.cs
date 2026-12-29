using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Shared VFX materials and procedural sprite textures (original,
    /// generated at runtime — no third-party assets).
    ///
    /// This is the grey-square fix. The previous particle material came from
    /// Shader.Find("Universal Render Pipeline/Particles/Unlit") /
    /// "Particles/Standard Unlit" / the additive AfareetTrail shader, none of
    /// which is guaranteed in a built-in-RP player build (unreferenced
    /// shaders are stripped) and none of which had a sprite texture bound,
    /// so smoke/flame billboards rendered as solid grey squares. The shaders
    /// below live in Resources (always included) and every material binds a
    /// soft radial sprite, so particles are round and feathered on device.
    /// </summary>
    public static class VfxMaterials
    {
        private static Texture2D softSprite;
        private static Texture2D smokeSprite;
        private static Material softAlpha;
        private static Material softAdditive;
        private static Material smokeAlpha;
        private static Material glowSprite;
        private static Material lightCone;
        // Negative cache: a stripped/missing Resources shader must not cost
        // a Resources.Load on every car spawn for the whole session.
        private static bool particleShaderMissing;
        private static bool glowShaderMissing;

        /// <summary>Alpha-blended soft particles: tire smoke, dust, spray.</summary>
        public static Material SoftAlpha()
        {
            if (softAlpha == null)
                softAlpha = ParticleMaterial(SoftSprite(), additive: false, "AFAREET_VFX_SOFT_ALPHA");
            return softAlpha;
        }

        /// <summary>Additive soft particles: nitro flames, sparks, rain.</summary>
        public static Material SoftAdditive()
        {
            if (softAdditive == null)
                softAdditive = ParticleMaterial(SoftSprite(), additive: true, "AFAREET_VFX_SOFT_ADD");
            return softAdditive;
        }

        /// <summary>Blotchy alpha sprite so smoke puffs are not perfect discs.</summary>
        public static Material SmokeAlpha()
        {
            if (smokeAlpha == null)
                smokeAlpha = ParticleMaterial(SmokeSprite(), additive: false, "AFAREET_VFX_SMOKE");
            return smokeAlpha;
        }

        /// <summary>Radial glow quad (headlight/taillight halo, wet streak).</summary>
        public static Material GlowSprite()
        {
            if (glowSprite == null)
                glowSprite = GlowMaterial(mode: 1f, "AFAREET_VFX_GLOW_SPRITE");
            return glowSprite;
        }

        /// <summary>Volumetric-style headlight cone shell.</summary>
        public static Material LightCone()
        {
            if (lightCone == null)
                lightCone = GlowMaterial(mode: 0f, "AFAREET_VFX_LIGHT_CONE");
            return lightCone;
        }

        private static Material ParticleMaterial(Texture2D sprite, bool additive, string name)
        {
            if (particleShaderMissing) return null;
            var shader = Resources.Load<Shader>("AfareetSoftParticle");
            if (shader == null)
            {
                particleShaderMissing = true;
                return null;
            }
            var material = new Material(shader)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
            };
            material.SetTexture("_MainTex", sprite);
            // UnityEngine.Rendering.BlendMode: SrcAlpha=5, One=1, OneMinusSrcAlpha=10.
            material.SetFloat("_SrcBlend", 5f);
            material.SetFloat("_DstBlend", additive ? 1f : 10f);
            material.renderQueue = additive ? 3100 : 3000;
            return material;
        }

        private static Material GlowMaterial(float mode, string name)
        {
            if (glowShaderMissing) return null;
            var shader = Resources.Load<Shader>("AfareetGlowCone");
            if (shader == null)
            {
                glowShaderMissing = true;
                return null;
            }
            var material = new Material(shader)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
            };
            material.SetFloat("_Mode", mode);
            material.renderQueue = 3100;
            return material;
        }

        public static Texture2D SoftSprite()
        {
            if (softSprite != null) return softSprite;
            softSprite = BuildSprite(64, blotchy: false);
            return softSprite;
        }

        public static Texture2D SmokeSprite()
        {
            if (smokeSprite != null) return smokeSprite;
            smokeSprite = BuildSprite(128, blotchy: true);
            return smokeSprite;
        }

        private static Texture2D BuildSprite(int size, bool blotchy)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true)
            {
                name = blotchy ? "AFAREET_SMOKE_SPRITE" : "AFAREET_SOFT_SPRITE",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size * 2f - 1f;
                    var v = (y + 0.5f) / size * 2f - 1f;
                    var d = Mathf.Sqrt(u * u + v * v);
                    var alpha = Mathf.Clamp01(1f - d);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    if (blotchy)
                    {
                        // Deterministic value-noise blotches break the disc
                        // silhouette into a puff; edges still reach zero.
                        var n = Noise(u * 2.6f + 11.3f, v * 2.6f + 7.9f) * 0.65f
                              + Noise(u * 5.8f + 3.1f, v * 5.8f + 17.7f) * 0.35f;
                        alpha *= Mathf.Clamp01(0.45f + n * 0.9f);
                        alpha *= Mathf.Clamp01((1f - d) * 2.4f);
                    }
                    var a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
        }

        private static float Noise(float x, float y)
        {
            var xi = Mathf.FloorToInt(x);
            var yi = Mathf.FloorToInt(y);
            var xf = x - xi;
            var yf = y - yi;
            var u = xf * xf * (3f - 2f * xf);
            var v = yf * yf * (3f - 2f * yf);
            var a = Hash(xi, yi);
            var b = Hash(xi + 1, yi);
            var c = Hash(xi, yi + 1);
            var d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Hash(int x, int y)
        {
            var h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }
}
