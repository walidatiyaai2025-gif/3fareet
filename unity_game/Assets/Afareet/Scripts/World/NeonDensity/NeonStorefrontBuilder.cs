using Afareet.World.Environment;
using UnityEngine;

namespace Afareet.World.NeonDensity
{
    /// <summary>
    /// One lit Cairo shopfront unit, merged into the caller's batch:
    /// glowing interior behind glass with mullions and window-display
    /// shelves/silhouettes, striped awning, original Arabic neon sign with
    /// border, door, step, pilasters and wall AC units. A shuttered
    /// variant (closed shop, slatted shutter, dim sign) breaks up rows.
    /// Frame origin = shop centre at pavement level, +Z toward the road.
    /// Width ~7m, sign top ~4.6m: readable at racing speed, no colliders.
    /// </summary>
    public static class NeonStorefrontBuilder
    {
        public const float UnitWidth = 7f;
        public const float UnitHeight = 4.6f;

        public static void Build(EnvironmentMeshBatch batch, NeonFrame frame,
            int seed, int index, bool interiorDetail)
        {
            if (batch == null) return;
            bool shuttered = NeonDensityPolicy.Hash01(seed, index, 11) < .22f;
            int neonIndex = NeonDensityPolicy.Pick(seed, index,
                NeonDensityPolicy.NeonPalette.Length, 12);
            var neon = NeonDensityMaterials.Neon(neonIndex);
            string name = ArabicSignageStrokes.ShopNames[
                NeonDensityPolicy.Pick(seed, index, ArabicSignageStrokes.ShopNames.Length, 13)];
            float w = UnitWidth * (.85f + .3f * NeonDensityPolicy.Hash01(seed, index, 14));
            var rot = frame.Rotation;
            var white = Color.white;

            // Facade slab + pilasters + cornice (the building face the
            // sparse wireframe blocks were missing at street level).
            batch.AddBox(NeonDensityMaterials.ConcreteDark,
                frame.P(0f, 2.3f, -.35f), new Vector3(w, 4.6f, .7f), rot, white);
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(-w * .5f, 2.3f, 0f), new Vector3(.35f, 4.6f, .3f), rot, white);
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(w * .5f, 2.3f, 0f), new Vector3(.35f, 4.6f, .3f), rot, white);
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(0f, 4.55f, .05f), new Vector3(w + .3f, .22f, .5f), rot, white);
            // Pavement step.
            batch.AddBox(NeonDensityMaterials.ConcreteDark,
                frame.P(0f, .07f, .55f), new Vector3(w, .14f, 1.1f), rot, white);

            if (shuttered) BuildShutter(batch, frame, w, rot);
            else BuildOpenShop(batch, frame, w, rot, seed, index, interiorDetail);

            // Neon sign board + border + Arabic tube name.
            batch.AddBox(NeonDensityMaterials.SignBack,
                frame.P(0f, 3.85f, .12f), new Vector3(w * .92f, 1.05f, .18f), rot, white);
            NeonSignStrokes.Border(batch, shuttered
                ? NeonDensityMaterials.DarkMetal : neon, frame,
                0f, 3.85f, .24f, w * .92f, 1.05f);
            if (!shuttered)
                NeonSignStrokes.Draw(batch, neon, frame, name,
                    0f, 3.85f, .26f, w * .8f, .78f);

            // Perpendicular blade sign (the concept's stacked vertical
            // neon) on ~45% of open shops, plus a smaller stacked sign.
            if (!shuttered && NeonDensityPolicy.Hash01(seed, index, 21) < .45f)
            {
                float bx = (NeonDensityPolicy.Hash01(seed, index, 22) < .5f ? -1f : 1f)
                           * w * .42f;
                var bladeRot = rot * Quaternion.Euler(0f, 90f, 0f);
                batch.AddBox(NeonDensityMaterials.SignBack,
                    frame.P(bx, 4.9f, .85f), new Vector3(1.5f, 2.3f, .16f),
                    bladeRot, white);
                foreach (float faceSide in new[] { -.1f, .1f })
                {
                    var faceFrame = new NeonFrame(
                        frame.P(bx + faceSide, 4.9f, .85f),
                        frame.Forward * Mathf.Sign(faceSide),
                        frame.Right * Mathf.Sign(faceSide));
                    NeonSignStrokes.Border(batch, neon, faceFrame,
                        0f, 0f, 0f, 1.34f, 2.14f, .055f);
                    NeonSignStrokes.Draw(batch,
                        NeonDensityMaterials.Neon(neonIndex + 2), faceFrame,
                        name, 0f, .35f, .02f, 1.15f, .8f);
                }
                batch.AddBeam(NeonDensityMaterials.DarkMetal,
                    frame.P(bx, 5.9f, 0f), frame.P(bx, 5.9f, .85f), .06f, white);
                NeonGlow.Halo(batch, frame.P(bx, 4.9f, .9f), 1.7f,
                    frame.Forward, NeonDensityPolicy.NeonPalette[neonIndex], .13f);
            }
            if (!shuttered && NeonDensityPolicy.Hash01(seed, index, 23) < .3f)
            {
                var upper = NeonDensityMaterials.Neon(neonIndex + 5);
                batch.AddBox(NeonDensityMaterials.SignBack,
                    frame.P(-w * .18f, 5.6f, .1f),
                    new Vector3(w * .55f, .8f, .15f), rot, white);
                NeonSignStrokes.Border(batch, upper, frame,
                    -w * .18f, 5.6f, .2f, w * .55f, .8f, .05f);
                NeonSignStrokes.Draw(batch, upper, frame,
                    NeonDensityPolicy.BillboardBrands[NeonDensityPolicy.Pick(
                        seed, index, NeonDensityPolicy.BillboardBrands.Length, 24)],
                    -w * .18f, 5.6f, .22f, w * .46f, .55f);
            }
            // Wet reflection streaks: sign colour + warm interior spill
            // running from the shopfront across pavement into the road.
            if (!shuttered)
            {
                NeonGlow.GroundStreak(batch, frame, 0f, .4f, w * .8f, 7.5f,
                    NeonDensityPolicy.NeonPalette[neonIndex], 1f);
                NeonGlow.GroundStreak(batch, frame, -w * .12f, .3f, w * .55f,
                    5f, new Color(1f, .72f, .38f), .7f);
            }

            // Wall AC units with fan discs, the Cairo facade signature.
            int acCount = 1 + NeonDensityPolicy.Pick(seed, index, 3, 15);
            for (int i = 0; i < acCount; i++)
            {
                float x = -w * .38f + i * (w * .36f);
                float y = 5.05f + .15f * NeonDensityPolicy.Hash01(seed, index, 16 + i);
                batch.AddBox(NeonDensityMaterials.Galvanised,
                    frame.P(x, y, .05f), new Vector3(.85f, .62f, .35f), rot, white);
                batch.AddDisc(NeonDensityMaterials.DarkMetal,
                    frame.P(x, y, .24f), .22f, frame.Forward, 10, white, white);
                batch.AddBeam(NeonDensityMaterials.DarkMetal,
                    frame.P(x + .45f, y - .3f, 0f), frame.P(x + .45f, .2f, 0f),
                    .05f, white); // condensate pipe
            }
        }

        private static void BuildOpenShop(EnvironmentMeshBatch batch,
            NeonFrame frame, float w, Quaternion rot, int seed, int index,
            bool interiorDetail)
        {
            var white = Color.white;
            bool cool = NeonDensityPolicy.Hash01(seed, index, 17) < .35f;
            // Lit interior volume behind the glass.
            batch.AddBox(cool ? NeonDensityMaterials.InteriorCool
                              : NeonDensityMaterials.InteriorWarm,
                frame.P(-w * .12f, 1.55f, -.28f),
                new Vector3(w * .68f, 2.7f, .1f), rot, white);
            // Window display: shelf lines + product silhouettes.
            if (interiorDetail)
            {
                for (int shelf = 0; shelf < 3; shelf++)
                {
                    float y = .75f + shelf * .75f;
                    batch.AddBox(NeonDensityMaterials.DarkMetal,
                        frame.P(-w * .12f, y, -.16f),
                        new Vector3(w * .62f, .05f, .18f), rot, white);
                    for (int item = 0; item < 6; item++)
                    {
                        if (!NeonDensityPolicy.Keep(seed, index * 31 + shelf * 7 + item, .75f, 18))
                            continue;
                        float x = -w * .4f + item * (w * .11f);
                        float h = .28f + .3f * NeonDensityPolicy.Hash01(seed, index, 19 + shelf * 6 + item);
                        batch.AddBox(NeonDensityMaterials.Neon(
                                NeonDensityPolicy.Pick(seed, index + item, 8, 20)),
                            frame.P(x, y + h * .5f, -.16f),
                            new Vector3(.22f, h, .16f), rot, white);
                    }
                }
                // Counter silhouette.
                batch.AddBox(NeonDensityMaterials.DarkMetal,
                    frame.P(-w * .12f, .5f, -.05f),
                    new Vector3(w * .55f, 1f, .3f), rot, white);
            }
            // Glass + mullions.
            batch.AddBox(NeonDensityMaterials.ShopGlass,
                frame.P(-w * .12f, 1.55f, .02f),
                new Vector3(w * .68f, 2.7f, .05f), rot, white);
            for (int m = -1; m <= 1; m++)
                batch.AddBox(NeonDensityMaterials.DarkMetal,
                    frame.P(-w * .12f + m * w * .22f, 1.55f, .06f),
                    new Vector3(.07f, 2.7f, .07f), rot, white);
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(-w * .12f, 2.92f, .06f),
                new Vector3(w * .7f, .09f, .09f), rot, white);
            // Door with lit transom.
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(w * .34f, 1.35f, .02f), new Vector3(1f, 2.7f, .08f), rot, white);
            batch.AddBox(NeonDensityMaterials.ShopGlass,
                frame.P(w * .34f, 1.75f, .07f), new Vector3(.8f, 1.7f, .04f), rot, white);
            batch.AddBox(NeonDensityMaterials.Galvanised,
                frame.P(w * .34f - .32f, 1.25f, .12f), new Vector3(.05f, .5f, .05f), rot, white);
            // Striped sloped awning over window + door.
            var awningRot = rot * Quaternion.Euler(24f, 0f, 0f);
            int stripes = 7;
            for (int s = 0; s < stripes; s++)
            {
                float x = -w * .45f + (s + .5f) * (w * .9f / stripes);
                batch.AddBox(s % 2 == 0 ? NeonDensityMaterials.AwningCloth
                                        : NeonDensityMaterials.AwningStripe,
                    frame.P(x, 3.12f, .62f),
                    new Vector3(w * .9f / stripes, .05f, 1.45f), awningRot, white);
            }
            batch.AddBeam(NeonDensityMaterials.DarkMetal,
                frame.P(-w * .45f, 2.78f, 1.28f), frame.P(w * .45f, 2.78f, 1.28f),
                .05f, white);
        }

        private static void BuildShutter(EnvironmentMeshBatch batch,
            NeonFrame frame, float w, Quaternion rot)
        {
            var white = Color.white;
            for (int slat = 0; slat < 11; slat++)
                batch.AddBox(NeonDensityMaterials.Shutter,
                    frame.P(0f, .28f + slat * .26f, .03f),
                    new Vector3(w * .82f, .2f, .06f), rot, white);
            batch.AddBox(NeonDensityMaterials.DarkMetal,
                frame.P(0f, 3.15f, .08f), new Vector3(w * .86f, .3f, .22f), rot, white);
            // Faded painted stripe so closed shops still read at speed.
            batch.AddBox(NeonDensityMaterials.BarrierRed,
                frame.P(0f, 1.5f, .08f), new Vector3(w * .82f, .28f, .03f), rot, white);
        }
    }

    /// <summary>
    /// Billboard for a fictional in-game brand: varied sizes, emissive
    /// neon frame, procedural face, big Arabic brand strokes, graphic
    /// bars/disc, support posts (or rooftop legs), floodlight arms and a
    /// finished back panel. Frame origin = ground under board centre.
    /// </summary>
    public static class NeonBillboardBuilder
    {
        public enum Size { Small, Medium, Large }

        public static Vector2 Dimensions(Size size) => size switch
        {
            Size.Small => new Vector2(6f, 2.6f),
            Size.Large => new Vector2(15f, 5.2f),
            _ => new Vector2(10f, 3.6f)
        };

        public static void Build(EnvironmentMeshBatch batch, NeonFrame frame,
            int seed, int index, Size size, float boardCentreHeight = 7.5f)
        {
            if (batch == null) return;
            var dim = Dimensions(size);
            var rot = frame.Rotation;
            var white = Color.white;
            int neonIndex = NeonDensityPolicy.Pick(seed, index, 8, 31);
            var neon = NeonDensityMaterials.Neon(neonIndex);
            var accent = NeonDensityMaterials.Neon(neonIndex + 3);
            string brand = NeonDensityPolicy.BillboardBrands[
                NeonDensityPolicy.Pick(seed, index,
                    NeonDensityPolicy.BillboardBrands.Length, 32)];
            float cy = boardCentreHeight;

            // Posts + cross brace.
            foreach (float px in new[] { -dim.x * .32f, dim.x * .32f })
                batch.AddCylinder(NeonDensityMaterials.Galvanised,
                    frame.P(px, 0f, -.3f), frame.P(px, cy - dim.y * .4f, -.3f),
                    .16f, 8, white);
            batch.AddBeam(NeonDensityMaterials.DarkMetal,
                frame.P(-dim.x * .32f, cy * .45f, -.3f),
                frame.P(dim.x * .32f, cy * .45f, -.3f), .12f, white);

            // Cabinet, face, back.
            batch.AddBox(NeonDensityMaterials.SignBack,
                frame.P(0f, cy, 0f), new Vector3(dim.x, dim.y, .35f), rot, white);
            batch.AddBox(NeonDensityMaterials.BillboardFace(),
                frame.P(0f, cy, .2f), new Vector3(dim.x - .3f, dim.y - .3f, .06f),
                rot, NeonDensityPolicy.NeonPalette[neonIndex]);
            NeonSignStrokes.Border(batch, neon, frame, 0f, cy, .26f,
                dim.x - .15f, dim.y - .15f, .09f);
            NeonSignStrokes.Draw(batch, neon, frame, brand,
                -dim.x * .08f, cy + dim.y * .08f, .3f, dim.x * .68f, dim.y * .52f);
            // Original graphic: rising bars + disc (no logos, no brands).
            for (int bar = 0; bar < 4; bar++)
            {
                float h = dim.y * (.16f + bar * .11f);
                batch.AddBox(accent,
                    frame.P(dim.x * (.3f + bar * .045f), cy - dim.y * .32f + h * .5f, .28f),
                    new Vector3(dim.x * .03f, h, .05f), rot, white);
            }
            batch.AddDisc(accent, frame.P(-dim.x * .4f, cy - dim.y * .28f, .28f),
                dim.y * .13f, frame.Forward, 14, white, white);
            // Slogan strip.
            batch.AddBox(accent, frame.P(-dim.x * .08f, cy - dim.y * .34f, .27f),
                new Vector3(dim.x * .6f, dim.y * .07f, .04f), rot, white);

            NeonGlow.GroundStreak(batch, frame, 0f, .5f, dim.x * .75f,
                11f, NeonDensityPolicy.NeonPalette[neonIndex], .9f);
            NeonGlow.Halo(batch, frame.P(0f, cy, .6f), dim.x * .42f,
                frame.Forward, NeonDensityPolicy.NeonPalette[neonIndex], .1f);

            // Floodlight arms washing the face.
            for (int i = -1; i <= 1; i++)
            {
                var baseP = frame.P(i * dim.x * .3f, cy - dim.y * .55f, .15f);
                var headP = frame.P(i * dim.x * .3f, cy - dim.y * .62f, 1.1f);
                batch.AddBeam(NeonDensityMaterials.DarkMetal, baseP, headP, .06f, white);
                batch.AddBox(NeonDensityMaterials.LampHead, headP,
                    new Vector3(.42f, .18f, .3f), rot, white);
            }
        }
    }
}
