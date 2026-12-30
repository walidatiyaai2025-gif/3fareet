using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// Shared material palette for the whole density layer. Every builder
    /// draws from this capped set, so a merged chunk costs at most
    /// <see cref="MaterialCap"/> draw calls no matter how many shops,
    /// props or parked cars it contains. Colours come from the policy
    /// palettes; nothing here creates a material per instance.
    /// </summary>
    public static class NeonDensityMaterials
    {
        // 8 neon + 8 paint + ~14 fixed = 30; cap stated generously.
        public const int MaterialCap = 32;

        private static Material[] neon, paint;
        private static Material face, rain, splash;

        public static Material Neon(int index)
        {
            neon ??= BuildPalette(NeonDensityPolicy.NeonPalette, "NeonDensityNeon", 3.6f, .35f);
            return neon[Mathf.Abs(index) % neon.Length];
        }

        public static Material Paint(int index)
        {
            paint ??= BuildPalette(NeonDensityPolicy.ParkedPaintPalette, "NeonDensityPaint", .06f, .85f);
            return paint[Mathf.Abs(index) % paint.Length];
        }

        private static Material[] BuildPalette(Color[] colors, string prefix,
            float emission, float smoothness)
        {
            var result = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                var p = RuntimeMaterials.LitParams.Create($"{prefix}{i}", colors[i], .1f, smoothness);
                p.Emission = emission; p.EmissionIsColor = true;
                p.EmissionColor = colors[i] * emission;
                result[i] = RuntimeMaterials.Lit(p);
            }
            return result;
        }

        private static Material Fixed(string name, Color color, float metallic,
            float smoothness, float emission = 0f)
        {
            var p = RuntimeMaterials.LitParams.Create(name, color, metallic, smoothness);
            p.Emission = emission; p.EmissionIsColor = emission > 0f;
            p.EmissionColor = color * emission;
            return RuntimeMaterials.Lit(p);
        }

        public static Material DarkMetal => Fixed("NeonDensityDarkMetal",
            new Color(.09f, .1f, .12f), .7f, .5f);
        public static Material Galvanised => Fixed("NeonDensityGalv",
            new Color(.42f, .45f, .48f), .8f, .45f);
        public static Material ConcreteDark => Fixed("NeonDensityConcrete",
            new Color(.16f, .16f, .18f), 0f, .3f);
        public static Material Shutter => Fixed("NeonDensityShutter",
            new Color(.3f, .34f, .38f), .75f, .4f);
        public static Material AwningCloth => Fixed("NeonDensityAwning",
            new Color(.62f, .14f, .2f), 0f, .25f);
        public static Material AwningStripe => Fixed("NeonDensityAwningStripe",
            new Color(.85f, .8f, .7f), 0f, .25f);
        public static Material InteriorWarm => Fixed("NeonDensityInterior",
            new Color(1f, .72f, .38f), 0f, .2f, 1.7f);
        public static Material InteriorCool => Fixed("NeonDensityInteriorCool",
            new Color(.65f, .85f, 1f), 0f, .2f, 1.45f);
        public static Material ShopGlass => RuntimeMaterials.Glass(
            "NeonDensityShopGlass", new Color(.35f, .55f, .7f, .35f),
            new Color(.7f, .85f, 1f), 2.2f, .96f);
        public static Material CarGlass => RuntimeMaterials.Glass(
            "NeonDensityCarGlass", new Color(.06f, .1f, .16f, .8f),
            new Color(.5f, .7f, .95f), 3f, .97f);
        public static Material Tire => Fixed("NeonDensityTire",
            new Color(.03f, .03f, .035f), 0f, .35f);
        public static Material LampHead => Fixed("NeonDensityLampHead",
            new Color(1f, .8f, .5f), 0f, .3f, 2.6f);
        public static Material HeadlightOff => Fixed("NeonDensityHeadlight",
            new Color(.8f, .88f, .95f), .2f, .8f, .35f);
        public static Material Taillight => Fixed("NeonDensityTaillight",
            new Color(.8f, .05f, .08f), .1f, .6f, 1.1f);
        public static Material ConeOrange => Fixed("NeonDensityCone",
            new Color(.95f, .38f, .06f), 0f, .4f, .12f);
        public static Material BarrierRed => Fixed("NeonDensityBarrierRed",
            new Color(.75f, .1f, .1f), .1f, .45f, .08f);
        public static Material BarrierWhite => Fixed("NeonDensityBarrierWhite",
            new Color(.88f, .88f, .86f), .1f, .45f, .05f);
        public static Material HydrantRed => Fixed("NeonDensityHydrant",
            new Color(.7f, .08f, .08f), .4f, .5f);
        // Lit-window aliases: reuse interior/sign materials so the
        // facade layer adds no draw calls beyond MaterialCap.
        public static Material WindowWarm => InteriorWarm;
        public static Material WindowCool => InteriorCool;
        public static Material WindowDark => SignBack;
        public static Material SignBack => Fixed("NeonDensitySignBack",
            new Color(.05f, .06f, .09f), .3f, .4f);
        public static Material TunnelWall => Fixed("NeonDensityTunnelWall",
            new Color(.2f, .22f, .26f), .1f, .55f);
        public static Material TunnelStrip => Fixed("NeonDensityTunnelStrip",
            new Color(.75f, .9f, 1f), 0f, .3f, 2.2f);

        /// <summary>Billboard face: procedural diagonal sheen + vertex
        /// colour, no UVs needed (merged batch has none). Falls back to a
        /// plain emissive lit material if the shader is missing.</summary>
        public static Material BillboardFace()
        {
            if (face != null) return face;
            var shader = Resources.Load<Shader>("NeonDensityFace");
            face = shader != null
                ? new Material(shader) { name = "NeonDensityFace" }
                : Fixed("NeonDensityFaceFallback", new Color(.1f, .12f, .2f), 0f, .4f, .6f);
            return face;
        }

        public static Material RainStreak()
        {
            if (rain != null) return rain;
            var shader = Resources.Load<Shader>("NeonDensityRain");
            rain = shader != null
                ? new Material(shader) { name = "NeonDensityRain" }
                : RuntimeMaterials.Trail(new Color(.7f, .82f, 1f, .5f));
            return rain;
        }

        private static Material glow;
        /// <summary>Single additive vertex-colour material for every wet
        /// reflection streak and lamp/sign halo in a chunk (hue+alpha ride
        /// in vertex colour): all glow costs one extra draw call/chunk.</summary>
        public static Material Glow() =>
            glow ??= RuntimeMaterials.Trail(Color.white);

        public static Material SplashRing() =>
            splash ??= RuntimeMaterials.Trail(new Color(.75f, .88f, 1f, .55f));
    }

    /// <summary>Draws original Arabic neon signage as tube strokes into a
    /// merged batch, reusing the existing stroke font.</summary>
    public static class NeonSignStrokes
    {
        /// <summary>Sign centred at frame-local (cx, cy, z), width metres.
        /// Tube thickness scales with width so big billboards stay bold.</summary>
        public static void Draw(EnvironmentMeshBatch batch, Material material,
            NeonFrame frame, string text, float cx, float cy, float z,
            float width, float height)
        {
            if (batch == null || string.IsNullOrEmpty(text)) return;
            float tube = Mathf.Max(.045f, width * .016f);
            // LayoutSegments x is viewer-right; NeonFrame.Right runs
            // along the street and points at the viewer's LEFT on both
            // road sides (and on blade/gantry frames), so negate via
            // the frame's actual handedness or Arabic reads mirrored.
            float sign = ArabicSignageStrokes.ViewerRightSign(
                frame.Right, frame.Forward);
            foreach (var seg in ArabicSignageStrokes.LayoutSegments(text))
            {
                var a = frame.P(cx + sign * seg.A.x * width, cy + (seg.A.y - .5f) * height, z);
                var b = frame.P(cx + sign * seg.B.x * width, cy + (seg.B.y - .5f) * height, z);
                batch.AddBeam(material, a, b, tube, Color.white);
            }
        }

        /// <summary>Neon border rectangle (the glowing frame every Cairo
        /// shop sign and billboard in this layer wears).</summary>
        public static void Border(EnvironmentMeshBatch batch, Material material,
            NeonFrame frame, float cx, float cy, float z, float width, float height,
            float tube = .06f)
        {
            float hw = width * .5f, hh = height * .5f;
            batch.AddBeam(material, frame.P(cx - hw, cy - hh, z), frame.P(cx + hw, cy - hh, z), tube, Color.white);
            batch.AddBeam(material, frame.P(cx - hw, cy + hh, z), frame.P(cx + hw, cy + hh, z), tube, Color.white);
            batch.AddBeam(material, frame.P(cx - hw, cy - hh, z), frame.P(cx - hw, cy + hh, z), tube, Color.white);
            batch.AddBeam(material, frame.P(cx + hw, cy - hh, z), frame.P(cx + hw, cy + hh, z), tube, Color.white);
        }
    }
}

namespace Afareet.World.NeonDensity
{
    /// <summary>Fake wet-asphalt reflections + halos, the concept image's
    /// signature: elongated additive streaks on the ground under every
    /// neon sign/lamp, segmented so alpha fades with distance from the
    /// source, plus soft halo discs for fog/volumetric feel. Real planar
    /// reflections belong to the rendering slice; these streaks are the
    /// density layer's contribution and read correctly at speed.</summary>
    public static class NeonGlow
    {
        /// <summary>Ground streak from frame-local (x, z0) toward +Z
        /// (toward/into the road), width metres, colour = source neon.</summary>
        public static void GroundStreak(EnvironmentMeshBatch batch,
            NeonFrame frame, float x, float z0, float width, float length,
            Color color, float strength = 1f)
        {
            float wet = NeonDensityContext.Wetness01;
            if (batch == null || wet <= 0.02f || length == 0f) return; // signed: -length streaks toward -Z
            length *= .45f + .55f * wet;
            const int segments = 5;
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments, t1 = (i + 1) / (float)segments;
                float w0 = width * (1f - t0 * .45f), w1 = width * (1f - t1 * .45f);
                float a = strength * wet * .34f * (1f - t0) * (1f - t0);
                var c = new Color(color.r, color.g, color.b, a);
                float zA = z0 + t0 * length, zB = z0 + t1 * length;
                // Slight lateral wobble sells broken wet reflection.
                float wob = Mathf.Sin((t0 + x) * 9f) * .06f * t0;
                batch.AddQuad(NeonDensityMaterials.Glow(),
                    frame.P(x - w0 * .5f + wob, .045f, zA),
                    frame.P(x + w0 * .5f + wob, .045f, zA),
                    frame.P(x + w1 * .5f, .045f, zB),
                    frame.P(x - w1 * .5f, .045f, zB), c, doubleSided: true);
            }
        }

        /// <summary>Soft halo disc (lamp head / sign glow in fog).</summary>
        public static void Halo(EnvironmentMeshBatch batch, Vector3 centre,
            float radius, Vector3 facing, Color color, float alpha = .22f)
        {
            if (batch == null) return;
            batch.AddDisc(NeonDensityMaterials.Glow(), centre, radius, facing,
                14, new Color(color.r, color.g, color.b, alpha),
                new Color(color.r, color.g, color.b, 0f), doubleSided: true);
        }
    }
}
