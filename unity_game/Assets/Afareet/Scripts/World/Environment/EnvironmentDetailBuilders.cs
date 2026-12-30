using UnityEngine;

namespace Afareet.World.Environment
{
    /// <summary>Shared material palette for the detail pass. Every material
    /// comes from RuntimeMaterials' cache, so colours already used by the
    /// stage builders are shared, not duplicated.</summary>
    internal sealed class EnvironmentPalette
    {
        public readonly Material[] FacadeBodies;
        public readonly Material Trim, DarkMetal, Concrete;
        public readonly Material WindowWarm, WindowCool, WindowTv,
            WindowDark, Shutter, Curtain;
        public readonly Material AcUnit, AwningA, AwningB, ShopGlass, SignBoard;
        public readonly Material NeonPink, NeonCyan, NeonGold;
        public readonly Material LampIron, LampGlow, GlowPool;
        public readonly Material BarrierStripe, ConeOrange, ConeWhite;
        public readonly Material KioskBody, CrateWood, BarrelBlue, Dumpster;
        public readonly Material PalmTrunk, PalmFrond, PalmFrondLight,
            TreeCanopy, Hedge, Planter;
        public readonly Material GroundDark, GroundPatch, Manhole, Crack;
        public readonly Material StarBright, StarDim, MoonDisc, Halo, SunGlow;
        public readonly Material[] SkyBands;
        public readonly Material CloudBody, CloudLit, SkylineNear, SkylineFar;

        public EnvironmentPalette(EnvironmentDetailPolicy.StageProfile profile)
        {
            Material Lit(Color c, float m = 0.08f, float s = 0.35f, float e = 0f) =>
                RuntimeMaterials.Lit(c, m, s, e);

            FacadeBodies = new[]
            {
                Lit(new Color(0.52f, 0.42f, 0.33f)), // sand render
                Lit(new Color(0.50f, 0.34f, 0.32f)), // faded rose
                Lit(new Color(0.36f, 0.40f, 0.48f)), // grey-blue
                Lit(new Color(0.55f, 0.44f, 0.26f))  // ochre
            };
            Trim = Lit(new Color(0.62f, 0.58f, 0.52f));
            DarkMetal = Lit(new Color(0.10f, 0.10f, 0.13f), 0.45f, 0.5f);
            Concrete = Lit(new Color(0.42f, 0.41f, 0.42f));
            WindowWarm = Lit(new Color(1f, 0.62f, 0.26f), 0.1f, 0.6f, 1.55f);
            WindowCool = Lit(new Color(0.62f, 0.82f, 1f), 0.1f, 0.6f, 1.25f);
            WindowTv = Lit(new Color(0.35f, 0.55f, 1f), 0.1f, 0.6f, 1.9f);
            WindowDark = Lit(new Color(0.05f, 0.07f, 0.12f), 0.35f, 0.7f);
            Shutter = Lit(new Color(0.30f, 0.38f, 0.36f));
            Curtain = Lit(new Color(0.48f, 0.40f, 0.34f));
            AcUnit = Lit(new Color(0.58f, 0.60f, 0.62f), 0.3f, 0.45f);
            AwningA = Lit(new Color(0.55f, 0.16f, 0.14f));
            AwningB = Lit(new Color(0.72f, 0.66f, 0.55f));
            ShopGlass = Lit(new Color(1f, 0.72f, 0.38f), 0.15f, 0.7f, 0.95f);
            SignBoard = Lit(new Color(0.07f, 0.07f, 0.11f), 0.2f, 0.5f);
            NeonPink = Lit(new Color(1f, 0.16f, 0.55f), 0.1f, 0.8f, 3.0f);
            NeonCyan = Lit(new Color(0.05f, 0.80f, 1f), 0.1f, 0.8f, 3.0f);
            NeonGold = Lit(new Color(1f, 0.55f, 0.10f), 0.1f, 0.8f, 2.6f);
            LampIron = Lit(new Color(0.12f, 0.13f, 0.16f), 0.5f, 0.5f);
            LampGlow = Lit(new Color(1f, 0.66f, 0.30f), 0.1f, 0.7f, 2.4f);
            GlowPool = Lit(new Color(0.42f, 0.27f, 0.12f), 0.05f, 0.3f, 0.55f);
            BarrierStripe = Lit(new Color(0.95f, 0.42f, 0.08f), 0.1f, 0.5f, 0.45f);
            ConeOrange = Lit(new Color(0.92f, 0.38f, 0.08f), 0.05f, 0.45f, 0.25f);
            ConeWhite = Lit(new Color(0.85f, 0.85f, 0.82f), 0.05f, 0.5f, 0.35f);
            KioskBody = Lit(new Color(0.16f, 0.38f, 0.34f));
            CrateWood = Lit(new Color(0.45f, 0.32f, 0.18f));
            BarrelBlue = Lit(new Color(0.14f, 0.30f, 0.62f), 0.3f, 0.5f);
            Dumpster = Lit(new Color(0.16f, 0.34f, 0.22f), 0.35f, 0.45f);
            PalmTrunk = Lit(new Color(0.38f, 0.29f, 0.20f));
            PalmFrond = Lit(new Color(0.10f, 0.34f, 0.16f));
            PalmFrondLight = Lit(new Color(0.18f, 0.48f, 0.20f));
            TreeCanopy = Lit(new Color(0.12f, 0.36f, 0.18f));
            Hedge = Lit(new Color(0.09f, 0.28f, 0.14f));
            Planter = Lit(new Color(0.48f, 0.36f, 0.28f));
            GroundDark = Lit(new Color(0.07f, 0.07f, 0.09f));
            GroundPatch = Lit(new Color(0.13f, 0.13f, 0.16f));
            Manhole = Lit(new Color(0.22f, 0.23f, 0.26f), 0.55f, 0.45f);
            Crack = Lit(new Color(0.04f, 0.04f, 0.05f));
            StarBright = Lit(new Color(0.95f, 0.97f, 1f), 0f, 0.2f, 3.0f);
            StarDim = Lit(new Color(0.75f, 0.80f, 1f), 0f, 0.2f, 1.6f);
            MoonDisc = Lit(new Color(0.92f, 0.94f, 1f), 0f, 0.2f, 1.9f);
            Halo = Lit(new Color(0.45f, 0.50f, 0.75f), 0f, 0.2f, 0.4f);
            SunGlow = Lit(new Color(1f, 0.52f, 0.20f), 0f, 0.2f, 2.3f);
            // Emission on sky bands compensates exponential fog at dome
            // distance so the gradient survives to the camera.
            SkyBands = new Material[profile.SkyBands.Length];
            for (var i = 0; i < SkyBands.Length; i++)
                SkyBands[i] = Lit(profile.SkyBands[i], 0f, 0.1f, 0.9f);
            CloudBody = Lit(profile.CloudBody, 0f, 0.15f, 0.55f);
            CloudLit = Lit(profile.CloudLit, 0f, 0.15f, 0.8f);
            SkylineNear = Lit(profile.SkylineNear, 0.05f, 0.25f, 0.18f);
            SkylineFar = Lit(profile.SkylineFar, 0.05f, 0.25f, 0.30f);
        }

        public Material Neon(int seed) =>
            seed % 3 == 0 ? NeonPink : seed % 3 == 1 ? NeonCyan : NeonGold;
    }

    /// <summary>Route frame data shared by every builder.</summary>
    internal sealed class EnvironmentContext
    {
        public EnvironmentDetailPolicy.StageProfile Profile;
        public EnvironmentPalette Palette;
        public Vector3[] Route;
        public Vector3[] Right;
        public Vector3[] Forward;
        public Vector3 Centroid;
        public float RouteExtent;
        public int SeedBase;

        public bool ClearOfRoute(Vector3 point, float clearance) =>
            EnvironmentDetailPolicy.MinDistanceToRouteXZ(point, Route) >= clearance;

        public float Hash(int seed) => EnvironmentDetailPolicy.Hash01(SeedBase + seed);
    }

    /// <summary>
    /// Geometry builders for the detail pass. Everything is emitted into
    /// merged material batches in world space; local frames are built from
    /// (tangent U, up V, toward-road W) triples so facades/props align with
    /// the street they dress.
    /// </summary>
    internal static partial class EnvironmentDetailBuilders
    {
        private static readonly Color White = Color.white;
        private static readonly Color Grime = new Color(0.45f, 0.42f, 0.40f);

        private static Vector3 P(Vector3 origin, Vector3 u, Vector3 w,
            float x, float y, float z) => origin + u * x + Vector3.up * y + w * z;

        private static void Quad(EnvironmentMeshBatch batch, Material material,
            Vector3 origin, Vector3 u, Vector3 w,
            float x0, float y0, float x1, float y1, float z, Color color)
        {
            batch.AddQuad(material,
                P(origin, u, w, x0, y0, z), P(origin, u, w, x1, y0, z),
                P(origin, u, w, x1, y1, z), P(origin, u, w, x0, y1, z), color);
        }

        private static Quaternion FrameRotation(Vector3 u, Vector3 w) =>
            Quaternion.LookRotation(w, Vector3.up);

        // ---------------------------------------------------------------
        // Facades
        // ---------------------------------------------------------------

        public static void BuildFacades(EnvironmentContext ctx, EnvironmentMeshBatch batch)
        {
            var profile = ctx.Profile;
            var count = ctx.Route.Length;
            for (var i = 0; i < count; i += profile.FacadeStride)
            {
                for (var side = -1; side <= 1; side += 2)
                {
                    if (profile.Facades == FacadePlacement.InfieldOnly)
                    {
                        var toCentroid = ctx.Centroid - ctx.Route[i];
                        if (Vector3.Dot(toCentroid, ctx.Right[i]) * side < 0f) continue;
                    }
                    var seed = i * 31 + (side > 0 ? 7 : 13);
                    if (profile.Facades == FacadePlacement.SparseLow &&
                        ctx.Hash(seed + 1) < 0.45f) continue;
                    if (ctx.Hash(seed + 2) < 0.10f) continue; // side-street gap

                    var offset = profile.FacadeOffset + ctx.Hash(seed + 3) * 7f;
                    var centre = ctx.Route[i] + ctx.Right[i] * (side * offset);
                    var baseY = profile.Facades == FacadePlacement.TowersFromGround
                        ? 0f : ctx.Route[i].y - 0.35f;
                    centre.y = baseY;
                    if (!ctx.ClearOfRoute(centre, 13f)) continue;
                    BuildBuilding(ctx, batch, centre, ctx.Forward[i],
                        -ctx.Right[i] * side, seed);
                }
            }
        }

        private static void BuildBuilding(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, Vector3 origin, Vector3 u, Vector3 w, int seed)
        {
            var profile = ctx.Profile;
            var pal = ctx.Palette;
            var width = 11f + ctx.Hash(seed + 4) * 6f;
            var depth = 9f + ctx.Hash(seed + 5) * 4f;
            var height = Mathf.Lerp(profile.FacadeMinHeight,
                profile.FacadeMaxHeight, ctx.Hash(seed + 6));
            if (profile.Facades == FacadePlacement.TowersFromGround)
                height = Mathf.Max(height, ctx.Route[0].y + 16f);
            var body = pal.FacadeBodies[
                Mathf.FloorToInt(ctx.Hash(seed + 7) * pal.FacadeBodies.Length) %
                pal.FacadeBodies.Length];
            var rot = FrameRotation(u, w);
            var front = depth * 0.5f;

            // Body, plinth, cornice, parapet.
            batch.AddBox(body, P(origin, u, w, 0f, height * 0.5f, 0f),
                new Vector3(width, height, depth), rot, White);
            batch.AddBox(pal.Trim, P(origin, u, w, 0f, 0.55f, front + 0.06f),
                new Vector3(width + 0.15f, 1.1f, 0.18f), rot, Grime);
            batch.AddBox(pal.Trim, P(origin, u, w, 0f, height - 0.35f, front + 0.10f),
                new Vector3(width + 0.3f, 0.5f, 0.3f), rot, White);
            batch.AddBox(body, P(origin, u, w, 0f, height + 0.45f, front - 0.15f),
                new Vector3(width, 0.9f, 0.3f), rot, White);
            // Grime gradient at the street base (vertex colour + dark plinth).
            batch.AddQuadGradient(pal.GroundDark,
                P(origin, u, w, -width * 0.5f, 0f, front + 0.16f),
                P(origin, u, w, width * 0.5f, 0f, front + 0.16f),
                P(origin, u, w, width * 0.5f, 1.6f, front + 0.16f),
                P(origin, u, w, -width * 0.5f, 1.6f, front + 0.16f),
                new Color(0.25f, 0.24f, 0.23f), White);

            var groundFloor = profile.Facades != FacadePlacement.TowersFromGround &&
                              height > 9f;
            var firstFloorY = groundFloor ? 4.1f : 1.6f;
            var floors = Mathf.Max(1, Mathf.FloorToInt((height - firstFloorY - 0.8f) / 3.1f));
            var columns = Mathf.Max(2, Mathf.FloorToInt(width / 2.7f));
            var plan = EnvironmentDetailPolicy.FacadePlan(
                ctx.SeedBase + seed, floors, columns, profile.LitWindowRatio);

            for (var f = 0; f < floors; f++)
            {
                var y = firstFloorY + f * 3.1f;
                if (f > 0 && f % 3 == 0) // floor band line
                    batch.AddBox(pal.Trim, P(origin, u, w, 0f, y - 1.15f, front + 0.05f),
                        new Vector3(width + 0.12f, 0.22f, 0.14f), rot, White);
                for (var c = 0; c < columns; c++)
                {
                    var x = -width * 0.5f + (c + 0.5f) * (width / columns);
                    BuildWindow(ctx, batch, origin, u, w, x, y, front, plan[f, c], seed + f * 17 + c);
                }
            }

            if (groundFloor) BuildShopfront(ctx, batch, origin, u, w, width, front, seed);
            BuildRooftop(ctx, batch, origin, u, w, width, depth, height, seed);
        }

        private static void BuildWindow(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, Vector3 origin, Vector3 u, Vector3 w,
            float x, float y, float front,
            EnvironmentDetailPolicy.WindowCell cell, int seed)
        {
            var pal = ctx.Palette;
            const float winW = 1.25f, winH = 1.85f;
            // Recessed dark frame, then the pane slightly proud of it.
            Quad(batch, pal.DarkMetal, origin, u, w,
                x - winW * 0.5f - 0.09f, y - winH * 0.5f - 0.09f,
                x + winW * 0.5f + 0.09f, y + winH * 0.5f + 0.09f, front + 0.03f, White);
            var pane = cell.State switch
            {
                EnvironmentDetailPolicy.WindowState.LitWarm => pal.WindowWarm,
                EnvironmentDetailPolicy.WindowState.LitCool => pal.WindowCool,
                EnvironmentDetailPolicy.WindowState.LitTelevision => pal.WindowTv,
                EnvironmentDetailPolicy.WindowState.Shuttered => pal.Shutter,
                EnvironmentDetailPolicy.WindowState.Curtained => pal.Curtain,
                _ => pal.WindowDark
            };
            Quad(batch, pane, origin, u, w,
                x - winW * 0.5f, y - winH * 0.5f,
                x + winW * 0.5f, y + winH * 0.5f, front + 0.06f, White);
            // Centre mullion + sill.
            Quad(batch, pal.DarkMetal, origin, u, w,
                x - 0.035f, y - winH * 0.5f, x + 0.035f, y + winH * 0.5f,
                front + 0.08f, White);
            var rot = FrameRotation(u, w);
            batch.AddBox(pal.Trim, P(origin, u, w, x, y - winH * 0.5f - 0.14f, front + 0.10f),
                new Vector3(winW + 0.3f, 0.12f, 0.24f), rot, White);

            if (cell.State == EnvironmentDetailPolicy.WindowState.Shuttered)
            {
                // Louvre slats across the shutter.
                for (var s = 0; s < 3; s++)
                    Quad(batch, pal.DarkMetal, origin, u, w,
                        x - winW * 0.5f, y - 0.55f + s * 0.55f,
                        x + winW * 0.5f, y - 0.47f + s * 0.55f, front + 0.09f, White);
            }

            if (cell.HasBalcony)
            {
                var slabY = y - winH * 0.5f - 0.22f;
                batch.AddBox(pal.Concrete, P(origin, u, w, x, slabY, front + 0.55f),
                    new Vector3(2.0f, 0.14f, 1.1f), rot, White);
                // Railing: top rail + balusters + side rails.
                batch.AddBox(pal.DarkMetal, P(origin, u, w, x, slabY + 0.95f, front + 1.06f),
                    new Vector3(2.0f, 0.07f, 0.07f), rot, White);
                for (var bIdx = -3; bIdx <= 3; bIdx++)
                    batch.AddBox(pal.DarkMetal,
                        P(origin, u, w, x + bIdx * 0.28f, slabY + 0.5f, front + 1.06f),
                        new Vector3(0.045f, 0.9f, 0.045f), rot, White);
                for (var sSide = -1; sSide <= 1; sSide += 2)
                    batch.AddBox(pal.DarkMetal,
                        P(origin, u, w, x + sSide * 0.98f, slabY + 0.95f, front + 0.55f),
                        new Vector3(0.07f, 0.07f, 1.05f), rot, White);
                if (cell.HasPlant)
                {
                    batch.AddBox(pal.Planter, P(origin, u, w, x - 0.55f, slabY + 0.25f, front + 0.95f),
                        new Vector3(0.7f, 0.35f, 0.3f), rot, White);
                    batch.AddEllipsoid(pal.Hedge,
                        P(origin, u, w, x - 0.55f, slabY + 0.62f, front + 0.95f),
                        new Vector3(0.42f, 0.30f, 0.24f), 7, 4, White, 0.6f);
                }
                // Laundry line on some balconies: two cloth quads.
                if (ctx.Hash(seed + 41) < 0.30f)
                {
                    Quad(batch, pal.AwningB, origin, u, w,
                        x + 0.15f, slabY + 0.35f, x + 0.75f, slabY + 0.92f,
                        front + 1.02f, White);
                    Quad(batch, pal.AwningA, origin, u, w,
                        x + 0.78f, slabY + 0.42f, x + 1.0f, slabY + 0.92f,
                        front + 1.02f, White);
                }
            }

            if (cell.HasAcUnit)
            {
                var acX = x + winW * 0.5f + 0.55f;
                var acY = y - 0.55f;
                batch.AddBox(pal.AcUnit, P(origin, u, w, acX, acY, front + 0.28f),
                    new Vector3(0.85f, 0.62f, 0.5f), rot, White);
                // Fan disc + grille bars on the street face.
                batch.AddDisc(pal.DarkMetal, P(origin, u, w, acX, acY, front + 0.54f),
                    0.24f, w, 10, White, White);
                for (var g = -1; g <= 1; g++)
                    Quad(batch, pal.DarkMetal, origin, u, w,
                        acX - 0.38f, acY + g * 0.18f - 0.025f,
                        acX + 0.38f, acY + g * 0.18f + 0.025f, front + 0.545f, White);
            }
        }

        private static void BuildShopfront(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, Vector3 origin, Vector3 u, Vector3 w,
            float width, float front, int seed)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            var shopW = width * 0.82f;
            // Glowing glass band with mullions and a dark door.
            Quad(batch, pal.ShopGlass, origin, u, w,
                -shopW * 0.5f, 0.35f, shopW * 0.5f, 2.9f, front + 0.05f, White);
            for (var m = -2; m <= 2; m++)
                Quad(batch, pal.DarkMetal, origin, u, w,
                    m * shopW * 0.2f - 0.05f, 0.35f, m * shopW * 0.2f + 0.05f, 2.9f,
                    front + 0.08f, White);
            Quad(batch, pal.DarkMetal, origin, u, w,
                shopW * 0.28f, 0.1f, shopW * 0.28f + 1.0f, 2.55f, front + 0.09f, White);
            // Interior silhouettes: counter + shelves against the glass.
            batch.AddBox(pal.DarkMetal, P(origin, u, w, -shopW * 0.18f, 0.75f, front + 0.16f),
                new Vector3(shopW * 0.42f, 1.1f, 0.12f), rot, White);
            for (var s = 0; s < 2; s++)
                batch.AddBox(pal.CrateWood,
                    P(origin, u, w, -shopW * 0.34f, 1.75f + s * 0.55f, front + 0.14f),
                    new Vector3(shopW * 0.3f, 0.09f, 0.1f), rot, White);

            // Striped awning, angled down toward the street.
            var stripes = 7;
            for (var s = 0; s < stripes; s++)
            {
                var x0 = -shopW * 0.5f + s * (shopW / stripes);
                var x1 = x0 + shopW / stripes;
                batch.AddQuad(s % 2 == 0 ? pal.AwningA : pal.AwningB,
                    P(origin, u, w, x0, 2.45f, front + 1.55f),
                    P(origin, u, w, x1, 2.45f, front + 1.55f),
                    P(origin, u, w, x1, 3.15f, front + 0.05f),
                    P(origin, u, w, x0, 3.15f, front + 0.05f), White, true);
            }

            // Sign board + Arabic neon stroke name.
            batch.AddBox(pal.SignBoard, P(origin, u, w, 0f, 3.62f, front + 0.22f),
                new Vector3(shopW + 0.4f, 0.95f, 0.18f), rot, White);
            var name = ArabicSignageStrokes.ShopNames[
                Mathf.Abs(seed) % ArabicSignageStrokes.ShopNames.Length];
            DrawArabicSign(batch, pal.Neon(seed), name, origin, u, w,
                0f, 3.62f, front + 0.34f, shopW * 0.92f, 0.78f);
            // Warm spill pool on the pavement in front of the shop.
            batch.AddDisc(pal.GlowPool, P(origin, u, w, 0f, 0.06f, front + 2.6f),
                shopW * 0.42f, Vector3.up, 14,
                new Color(1f, 0.85f, 0.6f), new Color(0.2f, 0.15f, 0.1f));
        }

        /// <summary>Emits an Arabic name as neon tube segments (thin boxes)
        /// on a sign plane. Segment x is -0.5..0.5, y 0..1.</summary>
        public static void DrawArabicSign(EnvironmentMeshBatch batch, Material neon,
            string name, Vector3 origin, Vector3 u, Vector3 w,
            float centreX, float centreY, float z, float signWidth, float signHeight)
        {
            var segments = ArabicSignageStrokes.LayoutSegments(name);
            var tube = Mathf.Max(0.045f, signHeight * 0.07f);
            // Segment x is viewer-right; u runs along the street, so on
            // one road side it points at the viewer's left and the sign
            // mirrored. Negate by frame handedness (w = toward viewer).
            var sign = ArabicSignageStrokes.ViewerRightSign(u, w);
            foreach (var (a, b) in segments)
            {
                var pa = P(origin, u, w,
                    centreX + sign * a.x * signWidth, centreY + (a.y - 0.5f) * signHeight, z);
                var pb = P(origin, u, w,
                    centreX + sign * b.x * signWidth, centreY + (b.y - 0.5f) * signHeight, z);
                batch.AddBeam(neon, pa, pb, tube, White);
            }
        }

        private static void BuildRooftop(EnvironmentContext ctx,
            EnvironmentMeshBatch batch, Vector3 origin, Vector3 u, Vector3 w,
            float width, float depth, float height, int seed)
        {
            var pal = ctx.Palette;
            var rot = FrameRotation(u, w);
            var roofY = height + 0.05f;
            // Stair bulkhead hut on most roofs.
            if (ctx.Hash(seed + 51) < 0.75f)
                batch.AddBox(pal.Trim,
                    P(origin, u, w, -width * 0.28f, roofY + 1.1f, -depth * 0.18f),
                    new Vector3(2.6f, 2.2f, 2.4f), rot, White);
            // Water tank on legs with conical lid.
            if (ctx.Hash(seed + 52) < 0.62f)
            {
                var tx = width * 0.26f;
                var tz = -depth * 0.12f;
                for (var lx = -1; lx <= 1; lx += 2)
                for (var lz = -1; lz <= 1; lz += 2)
                    batch.AddBox(pal.DarkMetal,
                        P(origin, u, w, tx + lx * 0.75f, roofY + 0.5f, tz + lz * 0.75f),
                        new Vector3(0.12f, 1.0f, 0.12f), rot, White);
                batch.AddCylinder(pal.AcUnit,
                    P(origin, u, w, tx, roofY + 1.0f, tz),
                    P(origin, u, w, tx, roofY + 2.5f, tz), 1.05f, 10, White);
                batch.AddCone(pal.Trim, P(origin, u, w, tx, roofY + 2.5f, tz),
                    1.15f, 0.55f, 10, White);
            }
            // Antenna mast with crossbars.
            if (ctx.Hash(seed + 53) < 0.55f)
            {
                var ax = width * 0.05f;
                var baseP = P(origin, u, w, ax, roofY, -depth * 0.3f);
                var topP = baseP + Vector3.up * (3.2f + ctx.Hash(seed + 54) * 2.4f);
                batch.AddBeam(pal.DarkMetal, baseP, topP, 0.07f, White);
                for (var bar = 0; bar < 3; bar++)
                {
                    var y = roofY + 1.6f + bar * 1.1f;
                    var half = 0.85f - bar * 0.2f;
                    batch.AddBeam(pal.DarkMetal,
                        P(origin, u, w, ax - half, y, -depth * 0.3f),
                        P(origin, u, w, ax + half, y, -depth * 0.3f), 0.045f, White);
                }
                // Red aircraft-warning dot on taller masts.
                if (height > 26f)
                    batch.AddBox(pal.NeonPink, topP + Vector3.up * 0.12f,
                        new Vector3(0.18f, 0.18f, 0.18f), rot, White);
            }
            // Satellite dish aimed at the sky.
            if (ctx.Hash(seed + 55) < 0.45f)
            {
                var dishPos = P(origin, u, w, width * 0.38f, roofY + 0.85f, depth * 0.22f);
                batch.AddBeam(pal.DarkMetal,
                    P(origin, u, w, width * 0.38f, roofY, depth * 0.22f), dishPos, 0.08f, White);
                var aim = (w * 0.55f + Vector3.up * 0.85f).normalized;
                batch.AddDisc(pal.AcUnit, dishPos, 0.75f, aim, 12, White, White, true);
                batch.AddBeam(pal.DarkMetal, dishPos, dishPos + aim * 0.55f, 0.04f, White);
            }
            // Pigeon coop / pergola posts.
            if (ctx.Hash(seed + 56) < 0.35f)
            {
                var cx = -width * 0.05f;
                batch.AddBox(pal.CrateWood,
                    P(origin, u, w, cx, roofY + 0.8f, depth * 0.25f),
                    new Vector3(2.2f, 1.6f, 1.4f), rot, White);
                batch.AddBox(pal.AwningA,
                    P(origin, u, w, cx, roofY + 1.72f, depth * 0.25f),
                    new Vector3(2.5f, 0.12f, 1.7f), rot, White);
            }
        }
    }
}
