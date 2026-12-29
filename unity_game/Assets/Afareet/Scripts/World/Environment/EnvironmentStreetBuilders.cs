using UnityEngine;

namespace Afareet.World.Environment
{
    internal static partial class EnvironmentDetailBuilders
    {
        // ---------------------------------------------------------------
        // Street props (lamps, barriers, cones, bus stops, kiosks,
        // billboards, parked delivery bikes, blocks/barrels/dumpsters).
        // Gate Q1: every prop sits behind the guardrail (inner face
        // 9.5 m) by its full roadward extent, never on the drivable
        // asphalt (half-width 7 m) or the shoulder. Offsets/extents are
        // pinned in EnvironmentDetailPolicy; the clearance check uses
        // the per-prop extent so hairpin far legs are protected too.
        // This batch creates no colliders (merged visual mesh only),
        // but visual clutter in front of the guardrail is still banned.
        // No wood/rustic track furniture: concrete, dark metal, neon.
        // ---------------------------------------------------------------

        public static void BuildStreetProps(EnvironmentContext ctx, EnvironmentMeshBatch batch)
        {
            var profile = ctx.Profile;
            var count = ctx.Route.Length;
            var elevated = profile.Facades == FacadePlacement.TowersFromGround;
            var lampOffset = elevated
                ? EnvironmentDetailPolicy.LampPostElevatedOffset
                : EnvironmentDetailPolicy.LampPostOffset;

            for (var i = 0; i < count; i++)
            {
                var seed = i * 37;
                // Lamps alternating sides, glow pool spilling onto the road.
                if (i % 4 == 0)
                {
                    var side = (i / 4) % 2 == 0 ? 1f : -1f;
                    var pos = GroundPoint(ctx, i, side * lampOffset);
                    if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                            .RequiredCentreClearance(EnvironmentDetailPolicy.LampPostHalfExtent)))
                        BuildLamp(ctx, batch, pos, ctx.Forward[i],
                            -ctx.Right[i] * side, elevated);
                }
                // Jersey barriers on the outside of tighter corners.
                if (i % 3 == 0 && CornerSharpness(ctx, i) > 0.10f)
                {
                    var turn = TurnSign(ctx, i);
                    var side = -turn; // outside of the corner
                    for (var bIdx = -1; bIdx <= 1; bIdx++)
                    {
                        var j = (i + bIdx + count) % count;
                        var pos = GroundPoint(ctx, j, side * EnvironmentDetailPolicy.BarrierOffset);
                        if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                                .RequiredCentreClearance(EnvironmentDetailPolicy.BarrierHalfExtent)))
                            BuildBarrier(ctx, batch, pos, ctx.Forward[j], -ctx.Right[j] * side);
                    }
                    // Cone line behind the guardrail guiding into the corner.
                    for (var cIdx = 0; cIdx < 4; cIdx++)
                    {
                        var j = (i - 3 + cIdx + count) % count;
                        var pos = GroundPoint(ctx, j, side * EnvironmentDetailPolicy.ConeOffset);
                        if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                                .RequiredCentreClearance(EnvironmentDetailPolicy.ConeHalfExtent)))
                            BuildCone(ctx, batch, pos);
                    }
                }
                if (ctx.Hash(seed + 61) > profile.PropDensity) continue;

                if (i % 18 == 9)
                {
                    var side = (i / 18) % 2 == 0 ? 1f : -1f;
                    var pos = GroundPoint(ctx, i, side * (elevated
                        ? EnvironmentDetailPolicy.BusStopElevatedOffset
                        : EnvironmentDetailPolicy.BusStopOffset));
                    if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                            .RequiredCentreClearance(EnvironmentDetailPolicy.BusStopHalfExtent)))
                        BuildBusStop(ctx, batch, pos, ctx.Forward[i], -ctx.Right[i] * side, seed);
                }
                if (i % 16 == 5 && !elevated)
                {
                    var side = (i / 16) % 2 == 0 ? -1f : 1f;
                    var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.KioskOffset);
                    if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                            .RequiredCentreClearance(EnvironmentDetailPolicy.KioskHalfExtent)))
                        BuildKiosk(ctx, batch, pos, ctx.Forward[i], -ctx.Right[i] * side, seed);
                }
                if (i % 14 == 7)
                {
                    var side = (i / 14) % 2 == 0 ? 1f : -1f;
                    var pos = GroundPoint(ctx, i, side * (elevated
                        ? EnvironmentDetailPolicy.BillboardElevatedOffset
                        : EnvironmentDetailPolicy.BillboardOffset));
                    // 12 m centre check exceeds the extent requirement;
                    // kept as extra hairpin far-leg margin for the posts.
                    if (ctx.ClearOfRoute(pos, 12f))
                        BuildBillboard(ctx, batch, pos, ctx.Forward[i],
                            -ctx.Right[i] * side, seed, elevated);
                }
                if (i % 11 == 3 && !elevated)
                {
                    var side = ctx.Hash(seed + 62) < 0.5f ? -1f : 1f;
                    var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.ClutterOffset);
                    if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                            .RequiredCentreClearance(EnvironmentDetailPolicy.ClutterHalfExtent)))
                        BuildClutter(ctx, batch, pos, ctx.Forward[i], -ctx.Right[i] * side, seed);
                }
                if (i % 20 == 11 && !elevated)
                {
                    var side = (i / 20) % 2 == 0 ? 1f : -1f;
                    var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.ParkedBikeOffset);
                    if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                            .RequiredCentreClearance(EnvironmentDetailPolicy.ParkedBikeHalfExtent)))
                        BuildParkedBike(ctx, batch, pos, ctx.Forward[i], seed);
                }
            }
        }

        private static Vector3 GroundPoint(EnvironmentContext ctx, int i, float lateral)
        {
            var pos = ctx.Route[i] + ctx.Right[i] * lateral;
            pos.y = ctx.Route[i].y - 0.30f; // waypoint sits ~0.3 above road
            return pos;
        }

        private static float CornerSharpness(EnvironmentContext ctx, int i)
        {
            var count = ctx.Route.Length;
            var a = ctx.Forward[(i - 1 + count) % count];
            var b = ctx.Forward[(i + 1) % count];
            return 1f - Vector3.Dot(a, b);
        }

        private static float TurnSign(EnvironmentContext ctx, int i)
        {
            var count = ctx.Route.Length;
            var a = ctx.Forward[(i - 1 + count) % count];
            var b = ctx.Forward[(i + 1) % count];
            return Mathf.Sign(Vector3.Cross(a, b).y);
        }

        private static void BuildLamp(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 basePos, Vector3 u, Vector3 w, bool elevated)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            var height = elevated ? 7.5f : 6.2f;
            batch.AddCylinder(pal.LampIron, basePos, basePos + Vector3.up * 0.55f,
                0.30f, 8, White);
            batch.AddFrustum(pal.LampIron, basePos + Vector3.up * 0.4f,
                basePos + Vector3.up * height, 0.11f, 0.07f, 7, White);
            // Curved arm reaching over the road edge (two segments).
            var elbow = basePos + Vector3.up * height + w * 0.7f;
            var head = basePos + Vector3.up * (height + 0.35f) + w * 1.9f;
            batch.AddBeam(pal.LampIron, basePos + Vector3.up * height, elbow, 0.09f, White);
            batch.AddBeam(pal.LampIron, elbow, head, 0.08f, White);
            batch.AddBox(pal.LampIron, head + Vector3.up * 0.10f,
                new Vector3(0.42f, 0.16f, 1.05f), rot, White);
            batch.AddBox(pal.LampGlow, head - Vector3.up * 0.03f,
                new Vector3(0.34f, 0.10f, 0.92f), rot, White);
            // Glow pool on the asphalt below the head (vertex-colour falloff).
            var poolCentre = head;
            poolCentre.y = basePos.y + 0.045f;
            batch.AddDisc(pal.GlowPool, poolCentre, 3.4f, Vector3.up, 16,
                new Color(1f, 0.88f, 0.62f), new Color(0.15f, 0.12f, 0.10f));
            // Small neon ID band on the pole (stage accent colour).
            batch.AddCylinder(pal.Neon(Mathf.RoundToInt(basePos.x + basePos.z)),
                basePos + Vector3.up * 2.2f, basePos + Vector3.up * 2.45f,
                0.13f, 7, White, false);
        }

        private static void BuildBarrier(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, Vector3 w)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            // Jersey profile: wide base, tapered waist, top block.
            // Local X runs along the street, local +Z faces the road.
            batch.AddBox(pal.Concrete, pos + Vector3.up * 0.18f,
                new Vector3(2.6f, 0.36f, 0.62f), rot, White);
            batch.AddBox(pal.Concrete, pos + Vector3.up * 0.52f,
                new Vector3(2.6f, 0.34f, 0.40f), rot, White);
            batch.AddBox(pal.Concrete, pos + Vector3.up * 0.82f,
                new Vector3(2.6f, 0.28f, 0.26f), rot, White);
            // Reflective chevron stripes on the road face.
            for (var s = -1; s <= 1; s++)
                batch.AddBox(pal.BarrierStripe,
                    P(pos, u, w, s * 0.78f, 0.54f, 0.23f),
                    new Vector3(0.30f, 0.62f, 0.06f),
                    rot * Quaternion.Euler(0f, 0f, 28f), White);
        }

        private static void BuildCone(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos)
        {
            var pal = ctx.Palette;
            batch.AddBox(pal.ConeOrange, pos + Vector3.up * 0.035f,
                new Vector3(0.42f, 0.07f, 0.42f), Quaternion.identity, White);
            batch.AddFrustum(pal.ConeOrange, pos + Vector3.up * 0.06f,
                pos + Vector3.up * 0.72f, 0.21f, 0.055f, 9, White);
            batch.AddFrustum(pal.ConeWhite, pos + Vector3.up * 0.34f,
                pos + Vector3.up * 0.52f, 0.145f, 0.105f, 9, White);
        }

        private static void BuildBusStop(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, Vector3 w, int seed)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            // Back panel is an ad board with an Arabic sign; roof, bench, posts.
            batch.AddBox(pal.SignBoard, P(pos, u, w, 0f, 1.35f, -0.75f),
                new Vector3(4.4f, 2.3f, 0.14f), rot, White);
            var name = ArabicSignageStrokes.ShopNames[
                Mathf.Abs(seed + 3) % ArabicSignageStrokes.ShopNames.Length];
            DrawArabicSign(batch, pal.Neon(seed + 3), name, pos, u, w,
                0f, 1.55f, -0.66f, 3.9f, 1.15f);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 2.62f, -0.05f),
                new Vector3(4.7f, 0.12f, 1.9f), rot, White);
            batch.AddBox(pal.NeonGold, P(pos, u, w, 0f, 2.52f, 0.88f),
                new Vector3(4.7f, 0.09f, 0.09f), rot, White);
            for (var sSide = -1; sSide <= 1; sSide += 2)
                batch.AddBox(pal.DarkMetal, P(pos, u, w, sSide * 2.15f, 1.3f, 0.75f),
                    new Vector3(0.12f, 2.6f, 0.12f), rot, White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 0.55f, -0.35f), // metal bench seat
                new Vector3(3.6f, 0.12f, 0.55f), rot, White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 0.27f, -0.35f),
                new Vector3(3.2f, 0.5f, 0.12f), rot, White);
            // Route flag pole.
            batch.AddBeam(pal.DarkMetal, P(pos, u, w, 2.7f, 0f, 0.4f),
                P(pos, u, w, 2.7f, 3.3f, 0.4f), 0.07f, White);
            batch.AddBox(pal.NeonCyan, P(pos, u, w, 2.7f, 3.05f, 0.4f),
                new Vector3(0.55f, 0.4f, 0.08f), rot, White);
        }

        private static void BuildKiosk(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, Vector3 w, int seed)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            batch.AddBox(pal.KioskBody, P(pos, u, w, 0f, 1.25f, 0f),
                new Vector3(3.4f, 2.5f, 2.4f), rot, White);
            // Open serving hatch with warm interior + counter.
            Quad(batch, pal.ShopGlass, pos, u, w, -1.35f, 1.15f, 1.35f, 2.25f, 1.22f, White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 1.08f, 1.45f), // metal counter
                new Vector3(3.0f, 0.1f, 0.55f), rot, White);
            // Goods silhouettes on the counter.
            for (var g = 0; g < 5; g++)
                batch.AddBox(g % 2 == 0 ? pal.BarrelBlue : pal.BarrierStripe,
                    P(pos, u, w, -1.1f + g * 0.55f, 1.32f, 1.42f),
                    new Vector3(0.3f, 0.38f, 0.3f), rot, White);
            // Roof slab + striped awning + sign.
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 2.62f, 0.15f),
                new Vector3(3.9f, 0.16f, 3.1f), rot, White);
            for (var s = 0; s < 6; s++)
            {
                var x0 = -1.8f + s * 0.6f;
                batch.AddQuad(s % 2 == 0 ? pal.AwningA : pal.AwningB,
                    P(pos, u, w, x0, 2.05f, 2.35f), P(pos, u, w, x0 + 0.6f, 2.05f, 2.35f),
                    P(pos, u, w, x0 + 0.6f, 2.55f, 1.15f), P(pos, u, w, x0, 2.55f, 1.15f),
                    White, true);
            }
            batch.AddBox(pal.SignBoard, P(pos, u, w, 0f, 3.05f, 1.05f),
                new Vector3(3.6f, 0.72f, 0.14f), rot, White);
            var name = ArabicSignageStrokes.ShopNames[
                Mathf.Abs(seed + 5) % ArabicSignageStrokes.ShopNames.Length];
            DrawArabicSign(batch, pal.Neon(seed + 5), name, pos, u, w,
                0f, 3.05f, 1.14f, 3.3f, 0.58f);
            // Fridge glow box + concrete/metal storage blocks beside it.
            batch.AddBox(pal.WindowCool, P(pos, u, w, 2.05f, 0.95f, 0.7f),
                new Vector3(0.8f, 1.9f, 0.7f), rot, White);
            batch.AddBox(pal.Concrete, P(pos, u, w, -2.1f, 0.3f, 0.9f),
                new Vector3(0.65f, 0.6f, 0.65f), rot, White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, -2.05f, 0.88f, 0.85f),
                new Vector3(0.55f, 0.5f, 0.55f), rot * Quaternion.Euler(0f, 18f, 0f), White);
        }

        private static void BuildBillboard(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, Vector3 w, int seed, bool elevated)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            var baseY = elevated ? -14f : 0f; // posts rise from the city floor
            for (var sSide = -1; sSide <= 1; sSide += 2)
                batch.AddBox(pal.DarkMetal,
                    P(pos, u, w, sSide * 2.6f, (baseY + 5.2f) * 0.5f, 0f),
                    new Vector3(0.32f, 5.2f - baseY, 0.32f), rot, White);
            batch.AddBox(pal.SignBoard, P(pos, u, w, 0f, 6.6f, 0f),
                new Vector3(8.6f, 3.0f, 0.25f), rot, White);
            // Neon border frame.
            var neon = pal.Neon(seed);
            batch.AddBox(neon, P(pos, u, w, 0f, 8.18f, 0.16f),
                new Vector3(8.7f, 0.14f, 0.1f), rot, White);
            batch.AddBox(neon, P(pos, u, w, 0f, 5.02f, 0.16f),
                new Vector3(8.7f, 0.14f, 0.1f), rot, White);
            for (var sSide = -1; sSide <= 1; sSide += 2)
                batch.AddBox(neon, P(pos, u, w, sSide * 4.32f, 6.6f, 0.16f),
                    new Vector3(0.14f, 3.2f, 0.1f), rot, White);
            var name = ArabicSignageStrokes.ShopNames[
                Mathf.Abs(seed + 9) % ArabicSignageStrokes.ShopNames.Length];
            DrawArabicSign(batch, neon, name, pos, u, w, 0f, 6.85f, 0.18f, 7.6f, 1.9f);
            // Spirit-slash underline motif (game's own mark, original).
            for (var s = 0; s < 3; s++)
                batch.AddBox(pal.NeonGold,
                    P(pos, u, w, -1.2f + s * 1.2f, 5.45f, 0.18f),
                    new Vector3(0.22f, 0.85f, 0.08f),
                    rot * Quaternion.Euler(0f, 0f, s == 1 ? -24f : 24f), White);
            // Floodlight bar washing the board.
            batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 4.75f, 0.9f),
                new Vector3(6.5f, 0.12f, 0.12f), rot, White);
            for (var f = -2; f <= 2; f++)
                batch.AddBox(pal.LampGlow, P(pos, u, w, f * 1.5f, 4.88f, 0.9f),
                    new Vector3(0.34f, 0.16f, 0.24f), rot, White);
        }

        private static void BuildClutter(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, Vector3 w, int seed)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            var kind = ctx.Hash(seed + 63);
            if (kind < 0.4f)
            {
                // Dumpster with half-open lid + bags.
                batch.AddBox(pal.Dumpster, P(pos, u, w, 0f, 0.62f, 0f),
                    new Vector3(2.1f, 1.24f, 1.15f), rot, White);
                batch.AddBox(pal.DarkMetal, P(pos, u, w, 0f, 1.38f, -0.28f),
                    new Vector3(2.15f, 0.1f, 0.75f), rot * Quaternion.Euler(-22f, 0f, 0f), White);
                batch.AddEllipsoid(pal.GroundDark, P(pos, u, w, 1.45f, 0.34f, 0.3f),
                    new Vector3(0.42f, 0.36f, 0.42f), 7, 4, White, 0.7f);
                batch.AddEllipsoid(pal.GroundDark, P(pos, u, w, -1.4f, 0.3f, -0.2f),
                    new Vector3(0.38f, 0.32f, 0.38f), 7, 4, White, 0.7f);
            }
            else if (kind < 0.7f)
            {
                // Barrel cluster.
                for (var bIdx = 0; bIdx < 3; bIdx++)
                {
                    var bx = (bIdx - 1) * 0.72f;
                    var bz = bIdx == 1 ? 0.35f : -0.1f;
                    batch.AddCylinder(bIdx == 1 ? pal.BarrierStripe : pal.BarrelBlue,
                        P(pos, u, w, bx, 0f, bz), P(pos, u, w, bx, 0.92f, bz),
                        0.31f, 10, White);
                    batch.AddCylinder(pal.DarkMetal,
                        P(pos, u, w, bx, 0.44f, bz), P(pos, u, w, bx, 0.52f, bz),
                        0.325f, 10, White, false);
                }
            }
            else
            {
                // Concrete block stack + leaning dark-metal panel.
                batch.AddBox(pal.Concrete, P(pos, u, w, 0f, 0.35f, 0f),
                    new Vector3(0.95f, 0.7f, 0.95f), rot, White);
                batch.AddBox(pal.Concrete, P(pos, u, w, 0.85f, 0.3f, 0.25f),
                    new Vector3(0.8f, 0.6f, 0.8f), rot * Quaternion.Euler(0f, 14f, 0f), White);
                batch.AddBox(pal.DarkMetal, P(pos, u, w, 0.1f, 1.0f, 0f),
                    new Vector3(0.75f, 0.6f, 0.75f), rot * Quaternion.Euler(0f, -9f, 0f), White);
                batch.AddBox(pal.DarkMetal, P(pos, u, w, -0.95f, 0.75f, 0f),
                    new Vector3(0.09f, 1.9f, 0.42f), rot * Quaternion.Euler(0f, 0f, 24f), White);
                batch.AddBox(pal.NeonCyan, P(pos, u, w, -1.34f, 1.62f, 0f), // strip on panel top edge
                    new Vector3(0.11f, 0.08f, 0.44f), rot * Quaternion.Euler(0f, 0f, 24f), White);
            }
        }

        private static void BuildParkedBike(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, int seed)
        {
            var pal = ctx.Palette;
            var w = Vector3.Cross(Vector3.up, u).normalized;
            var rot = FrameRotation(u, w);
            var bodyMat = seed % 3 == 0 ? pal.BarrierStripe
                : seed % 3 == 1 ? pal.KioskBody : pal.BarrelBlue;
            // Wheels (discs + hub), step-through body, seat, delivery box.
            foreach (var wx in new[] { -0.72f, 0.72f })
            {
                batch.AddDisc(pal.DarkMetal, P(pos, u, w, wx, 0.34f, 0f),
                    0.34f, w, 12, White, White, true);
                batch.AddDisc(pal.AcUnit, P(pos, u, w, wx, 0.34f, 0.03f),
                    0.13f, w, 8, White, White, true);
            }
            batch.AddBox(bodyMat, P(pos, u, w, 0.05f, 0.52f, 0f),
                new Vector3(1.15f, 0.34f, 0.34f), rot, White);
            batch.AddBox(bodyMat, P(pos, u, w, 0.68f, 0.78f, 0f),
                new Vector3(0.34f, 0.62f, 0.36f), rot * Quaternion.Euler(0f, 0f, -14f), White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, -0.28f, 0.86f, 0f),
                new Vector3(0.78f, 0.14f, 0.36f), rot, White);
            batch.AddBox(pal.DarkMetal, P(pos, u, w, -0.88f, 0.95f, 0f), // metal delivery box
                new Vector3(0.52f, 0.52f, 0.52f), rot, White);
            batch.AddBeam(pal.DarkMetal, P(pos, u, w, 0.72f, 1.02f, -0.3f),
                P(pos, u, w, 0.72f, 1.02f, 0.3f), 0.05f, White);
            batch.AddBox(pal.LampGlow, P(pos, u, w, 0.88f, 0.88f, 0f),
                new Vector3(0.1f, 0.18f, 0.24f), rot, White);
            batch.AddBeam(pal.DarkMetal, P(pos, u, w, -0.1f, 0.42f, 0.16f),
                P(pos, u, w, -0.28f, 0.02f, 0.34f), 0.045f, White); // side stand
        }

        // ---------------------------------------------------------------
        // Vegetation + ground detail (distance-culled halves)
        // ---------------------------------------------------------------

        public static void BuildVegetationAndGround(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, int half)
        {
            var profile = ctx.Profile;
            var count = ctx.Route.Length;
            var start = half == 0 ? 0 : count / 2;
            var end = half == 0 ? count / 2 : count;
            var elevated = profile.Facades == FacadePlacement.TowersFromGround;

            for (var i = start; i < end; i++)
            {
                var seed = i * 41;
                if (!elevated)
                {
                    if (i % 3 == 0 && ctx.Hash(seed + 71) < profile.PalmDensity)
                    {
                        var side = (i / 3) % 2 == 0 ? 1f : -1f;
                        var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.PalmOffset);
                        if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                                .RequiredCentreClearance(EnvironmentDetailPolicy.PalmHalfExtent)))
                            BuildPalm(ctx, batch, pos, seed, 0.9f + ctx.Hash(seed + 72) * 0.35f);
                    }
                    if (i % 4 == 2 && ctx.Hash(seed + 73) < 0.75f)
                    {
                        var side = (i / 4) % 2 == 0 ? -1f : 1f;
                        var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.StreetTreeOffset);
                        if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                                .RequiredCentreClearance(EnvironmentDetailPolicy.StreetTreeHalfExtent)))
                            BuildStreetTree(ctx, batch, pos, seed);
                    }
                    if (i % 5 == 1)
                    {
                        var side = ctx.Hash(seed + 74) < 0.5f ? -1f : 1f;
                        var pos = GroundPoint(ctx, i, side * EnvironmentDetailPolicy.PlanterOffset);
                        if (ctx.ClearOfRoute(pos, EnvironmentDetailPolicy
                                .RequiredCentreClearance(EnvironmentDetailPolicy.PlanterHalfExtent)))
                            BuildPlanter(ctx, batch, pos, ctx.Forward[i], seed);
                    }
                }
                BuildGroundDetail(ctx, batch, i, seed);
            }
        }

        private static void BuildPalm(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 basePos, int seed, float scale)
        {
            var pal = ctx.Palette;
            // Planter ring at the base.
            batch.AddCylinder(pal.Planter, basePos, basePos + Vector3.up * 0.32f,
                0.85f, 10, White);
            // Curved, ringed trunk: stacked frustum segments leaning over.
            var leanAngle = ctx.Hash(seed + 75) * Mathf.PI * 2f;
            var lean = new Vector3(Mathf.Cos(leanAngle), 0f, Mathf.Sin(leanAngle));
            var height = 7.2f * scale;
            var segments = 6;
            var prev = basePos + Vector3.up * 0.2f;
            for (var s = 1; s <= segments; s++)
            {
                var t = s / (float)segments;
                var point = basePos + Vector3.up * (0.2f + height * t) +
                            lean * (1.15f * scale * t * t);
                batch.AddFrustum(s % 2 == 0 ? pal.PalmTrunk : pal.Planter,
                    prev, point, Mathf.Lerp(0.30f, 0.16f, t) * scale,
                    Mathf.Lerp(0.30f, 0.16f, (s + 1f) / segments) * scale, 7, White);
                prev = point;
            }
            var crown = prev;
            // Date clusters under the crown.
            for (var d = 0; d < 3; d++)
            {
                var angle = d / 3f * Mathf.PI * 2f + ctx.Hash(seed + 76) * 2f;
                var clusterPos = crown + new Vector3(Mathf.Cos(angle) * 0.42f,
                    -0.42f, Mathf.Sin(angle) * 0.42f) * scale;
                batch.AddEllipsoid(pal.BarrierStripe, clusterPos,
                    new Vector3(0.26f, 0.44f, 0.26f) * scale, 6, 4, White);
            }
            // Two frond tiers: tapered drooping quads with a centre rib fold.
            BuildFrondTier(ctx, batch, crown, seed, 9, 3.1f * scale, 0.55f, 1.15f);
            BuildFrondTier(ctx, batch, crown + Vector3.up * 0.28f * scale,
                seed + 5, 7, 2.4f * scale, 1.05f, 0.55f);
        }

        private static void BuildFrondTier(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 crown, int seed, int fronds, float length, float rise, float droop)
        {
            var pal = ctx.Palette;
            for (var f = 0; f < fronds; f++)
            {
                var angle = f / (float)fronds * Mathf.PI * 2f +
                            ctx.Hash(seed + f) * 0.5f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var side = new Vector3(-dir.z, 0f, dir.x);
                var mat = f % 3 == 0 ? pal.PalmFrondLight : pal.PalmFrond;
                // Three-segment frond: rises, arcs, droops; width tapers.
                var p0 = crown;
                var p1 = crown + dir * (length * 0.38f) + Vector3.up * (rise * length * 0.32f);
                var p2 = crown + dir * (length * 0.72f) +
                         Vector3.up * (rise * length * 0.30f - droop * length * 0.18f);
                var p3 = crown + dir * length +
                         Vector3.up * (rise * length * 0.12f - droop * length * 0.42f);
                FrondSegment(batch, mat, p0, p1, side, 0.10f, 0.30f);
                FrondSegment(batch, mat, p1, p2, side, 0.30f, 0.22f);
                FrondSegment(batch, mat, p2, p3, side, 0.22f, 0.03f);
            }
        }

        private static void FrondSegment(EnvironmentMeshBatch batch, Material mat,
            Vector3 a, Vector3 b, Vector3 side, float widthA, float widthB)
        {
            // V-fold cross-section: two quads meeting at a raised centre rib.
            var ribA = a + Vector3.up * widthA * 0.35f;
            var ribB = b + Vector3.up * widthB * 0.35f;
            batch.AddQuad(mat, a - side * widthA, ribA, ribB, b - side * widthB,
                White, true);
            batch.AddQuad(mat, ribA, a + side * widthA, b + side * widthB, ribB,
                White, true);
        }

        private static void BuildStreetTree(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 basePos, int seed)
        {
            var pal = ctx.Palette;
            batch.AddCylinder(pal.Planter, basePos, basePos + Vector3.up * 0.28f,
                0.7f, 9, White);
            var trunkTop = basePos + Vector3.up * 2.6f;
            batch.AddFrustum(pal.PalmTrunk, basePos + Vector3.up * 0.2f, trunkTop,
                0.24f, 0.13f, 7, White);
            // Branches into a three-blob canopy.
            for (var bIdx = 0; bIdx < 3; bIdx++)
            {
                var angle = bIdx / 3f * Mathf.PI * 2f + ctx.Hash(seed + 77) * 2f;
                var blobCentre = trunkTop + new Vector3(Mathf.Cos(angle) * 0.95f,
                    0.95f + ctx.Hash(seed + 78 + bIdx) * 0.5f, Mathf.Sin(angle) * 0.95f);
                batch.AddBeam(pal.PalmTrunk, trunkTop, blobCentre, 0.11f, White);
                batch.AddEllipsoid(bIdx == 1 ? pal.PalmFrondLight : pal.TreeCanopy,
                    blobCentre + Vector3.up * 0.35f,
                    new Vector3(1.35f, 1.05f, 1.35f), 8, 5, White, 0.75f);
            }
            batch.AddEllipsoid(pal.TreeCanopy, trunkTop + Vector3.up * 1.85f,
                new Vector3(1.5f, 1.15f, 1.5f), 8, 5, White, 0.8f);
        }

        private static void BuildPlanter(EnvironmentContext ctx, EnvironmentMeshBatch batch,
            Vector3 pos, Vector3 u, int seed)
        {
            var pal = ctx.Palette;
            var w = Vector3.Cross(Vector3.up, u).normalized;
            var rot = FrameRotation(u, w);
            batch.AddBox(pal.Planter, pos + Vector3.up * 0.3f,
                new Vector3(2.6f, 0.6f, 0.85f), rot, White);
            batch.AddEllipsoid(pal.Hedge, pos + Vector3.up * 0.85f,
                new Vector3(1.35f, 0.42f, 0.48f), 8, 5, White, 0.65f);
            // Flower dots in the hedge (small emissive flecks).
            for (var f = 0; f < 4; f++)
            {
                var offset = u * ((f - 1.5f) * 0.55f) +
                             w * (ctx.Hash(seed + 79 + f) - 0.5f) * 0.5f;
                batch.AddBox(f % 2 == 0 ? pal.NeonPink : pal.NeonGold,
                    pos + offset + Vector3.up * (0.95f + ctx.Hash(seed + 83 + f) * 0.25f),
                    new Vector3(0.11f, 0.11f, 0.11f), rot, White);
            }
        }

        private static void BuildGroundDetail(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, int i, int seed)
        {
            var profile = ctx.Profile;
            var pal = ctx.Palette;
            if (ctx.Hash(seed + 91) > profile.GroundDetailDensity) return;
            var u = ctx.Forward[i];
            var right = ctx.Right[i];
            var roadY = ctx.Route[i].y - 0.30f;
            // Flush surface decals only (patches/cracks/manhole/oil/drain
            // at roadY + ~0.02 m, no colliders, nothing raised): these are
            // road-surface dressing, not clutter props, so the Q1
            // behind-guardrail rule does not move them off the asphalt.

            // Asphalt patch rectangle, slightly rotated, vertex-darkened.
            if (ctx.Hash(seed + 92) < 0.55f)
            {
                var lateral = (ctx.Hash(seed + 93) - 0.5f) * 9f;
                var centre = ctx.Route[i] + right * lateral;
                centre.y = roadY + 0.018f;
                var w = Vector3.Cross(Vector3.up, u).normalized;
                var pw = 1.6f + ctx.Hash(seed + 94) * 2.6f;
                var pl = 2.2f + ctx.Hash(seed + 95) * 3.4f;
                batch.AddQuad(pal.GroundPatch,
                    P(centre, u, w, -pl * 0.5f, 0f, -pw * 0.5f),
                    P(centre, u, w, pl * 0.5f, 0f, -pw * 0.5f),
                    P(centre, u, w, pl * 0.5f, 0f, pw * 0.5f),
                    P(centre, u, w, -pl * 0.5f, 0f, pw * 0.5f),
                    new Color(0.7f, 0.7f, 0.72f));
                // Tar seam lines around the patch.
                batch.AddQuad(pal.Crack,
                    P(centre, u, w, -pl * 0.5f, 0.004f, -pw * 0.5f - 0.07f),
                    P(centre, u, w, pl * 0.5f, 0.004f, -pw * 0.5f - 0.07f),
                    P(centre, u, w, pl * 0.5f, 0.004f, -pw * 0.5f + 0.02f),
                    P(centre, u, w, -pl * 0.5f, 0.004f, -pw * 0.5f + 0.02f), White);
            }
            // Jagged crack polyline wandering across a lane.
            if (ctx.Hash(seed + 96) < 0.6f)
            {
                var lateral = (ctx.Hash(seed + 97) - 0.5f) * 10f;
                var point = ctx.Route[i] + right * lateral;
                point.y = roadY + 0.022f;
                for (var s = 0; s < 4; s++)
                {
                    var next = point + u * (0.8f + ctx.Hash(seed + 98 + s) * 0.7f) +
                               right * (ctx.Hash(seed + 102 + s) - 0.5f) * 0.9f;
                    next.y = point.y;
                    var side = Vector3.Cross(Vector3.up, (next - point).normalized) * 0.045f;
                    batch.AddQuad(pal.Crack, point - side, point + side,
                        next + side, next - side, White);
                    point = next;
                }
            }
            // Manhole with ring + slots, near a lane edge.
            if (i % 7 == 2)
            {
                var side = (i / 7) % 2 == 0 ? 1f : -1f;
                var centre = ctx.Route[i] + right * (side * 4.6f);
                centre.y = roadY + 0.02f;
                batch.AddDisc(pal.Manhole, centre, 0.52f, Vector3.up, 14, White, Grime);
                batch.AddDisc(pal.GroundDark, centre + Vector3.up * 0.006f, 0.40f,
                    Vector3.up, 14, White, White);
                for (var s = -1; s <= 1; s++)
                {
                    var slotCentre = centre + u * (s * 0.22f) + Vector3.up * 0.012f;
                    var w = Vector3.Cross(Vector3.up, u).normalized;
                    batch.AddQuad(pal.Crack,
                        P(slotCentre, u, w, -0.05f, 0f, -0.26f),
                        P(slotCentre, u, w, 0.05f, 0f, -0.26f),
                        P(slotCentre, u, w, 0.05f, 0f, 0.26f),
                        P(slotCentre, u, w, -0.05f, 0f, 0.26f), White);
                }
            }
            // Oil stain + drain grate at the gutter.
            if (ctx.Hash(seed + 106) < 0.4f)
            {
                var centre = ctx.Route[i] + right * ((ctx.Hash(seed + 107) - 0.5f) * 7f);
                centre.y = roadY + 0.016f;
                batch.AddDisc(pal.GroundDark, centre, 0.7f + ctx.Hash(seed + 108) * 0.8f,
                    Vector3.up, 12, new Color(0.3f, 0.3f, 0.34f), White);
            }
            if (i % 6 == 4)
            {
                var side = (i / 6) % 2 == 0 ? 1f : -1f;
                var centre = ctx.Route[i] + right * (side * 7.35f);
                centre.y = roadY + 0.02f;
                var w = Vector3.Cross(Vector3.up, u).normalized;
                batch.AddQuad(pal.Manhole,
                    P(centre, u, w, -0.55f, 0f, -0.30f), P(centre, u, w, 0.55f, 0f, -0.30f),
                    P(centre, u, w, 0.55f, 0f, 0.30f), P(centre, u, w, -0.55f, 0f, 0.30f),
                    White);
                for (var s = 0; s < 5; s++)
                {
                    var x = -0.44f + s * 0.22f;
                    batch.AddQuad(pal.Crack,
                        P(centre, u, w, x - 0.045f, 0.006f, -0.24f),
                        P(centre, u, w, x + 0.045f, 0.006f, -0.24f),
                        P(centre, u, w, x + 0.045f, 0.006f, 0.24f),
                        P(centre, u, w, x - 0.045f, 0.006f, 0.24f), White);
                }
            }
        }
    }
}
