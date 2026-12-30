using Afareet.Rendering.NeonNight;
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
            string name = NeonSignCatalog.ShopNames[
                NeonDensityPolicy.Pick(seed, index, NeonSignCatalog.ShopNames.Length, 13)];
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

            BuildUpperFacade(batch, frame, w, rot, seed, index);
            if (shuttered) BuildShutter(batch, frame, w, rot);
            else BuildOpenShop(batch, frame, w, rot, seed, index, interiorDetail);

            // Neon sign board + border + Arabic tube name.
            batch.AddBox(NeonDensityMaterials.SignBack,
                frame.P(0f, 3.85f, .12f), new Vector3(w * .92f, 1.05f, .18f), rot, white);
            NeonSignStrokes.Border(batch, shuttered
                ? NeonDensityMaterials.DarkMetal : neon, frame,
                0f, 3.85f, .24f, w * .92f, 1.05f);
            NeonSignStrokes.Draw(batch, shuttered
                    ? NeonDensityMaterials.Galvanised : neon, frame, name,
                0f, 3.85f, .26f, w * .8f, .78f);
            if (!shuttered)
            {
                NeonGlow.Halo(batch, frame.P(0f, 3.85f, .6f), w * .44f,
                    frame.Forward, NeonDensityPolicy.NeonPalette[neonIndex], .17f);
                NeonGlow.Halo(batch, frame.P(-w * .12f, 1.6f, .85f), w * .4f,
                    frame.Forward, new Color(1f, .72f, .38f), .12f);
            }

            // Perpendicular blade sign (the concept's stacked vertical
            // neon) on ~45% of open shops, plus a smaller stacked sign.
            if (!shuttered && NeonDensityPolicy.Hash01(seed, index, 21) < .55f)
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
            if (!shuttered && NeonDensityPolicy.Hash01(seed, index, 23) < .42f)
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


        /// <summary>Dense Cairo upper facade above the shop: 2-4 varied
        /// floors set back from the sign line, recessed frames with proud
        /// panes, ~65% lit windows (warm/cool mix, steady emissive),
        /// balconies with rails/laundry, shutters, side-return windows so
        /// party walls are never blank slabs, floor bands, cornice and
        /// parapet. All merged boxes in capped materials: no new draws.</summary>
        private static void BuildUpperFacade(EnvironmentMeshBatch batch,
            NeonFrame frame, float w, Quaternion rot, int seed, int index)
        {
            var white = Color.white;
            int floors = 2 + NeonDensityPolicy.Pick(seed, index, 3, 41);
            float setback = .25f + .85f * NeonDensityPolicy.Hash01(seed, index, 42);
            float zf = -.1f - setback;              // facade front plane
            float baseY = 4.65f, floorH = 3f;
            float topY = baseY + floors * floorH;
            // AfareetLit ignores vertex colour, so body variety comes
            // from material choice within the capped palette.
            var bodies = new[]
            {
                NeonDensityMaterials.ConcreteDark, NeonDensityMaterials.Shutter,
                NeonDensityMaterials.TunnelWall, NeonDensityMaterials.ConcreteDark
            };
            var body = bodies[NeonDensityPolicy.Pick(seed, index, bodies.Length, 43)];
            var tint = white;
            batch.AddBox(body,
                frame.P(0f, baseY + floors * floorH * .5f, zf - 1.7f),
                new Vector3(w, floors * floorH, 3.4f), rot, tint);
            // Cornice + parapet + occasional roof hut / tank silhouette.
            batch.AddBox(NeonDensityMaterials.Galvanised,
                frame.P(0f, topY + .12f, zf + .12f),
                new Vector3(w + .35f, .28f, .55f), rot, white);
            batch.AddBox(body,
                frame.P(0f, topY + .55f, zf - .1f),
                new Vector3(w, .6f, .3f), rot, tint);
            if (NeonDensityPolicy.Hash01(seed, index, 44) < .55f)
                batch.AddBox(body,
                    frame.P(-w * .24f, topY + 1.15f, zf - 1.5f),
                    new Vector3(2.2f, 1.7f, 2f), rot, tint);
            if (NeonDensityPolicy.Hash01(seed, index, 45) < .4f)
                batch.AddCylinder(NeonDensityMaterials.Galvanised,
                    frame.P(w * .27f, topY + .3f, zf - 1.6f),
                    frame.P(w * .27f, topY + 1.9f, zf - 1.6f), .8f, 9, white);

            int cols = 3;
            for (int f = 0; f < floors; f++)
            {
                float y = baseY + f * floorH + 1.65f;
                batch.AddBox(NeonDensityMaterials.Galvanised,
                    frame.P(0f, baseY + f * floorH + .18f, zf + .06f),
                    new Vector3(w + .1f, .16f, .22f), rot, white); // floor band
                for (int c = 0; c < cols; c++)
                {
                    float x = -w * .5f + (c + .5f) * (w / cols);
                    int cell = index * 97 + f * 13 + c;
                    float roll = NeonDensityPolicy.Hash01(seed, cell, 46);
                    var pane = roll < .44f ? NeonDensityMaterials.WindowWarm
                        : roll < .65f ? NeonDensityMaterials.WindowCool
                        : NeonDensityMaterials.WindowDark;
                    // Recessed frame, proud pane, cross mullion, sill.
                    batch.AddBox(NeonDensityMaterials.DarkMetal,
                        frame.P(x, y, zf + .05f), new Vector3(1.34f, 1.94f, .16f), rot, white);
                    batch.AddQuad(pane,
                        frame.P(x - .56f, y - .86f, zf + .14f),
                        frame.P(x + .56f, y - .86f, zf + .14f),
                        frame.P(x + .56f, y + .86f, zf + .14f),
                        frame.P(x - .56f, y + .86f, zf + .14f), white, true);
                    batch.AddBox(NeonDensityMaterials.DarkMetal,
                        frame.P(x, y, zf + .18f), new Vector3(.06f, 1.72f, .04f), rot, white);
                    batch.AddBox(NeonDensityMaterials.DarkMetal,
                        frame.P(x, y + .28f, zf + .18f), new Vector3(1.12f, .06f, .04f), rot, white);
                    batch.AddBox(NeonDensityMaterials.Galvanised,
                        frame.P(x, y - 1.04f, zf + .14f), new Vector3(1.55f, .12f, .34f), rot, white);
                    if (NeonDensityPolicy.Hash01(seed, cell, 47) < .3f)
                        foreach (float sx in new[] { -1f, 1f }) // shutters
                            batch.AddBox(NeonDensityMaterials.Shutter,
                                frame.P(x + sx * .92f, y, zf + .08f),
                                new Vector3(.42f, 1.8f, .07f), rot, white);
                    if (NeonDensityPolicy.Hash01(seed, cell, 48) < .42f)
                    {
                        float slabY = y - 1.18f; // balcony
                        batch.AddBox(NeonDensityMaterials.ConcreteDark,
                            frame.P(x, slabY, zf + .62f),
                            new Vector3(2f, .15f, 1.25f), rot, tint);
                        batch.AddBox(NeonDensityMaterials.DarkMetal,
                            frame.P(x, slabY + .92f, zf + 1.2f),
                            new Vector3(2f, .07f, .07f), rot, white);
                        for (int b = -2; b <= 2; b++)
                            batch.AddBox(NeonDensityMaterials.DarkMetal,
                                frame.P(x + b * .42f, slabY + .48f, zf + 1.2f),
                                new Vector3(.045f, .88f, .045f), rot, white);
                        foreach (float sx in new[] { -1f, 1f })
                            batch.AddBox(NeonDensityMaterials.DarkMetal,
                                frame.P(x + sx * .98f, slabY + .92f, zf + .62f),
                                new Vector3(.07f, .07f, 1.2f), rot, white);
                        if (NeonDensityPolicy.Hash01(seed, cell, 49) < .45f)
                            batch.AddBox(NeonDensityMaterials.AwningStripe,
                                frame.P(x + .45f, slabY + .62f, zf + 1.16f),
                                new Vector3(.75f, .55f, .04f), rot, white); // laundry
                    }
                    else if (NeonDensityPolicy.Hash01(seed, cell, 50) < .4f)
                    {
                        batch.AddBox(NeonDensityMaterials.Galvanised,
                            frame.P(x + .95f, y - .5f, zf + .24f),
                            new Vector3(.8f, .58f, .42f), rot, white); // AC unit
                        batch.AddDisc(NeonDensityMaterials.DarkMetal,
                            frame.P(x + .95f, y - .5f, zf + .46f), .2f,
                            frame.Forward, 9, white, white);
                    }
                }
                // Side-return windows: party walls read as inhabited.
                foreach (float sx in new[] { -1f, 1f })
                foreach (float dz in new[] { -1.1f, -2.5f })
                {
                    float roll = NeonDensityPolicy.Hash01(seed,
                        index * 57 + f * 7 + (sx > 0f ? 3 : 0), 51);
                    float sxp = sx * (w * .5f + .04f);
                    batch.AddQuad(roll < .5f ? NeonDensityMaterials.WindowWarm
                            : NeonDensityMaterials.WindowDark,
                        frame.P(sxp, y - .67f, zf + dz - .47f),
                        frame.P(sxp, y - .67f, zf + dz + .47f),
                        frame.P(sxp, y + .67f, zf + dz + .47f),
                        frame.P(sxp, y + .67f, zf + dz - .47f), white, true);
                }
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
            int stripes = 9;
            for (int s = 0; s < stripes; s++)
            {
                float x = -w * .45f + (s + .5f) * (w * .9f / stripes);
                var cloth = s % 2 == 0 ? NeonDensityMaterials.AwningCloth
                                        : NeonDensityMaterials.AwningStripe;
                batch.AddBox(cloth, frame.P(x, 3.12f, .62f),
                    new Vector3(w * .9f / stripes, .09f, 1.5f), awningRot, white);
                // Hanging valance flap on the street edge.
                batch.AddBox(cloth, frame.P(x, 2.6f, 1.3f),
                    new Vector3(w * .9f / stripes, .44f, .05f), rot, white);
            }
            // Awning side cheeks + support rods.
            foreach (float sx in new[] { -w * .45f, w * .45f })
            {
                batch.AddBox(NeonDensityMaterials.AwningCloth,
                    frame.P(sx, 2.95f, .75f), new Vector3(.05f, .7f, 1.25f),
                    awningRot, white);
                batch.AddBeam(NeonDensityMaterials.DarkMetal,
                    frame.P(sx, 3.35f, .05f), frame.P(sx, 2.82f, 1.28f), .04f, white);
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
