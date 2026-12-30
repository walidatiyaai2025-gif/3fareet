using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Traffic
{
    /// <summary>
    /// G95 sculpted ambient vehicles: lofted body (tapered nose/tail,
    /// rear haunch, tucked waist) + raked glass loft on its own
    /// submesh, full-width DRL/rear light bars, proper tire+rim
    /// wheels (dark tire, metal rim ring, slim spokes, no emissive
    /// star hub). Four unbranded Cairo archetypes — sedan, hatchback,
    /// fictional taxi sedan, SUV — one shared mesh per variant/LOD,
    /// seven submeshes in the hero material language. Forward is +Z,
    /// ground plane is y=0.
    ///
    /// Mobile triangle budgets per car: High 2600 / Medium 1900 /
    /// Low 850. MeshForVariant(variant) returns Medium (the pooled
    /// traffic + parked default); integrators can request High for
    /// near cars or Low for the parked merge via the LOD overloads.
    /// </summary>
    public static class TrafficVehicleMeshBuilder
    {
        public enum TrafficLod
        {
            High = 0,
            Medium = 1,
            Low = 2,
        }

        // G95: glass and rim get their own submeshes. Before, glass
        // shared the tire-dark slot and spokes shared an emissive
        // orange trim slot — the yellow star wheels.
        public const int SubmeshPaint = 0;
        public const int SubmeshDark = 1;
        public const int SubmeshGlass = 2;
        public const int SubmeshHeadlight = 3;
        public const int SubmeshTaillight = 4;
        public const int SubmeshTrim = 5;
        public const int SubmeshRim = 6;
        public const int SubmeshCount = 7;

        public static readonly int[] TriangleBudgets = { 2600, 1900, 1150 };

        private static readonly Mesh[,] VariantCache =
            new Mesh[CairoTrafficPolicy.VariantCount, 3];

        /// <summary>Medium-detail variant (pooled-traffic default).</summary>
        public static Mesh MeshForVariant(int variant) =>
            MeshForVariant(variant, TrafficLod.Medium);

        public static Mesh MeshForVariant(int variant, TrafficLod lod)
        {
            variant = Mathf.Clamp(variant, 0, CairoTrafficPolicy.VariantCount - 1);
            var cached = VariantCache[variant, (int)lod];
            if (cached != null) return cached;
            var builder = new Builder();
            BuildVariant(builder, variant, Matrix4x4.identity, lod);
            var mesh = builder.ToMesh($"AFAREET_TRAFFIC_VARIANT_{variant}_LOD{(int)lod}");
            VariantCache[variant, (int)lod] = mesh;
            return mesh;
        }

        /// <summary>Appends one vehicle, transformed, into a shared
        /// builder (parked merge). Defaults to Low: merged rows are
        /// background dressing.</summary>
        public static void AppendVariant(Builder builder, int variant, Matrix4x4 transform) =>
            AppendVariant(builder, variant, transform, TrafficLod.Low);

        public static void AppendVariant(
            Builder builder, int variant, Matrix4x4 transform, TrafficLod lod) =>
            BuildVariant(builder,
                Mathf.Clamp(variant, 0, CairoTrafficPolicy.VariantCount - 1),
                transform, lod);

        public static int TriangleCount(Mesh mesh)
        {
            var total = 0;
            for (var i = 0; i < mesh.subMeshCount; i++)
                total += (int)mesh.GetIndexCount(i) / 3;
            return total;
        }

        private static bool AtLeast(TrafficLod lod, TrafficLod level) => lod <= level;

        private static void BuildVariant(Builder b, int variant, Matrix4x4 m, TrafficLod lod)
        {
            // 0 sedan, 1 hatchback, 2 fictional taxi sedan, 3 SUV.
            var hatch = variant == 1;
            var taxi = variant == 2;
            var suv = variant == 3;
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);

            var width = suv ? 1.96f : hatch ? 1.80f : 1.84f;
            var length = suv ? 4.62f : hatch ? 3.95f : 4.48f;
            var beltline = suv ? .92f : .80f;
            var roofY = suv ? 1.74f : hatch ? 1.46f : 1.44f;
            var wheelRadius = suv ? .37f : .34f;
            var wheelZ = length * (suv ? .315f : .325f);
            var halfW = width * .5f;
            var halfL = length * .5f;

            // G95 sculpted loft (was two stacked frustums = blue slab
            // pickup): tapered tail and nose, wide rear haunch, tucked
            // waist, front fender swell, sloping hood/deck crowns.
            Section S(float zFrac, float hw, float bottom, float top,
                float topHw, float shoulder) => new Section(
                    zFrac * length, hw * halfW, bottom, top,
                    topHw * halfW, shoulder);
            var body = new[]
            {
                S(-.500f, .84f, .30f, beltline - .10f, .60f, beltline - .24f),
                S(-.460f, .95f, .22f, beltline - .02f, .70f, beltline - .16f),
                S(-.360f, 1.00f, .18f, beltline + .02f, .72f, beltline - .12f),
                S(-.200f, .96f, .17f, beltline - .01f, .70f, beltline - .13f),
                S( .000f, .95f, .17f, beltline - .02f, .69f, beltline - .14f),
                S( .180f, .96f, .17f, beltline - .01f, .69f, beltline - .13f),
                S( .325f, .99f, .18f, beltline + .01f, .70f, beltline - .12f),
                S( .420f, .94f, .20f, beltline - .10f, .64f, beltline - .20f),
                S( .500f, .79f, .29f, beltline - .25f, .49f, beltline - .33f),
            };
            b.Loft(m, SubmeshPaint, body);
            // Dark sill band grounds the body over the wheels.
            b.Box(m, SubmeshDark, new Vector3(0f, .22f, 0f),
                new Vector3(width * .97f, .16f, length * .90f));
            if (suv && mediumPlus)
                b.Box(m, SubmeshTrim, new Vector3(0f, .30f, halfL - .04f),
                    new Vector3(width * .58f, .15f, .08f)); // skid plate

            BuildGlasshouse(b, m, lod, width, length, beltline, roofY, hatch, suv);
            BuildSides(b, m, lod, width, length, beltline, wheelRadius, wheelZ, taxi, suv);
            BuildFascias(b, m, lod, width, length, beltline, hatch, suv);

            if (taxi)
            {
                // Fictional taxi: glowing roof sign, side band, checkers.
                var cabinZ = -.18f;
                b.Box(m, SubmeshDark, new Vector3(0f, roofY + .035f, cabinZ),
                    new Vector3(.50f, .05f, .24f));
                b.Box(m, SubmeshHeadlight, new Vector3(0f, roofY + .15f, cabinZ),
                    new Vector3(.62f, .19f, .30f));
                for (var side = -1; side <= 1; side += 2)
                {
                    b.Box(m, SubmeshTrim, new Vector3(side * halfW * .985f, .58f, 0f),
                        new Vector3(.03f, .15f, length * .84f));
                    if (mediumPlus)
                        for (var cell = 0; cell < 6; cell++)
                            b.Box(m, cell % 2 == 0 ? SubmeshDark : SubmeshTrim,
                                new Vector3(side * (halfW * .985f + .012f), .58f,
                                    Mathf.Lerp(-length * .38f, length * .38f, cell / 5f)),
                                new Vector3(.02f, .11f, length * .09f));
                }
            }
            if (hatch && mediumPlus)
                b.Box(m, SubmeshPaint, new Vector3(0f, roofY + .02f, -length * .40f),
                    new Vector3(width * .76f, .045f, .30f),
                    new Vector3(14f, 0f, 0f)); // hatch roof spoiler
            if (suv && mediumPlus)
                for (var side = -1; side <= 1; side += 2)
                    b.Box(m, SubmeshTrim, new Vector3(side * width * .33f, roofY + .045f, -.25f),
                        new Vector3(.05f, .045f, length * .52f)); // roof rails
        }

        private static void BuildGlasshouse(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline, float roofY, bool hatch, bool suv)
        {
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var cabinZ = hatch ? -.42f : suv ? -.28f : -.18f;
            var cabinLength = length * (hatch ? .54f : suv ? .60f : .47f);
            var halfW = width * .5f;
            var z0 = cabinZ - cabinLength * .5f;
            // Raked glass loft on its own submesh (tinted glass
            // material, no longer the tire-dark material): fast rear
            // glass, flat roof, long windshield slope.
            Section G(float t, float hw, float top, float topHw) => new Section(
                z0 + t * cabinLength, hw * halfW, beltline - .05f, top,
                topHw * halfW, Mathf.Min(beltline + .10f, top - .02f));
            b.Loft(m, SubmeshGlass, new[]
            {
                G(0f,   .78f, beltline + .20f, .58f),
                G(.18f, .85f, roofY - .17f,    .66f),
                G(.38f, .86f, roofY - .04f,    .68f),
                G(.58f, .85f, roofY - .03f,    .67f),
                G(.78f, .80f, roofY - .24f,    .62f),
                G(1f,   .68f, beltline + .07f, .52f),
            });
            // Painted roof cap following the glass crown.
            b.Frustum(m, SubmeshPaint,
                new Vector3(0f, roofY - .07f, cabinZ - cabinLength * .02f),
                new Vector2(width * .80f, cabinLength * .64f),
                new Vector3(0f, roofY + .01f, cabinZ - cabinLength * .04f),
                new Vector2(width * .71f, cabinLength * .55f));
            if (!mediumPlus) return;
            for (var side = -1; side <= 1; side += 2)
            {
                var x = side * width * .425f;
                b.Box(m, SubmeshTrim, new Vector3(x, beltline + .01f, cabinZ),
                    new Vector3(.025f, .035f, cabinLength * .92f));
                var pillars = suv ? 3 : 2;
                for (var pillar = 0; pillar < pillars; pillar++)
                {
                    var t = pillars == 1 ? .5f : pillar / (float)(pillars - 1);
                    b.Box(m, SubmeshPaint,
                        new Vector3(x, (beltline + roofY) * .5f,
                            cabinZ + Mathf.Lerp(cabinLength * .30f, -cabinLength * .32f, t)),
                        new Vector3(.03f, roofY - beltline - .06f, .07f));
                }
            }
            b.Box(m, SubmeshDark, new Vector3(0f, roofY - .10f, cabinZ + cabinLength * .30f),
                new Vector3(width * .68f, .05f, .06f));
            if (hatch)
                b.Box(m, SubmeshDark, new Vector3(.18f, beltline + .16f, -length * .465f),
                    new Vector3(.035f, .03f, .42f), new Vector3(38f, 0f, 24f));
        }

        private static void BuildSides(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline,
            float wheelRadius, float wheelZ, bool taxi, bool suv)
        {
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var halfW = width * .5f;
            for (var side = -1; side <= 1; side += 2)
            {
                // Bright shoulder crease + lower accent stripe.
                b.Box(m, SubmeshTrim, new Vector3(side * halfW * .975f, beltline - .13f, 0f),
                    new Vector3(.025f, .035f, length * .80f));
                if (!taxi)
                    b.Box(m, SubmeshTrim, new Vector3(side * halfW * .985f, .40f, 0f),
                        new Vector3(.025f, .045f, length * .78f));
                if (mediumPlus)
                {
                    foreach (var doorZ in new[] { length * .16f, -length * .14f })
                    {
                        b.Box(m, SubmeshDark, new Vector3(side * halfW * .975f, .55f, doorZ),
                            new Vector3(.02f, .48f, .025f));
                        b.Box(m, SubmeshTrim,
                            new Vector3(side * halfW * .98f, beltline - .20f, doorZ - .16f),
                            new Vector3(.03f, .035f, .19f));
                    }
                    b.Box(m, SubmeshHeadlight, new Vector3(side * halfW * .99f, .64f, length * .30f),
                        new Vector3(.025f, .05f, .15f)); // side repeater
                }
                // Mirror on a stalk with indicator strip.
                b.Box(m, SubmeshDark, new Vector3(side * (halfW + .02f), beltline + .16f, length * .17f),
                    new Vector3(.11f, .04f, .05f));
                b.Box(m, SubmeshPaint, new Vector3(side * (halfW + .055f), beltline + .21f, length * .17f),
                    new Vector3(.075f, .14f, .21f));
                if (mediumPlus)
                    b.Box(m, SubmeshHeadlight, new Vector3(side * (halfW + .095f), beltline + .18f, length * .17f),
                        new Vector3(.02f, .03f, .16f));
                // Wheels in arch wells, cladding lip on the SUV.
                for (var axle = -1; axle <= 1; axle += 2)
                {
                    var archCenter = new Vector3(side * halfW * .985f, wheelRadius, axle * wheelZ);
                    b.ArchDisc(m, archCenter, wheelRadius + .10f, side);
                    if (mediumPlus)
                        b.ArchRing(m, archCenter + new Vector3(side * .012f, 0f, 0f),
                            wheelRadius + .10f, wheelRadius + (suv ? .16f : .135f),
                            side, suv ? SubmeshDark : SubmeshPaint);
                    b.WheelPrism(m,
                        new Vector3(side * (halfW - .13f), wheelRadius, axle * wheelZ),
                        wheelRadius, .26f, side, lod);
                }
            }
        }

        private static void BuildFascias(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline, bool hatch, bool suv)
        {
            var high = lod == TrafficLod.High;
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var halfL = length * .5f;
            // Tucked bumpers (narrower than the haunches).
            b.Box(m, SubmeshDark, new Vector3(0f, .36f, halfL - .03f),
                new Vector3(width * .90f, .32f, .14f));
            b.Box(m, SubmeshDark, new Vector3(0f, .36f, -halfL + .03f),
                new Vector3(width * .92f, .32f, .14f));
            // Grille with bright slats.
            b.Box(m, SubmeshDark, new Vector3(0f, beltline - .22f, halfL - .02f),
                new Vector3(width * .44f, .20f, .07f));
            if (mediumPlus)
                for (var slat = 0; slat < (high ? 3 : 2); slat++)
                    b.Box(m, SubmeshTrim,
                        new Vector3(0f, beltline - .28f + slat * .07f, halfL + .02f),
                        new Vector3(width * .40f, .025f, .03f));
            // Full-width DRL light bar + projector lamps below it.
            b.Box(m, SubmeshHeadlight, new Vector3(0f, beltline - .13f, halfL - .015f),
                new Vector3(width * .76f, .045f, .05f));
            // Full-width rear light bar.
            b.Box(m, SubmeshTaillight, new Vector3(0f, beltline - .11f, -halfL + .015f),
                new Vector3(width * .78f, .06f, .05f));
            // Plates (blank, unbranded).
            b.Box(m, SubmeshTrim, new Vector3(0f, .40f, halfL + .045f),
                new Vector3(.50f, .14f, .03f));
            b.Box(m, SubmeshTrim, new Vector3(0f, beltline - .27f, -halfL - .01f),
                new Vector3(.52f, .15f, .04f));
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(m, SubmeshDark, new Vector3(side * width * .335f, beltline - .20f, halfL - .03f),
                    new Vector3(.48f, .17f, .09f));
                b.Box(m, SubmeshHeadlight, new Vector3(side * width * .335f, beltline - .20f, halfL + .005f),
                    new Vector3(.44f, .13f, .06f));
                if (mediumPlus)
                    b.Box(m, SubmeshHeadlight, new Vector3(side * width * .36f, .30f, halfL + .03f),
                        new Vector3(.20f, .09f, .05f)); // fog lamp
                if (high)
                    for (var cell = 0; cell < 3; cell++)
                        b.Box(m, SubmeshTaillight,
                            new Vector3(side * width * (.24f + cell * .095f),
                                beltline - .22f, -halfL - .005f),
                            new Vector3(.16f, .12f, .06f));
                if (mediumPlus)
                    b.Box(m, SubmeshTaillight, new Vector3(side * width * .38f, .32f, -halfL - .035f),
                        new Vector3(.24f, .05f, .04f)); // reflector
            }
            var tips = suv && mediumPlus ? 2 : 1;
            for (var tip = 0; tip < tips; tip++)
            {
                var x = tips == 1 ? -width * .32f : (tip == 0 ? -width * .32f : width * .32f);
                b.Box(m, SubmeshTrim, new Vector3(x, .19f, -halfL - .03f),
                    new Vector3(.13f, .09f, .10f));
                b.Box(m, SubmeshDark, new Vector3(x, .19f, -halfL - .085f),
                    new Vector3(.09f, .055f, .02f));
            }
            _ = hatch;
        }

        /// <summary>One loft station: z, half-widths, sill/shoulder/
        /// crown heights.</summary>
        public struct Section
        {
            public float Z, HalfWidth, Bottom, Top, TopHalfWidth, Shoulder;
            public Section(float z, float halfWidth, float bottom, float top,
                float topHalfWidth, float shoulder)
            {
                Z = z; HalfWidth = halfWidth; Bottom = bottom;
                Top = top; TopHalfWidth = topHalfWidth; Shoulder = shoulder;
            }
        }

        /// <summary>Accumulates transformed boxes/frustums/wheel prisms
        /// into submeshes with explicit normals, AO vertex colours and
        /// planar UVs.</summary>
        public sealed class Builder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
            private readonly List<Color> colors = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int>[] triangles = new List<int>[SubmeshCount];

            public Builder()
            {
                for (var i = 0; i < SubmeshCount; i++) triangles[i] = new List<int>();
            }

            public int TriangleCount
            {
                get
                {
                    var total = 0;
                    foreach (var list in triangles) total += list.Count / 3;
                    return total;
                }
            }

            private int AddVertex(Matrix4x4 parent, Vector3 local, Vector3 localNormal)
            {
                vertices.Add(parent.MultiplyPoint3x4(local));
                normals.Add(parent.MultiplyVector(localNormal).normalized);
                // Baked AO from local height: sills/underbody darken.
                var ao = Mathf.Lerp(.5f, 1f, Mathf.Clamp01((local.y - .12f) / .6f));
                colors.Add(new Color(ao, ao, ao));
                uvs.Add(new Vector2(local.x * .22f + .5f, local.z * .11f + .5f));
                return vertices.Count - 1;
            }

            private void Quad(Matrix4x4 parent, int submesh, Vector3 normal,
                Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var start = vertices.Count;
                AddVertex(parent, a, normal);
                AddVertex(parent, b, normal);
                AddVertex(parent, c, normal);
                AddVertex(parent, d, normal);
                var tris = triangles[submesh];
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            public void Box(Matrix4x4 parent, int submesh, Vector3 center, Vector3 size) =>
                Box(parent, submesh, center, size, Vector3.zero);

            public void Box(Matrix4x4 parent, int submesh, Vector3 center,
                Vector3 size, Vector3 eulerDegrees)
            {
                var rotation = Quaternion.Euler(eulerDegrees);
                var h = size * .5f;
                // Six faces, outward normals, CCW seen from outside.
                Face(parent, submesh, center, rotation, new Vector3(0, 0, 1),
                    new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z),
                    new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z));
                Face(parent, submesh, center, rotation, new Vector3(0, 0, -1),
                    new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                    new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z));
                Face(parent, submesh, center, rotation, new Vector3(1, 0, 0),
                    new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z));
                Face(parent, submesh, center, rotation, new Vector3(-1, 0, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, h.z),
                    new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z));
                Face(parent, submesh, center, rotation, new Vector3(0, 1, 0),
                    new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z));
                Face(parent, submesh, center, rotation, new Vector3(0, -1, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z));
            }

            private void Face(Matrix4x4 parent, int submesh, Vector3 center,
                Quaternion rotation, Vector3 normal,
                Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Quad(parent, submesh, rotation * normal,
                    center + rotation * a, center + rotation * b,
                    center + rotation * c, center + rotation * d);
            }

            /// <summary>Box tapered between a bottom and a top rectangle
            /// (sizes are X/Z extents). Sloped faces carry true normals.</summary>
            public void Frustum(Matrix4x4 parent, int submesh,
                Vector3 bottomCenter, Vector2 bottomSize, Vector3 topCenter, Vector2 topSize)
            {
                var b = Corners(bottomCenter, bottomSize);
                var t = Corners(topCenter, topSize);
                // Corners order: (+x,+z), (-x,+z), (-x,-z), (+x,-z).
                SlopedQuad(parent, submesh, b[1], b[0], t[0], t[1]); // front
                SlopedQuad(parent, submesh, b[3], b[2], t[2], t[3]); // rear
                SlopedQuad(parent, submesh, b[0], b[3], t[3], t[0]); // right
                SlopedQuad(parent, submesh, b[2], b[1], t[1], t[2]); // left
                SlopedQuad(parent, submesh, t[1], t[0], t[3], t[2]); // top
                SlopedQuad(parent, submesh, b[2], b[3], b[0], b[1]); // bottom
            }

            private void SlopedQuad(Matrix4x4 parent, int submesh,
                Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                Quad(parent, submesh, normal, a, b, c, d);
            }

            private static Vector3[] Corners(Vector3 center, Vector2 size)
            {
                var hx = size.x * .5f;
                var hz = size.y * .5f;
                return new[]
                {
                    center + new Vector3(hx, 0f, hz), center + new Vector3(-hx, 0f, hz),
                    center + new Vector3(-hx, 0f, -hz), center + new Vector3(hx, 0f, -hz),
                };
            }

            /// <summary>Upper-arc dark disc in the YZ plane: the wheel-arch
            /// well. Never dips below the ground plane.</summary>
            public void ArchDisc(Matrix4x4 parent, Vector3 center, float radius, int facing)
            {
                const int sides = 14;
                var normal = new Vector3(facing, 0f, 0f);
                var start = AddVertex(parent, center, normal);
                for (var i = 0; i <= sides; i++)
                {
                    var a = Mathf.Lerp(-20f, 200f, i / (float)sides) * Mathf.Deg2Rad;
                    AddVertex(parent, center +
                        new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius), normal);
                }
                var tris = triangles[SubmeshDark];
                for (var i = 0; i < sides; i++)
                {
                    if (facing > 0) { tris.Add(start); tris.Add(start + i + 2); tris.Add(start + i + 1); }
                    else { tris.Add(start); tris.Add(start + i + 1); tris.Add(start + i + 2); }
                }
            }

            /// <summary>Upper-arc annulus in the YZ plane (arch lip /
            /// SUV cladding).</summary>
            public void ArchRing(Matrix4x4 parent, Vector3 center,
                float inner, float outer, int facing, int submesh)
            {
                const int sides = 14;
                var normal = new Vector3(facing, 0f, 0f);
                var start = vertices.Count;
                for (var i = 0; i <= sides; i++)
                {
                    var a = Mathf.Lerp(-20f, 200f, i / (float)sides) * Mathf.Deg2Rad;
                    var dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    AddVertex(parent, center + dir * inner, normal);
                    AddVertex(parent, center + dir * outer, normal);
                }
                var tris = triangles[submesh];
                for (var i = 0; i < sides; i++)
                {
                    var i0 = start + i * 2; var o0 = i0 + 1;
                    var i1 = start + (i + 1) * 2; var o1 = i1 + 1;
                    if (facing > 0) { tris.Add(i0); tris.Add(o1); tris.Add(o0); tris.Add(i0); tris.Add(i1); tris.Add(o1); }
                    else { tris.Add(i0); tris.Add(o0); tris.Add(o1); tris.Add(i0); tris.Add(o1); tris.Add(i1); }
                }
            }

            /// <summary>Proper wheel: dark tire carcass, metal rim
            /// ring + brake disc behind five slim spokes and a small
            /// hub (Medium+); Low keeps rim ring + disc so it still
            /// reads as a wheel. Spokes are rim metal, never emissive.</summary>
            public void WheelPrism(Matrix4x4 parent, Vector3 center,
                float radius, float width, int side) =>
                WheelPrism(parent, center, radius, width, side, TrafficLod.Medium);

            public void WheelPrism(Matrix4x4 parent, Vector3 center,
                float radius, float width, int side, TrafficLod lod)
            {
                var sides = lod == TrafficLod.High ? 20
                    : lod == TrafficLod.Medium ? 16 : 12;
                var half = width * .5f;
                for (var i = 0; i < sides; i++)
                {
                    var a0 = i / (float)sides * Mathf.PI * 2f;
                    var a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    var p0 = new Vector3(0f, Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius);
                    var p1 = new Vector3(0f, Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius);
                    var normal = (p0 + p1).normalized;
                    Quad(parent, SubmeshDark, normal,
                        center + p0 + new Vector3(-half, 0, 0),
                        center + p0 + new Vector3(half, 0, 0),
                        center + p1 + new Vector3(half, 0, 0),
                        center + p1 + new Vector3(-half, 0, 0));
                }
                var faceX = side * half;
                CapDisc(parent, SubmeshDark,
                    center + new Vector3(faceX, 0f, 0f), radius, side, sides);
                // Brake disc + rim ring sit proud of the tire face.
                CapDisc(parent, SubmeshTrim,
                    center + new Vector3(faceX + side * .008f, 0f, 0f),
                    radius * .52f, side, sides);
                FullRing(parent, SubmeshRim,
                    center + new Vector3(faceX + side * .016f, 0f, 0f),
                    radius * .54f, radius * .68f, side, sides);
                if (lod != TrafficLod.Low)
                    for (var spoke = 0; spoke < 5; spoke++)
                    {
                        var angle = spoke * 72f + 18f;
                        var rad = angle * Mathf.Deg2Rad;
                        var spokeCenter = center + new Vector3(
                            faceX + side * .024f,
                            Mathf.Cos(rad) * radius * .30f,
                            Mathf.Sin(rad) * radius * .30f);
                        Box(parent, SubmeshRim, spokeCenter,
                            new Vector3(.03f, radius * .56f, radius * .17f),
                            new Vector3(angle, 0f, 0f));
                    }
                CapDisc(parent, SubmeshRim,
                    center + new Vector3(faceX + side * .040f, 0f, 0f),
                    radius * .17f, side, 10);
            }

            /// <summary>Full annulus in the YZ plane (rim ring).</summary>
            public void FullRing(Matrix4x4 parent, int submesh, Vector3 center,
                float inner, float outer, int facing, int sides)
            {
                var normal = new Vector3(facing, 0f, 0f);
                var start = vertices.Count;
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    var dir = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                    AddVertex(parent, center + dir * inner, normal);
                    AddVertex(parent, center + dir * outer, normal);
                }
                var tris = triangles[submesh];
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    var i0 = start + i * 2; var o0 = i0 + 1;
                    var i1 = start + next * 2; var o1 = i1 + 1;
                    if (facing > 0) { tris.Add(i0); tris.Add(o1); tris.Add(o0); tris.Add(i0); tris.Add(i1); tris.Add(o1); }
                    else { tris.Add(i0); tris.Add(o0); tris.Add(o1); tris.Add(i0); tris.Add(o1); tris.Add(i1); }
                }
            }

            private void CapDisc(Matrix4x4 parent, int submesh, Vector3 center,
                float radius, int facing, int sides)
            {
                var normal = new Vector3(facing, 0f, 0f);
                var start = AddVertex(parent, center, normal);
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    AddVertex(parent, center +
                        new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius), normal);
                }
                var tris = triangles[submesh];
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    if (facing > 0) { tris.Add(start); tris.Add(start + 1 + next); tris.Add(start + 1 + i); }
                    else { tris.Add(start); tris.Add(start + 1 + i); tris.Add(start + 1 + next); }
                }
            }

            /// <summary>Lofted body/glass through sculpted sections
            /// (rear to front). Profile: crown, shoulder, sill and
            /// underbody points give taper + haunches instead of a
            /// slab frustum; normals are true per-face.</summary>
            public void Loft(Matrix4x4 parent, int submesh, Section[] sections)
            {
                var rings = new Vector3[sections.Length][];
                for (var i = 0; i < sections.Length; i++)
                {
                    var s = sections[i];
                    rings[i] = new[]
                    {
                        new Vector3(0f, s.Bottom, s.Z),
                        new Vector3(s.HalfWidth * .78f, s.Bottom, s.Z),
                        new Vector3(s.HalfWidth, s.Bottom + .14f, s.Z),
                        new Vector3(s.HalfWidth * .99f, s.Shoulder, s.Z),
                        new Vector3(s.TopHalfWidth, s.Top, s.Z),
                        new Vector3(0f, s.Top + .015f, s.Z),
                        new Vector3(-s.TopHalfWidth, s.Top, s.Z),
                        new Vector3(-s.HalfWidth * .99f, s.Shoulder, s.Z),
                        new Vector3(-s.HalfWidth, s.Bottom + .14f, s.Z),
                        new Vector3(-s.HalfWidth * .78f, s.Bottom, s.Z),
                    };
                }
                for (var i = 0; i < rings.Length - 1; i++)
                    for (var j = 0; j < rings[i].Length; j++)
                    {
                        var next = (j + 1) % rings[i].Length;
                        SlopedQuad(parent, submesh,
                            rings[i][j], rings[i][next],
                            rings[i + 1][next], rings[i + 1][j]);
                    }
                CapLoft(parent, submesh, rings[0], -1f);
                CapLoft(parent, submesh, rings[rings.Length - 1], 1f);
            }

            private void CapLoft(Matrix4x4 parent, int submesh,
                Vector3[] ring, float facing)
            {
                var center = Vector3.zero;
                foreach (var point in ring) center += point;
                center /= ring.Length;
                var normal = new Vector3(0f, 0f, facing);
                var start = AddVertex(parent, center, normal);
                foreach (var point in ring) AddVertex(parent, point, normal);
                var tris = triangles[submesh];
                for (var i = 0; i < ring.Length; i++)
                {
                    var next = (i + 1) % ring.Length;
                    if (facing > 0f)
                    { tris.Add(start); tris.Add(start + 1 + i); tris.Add(start + 1 + next); }
                    else
                    { tris.Add(start); tris.Add(start + 1 + next); tris.Add(start + 1 + i); }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = SubmeshCount;
                for (var i = 0; i < SubmeshCount; i++)
                    mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
