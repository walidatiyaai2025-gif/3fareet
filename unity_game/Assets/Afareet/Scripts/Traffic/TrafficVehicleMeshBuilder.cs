using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Traffic
{
    /// <summary>
    /// Original procedural ambient-vehicle geometry v2 (AAA uplift):
    /// four unbranded Cairo street archetypes — sedan, hatchback,
    /// fictional taxi sedan, SUV — merged into one mesh per variant/LOD
    /// with five submeshes (paint / dark glass+tires / headlights /
    /// taillights / trim), so a pooled car costs five draw calls.
    /// Sculpted frustum body with sloped nose, shoulder crease, door
    /// shut-lines and handles, raked glasshouse with pillars, slatted
    /// grille, projector-style lamps, segmented tail lamps, spoked
    /// wheels in arch wells, mirrors, exhaust and plate. Vertex colours
    /// carry a baked AO gradient; UVs are planar for a future decal
    /// shader. Forward is +Z, ground plane is y=0.
    ///
    /// Mobile triangle budgets per car: High 2600 / Medium 1800 /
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

        public const int SubmeshPaint = 0;
        public const int SubmeshDark = 1;
        public const int SubmeshHeadlight = 2;
        public const int SubmeshTaillight = 3;
        public const int SubmeshTrim = 4;
        public const int SubmeshCount = 5;

        public static readonly int[] TriangleBudgets = { 2600, 1800, 850 };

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
            var high = lod == TrafficLod.High;
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);

            var width = suv ? 1.96f : hatch ? 1.80f : 1.84f;
            var length = suv ? 4.62f : hatch ? 3.95f : 4.48f;
            var beltline = suv ? .92f : .80f;
            var roofY = suv ? 1.74f : hatch ? 1.46f : 1.44f;
            var wheelRadius = suv ? .37f : .34f;
            var wheelZ = length * (suv ? .315f : .325f);
            var halfW = width * .5f;
            var halfL = length * .5f;

            // Lower body: wide at the sills, tucked at the shoulder,
            // with a sloped nose deck and a short rear deck.
            b.Frustum(m, SubmeshPaint,
                new Vector3(0f, .20f, 0f), new Vector2(width * .98f, length * .99f),
                new Vector3(0f, beltline - .06f, -.03f), new Vector2(width * .92f, length * .96f));
            b.Frustum(m, SubmeshPaint,
                new Vector3(0f, beltline - .08f, length * .26f),
                new Vector2(width * .90f, length * .44f),
                new Vector3(0f, beltline + .05f, length * .17f),
                new Vector2(width * .84f, length * .32f));
            if (!hatch)
                b.Frustum(m, SubmeshPaint,
                    new Vector3(0f, beltline - .04f, -length * .38f),
                    new Vector2(width * .90f, length * .24f),
                    new Vector3(0f, beltline + .06f, -length * .36f),
                    new Vector2(width * .84f, length * .20f));
            // Dark sill band grounds the body over the wheels.
            b.Box(m, SubmeshDark, new Vector3(0f, .23f, 0f),
                new Vector3(width * .995f, .17f, length * .93f));
            if (suv && mediumPlus)
                b.Box(m, SubmeshTrim, new Vector3(0f, .30f, halfL - .02f),
                    new Vector3(width * .62f, .16f, .08f)); // skid plate

            BuildGlasshouse(b, m, lod, width, length, beltline, roofY, hatch, suv);
            BuildSides(b, m, lod, width, length, beltline, wheelRadius, wheelZ, taxi, suv);
            BuildFascias(b, m, lod, width, length, beltline, hatch, suv);

            if (taxi)
            {
                // Fictional taxi: roof sign, side band, checker hint.
                var cabinZ = -.18f;
                b.Box(m, SubmeshDark, new Vector3(0f, roofY + .035f, cabinZ),
                    new Vector3(.50f, .05f, .24f));
                b.Box(m, SubmeshTrim, new Vector3(0f, roofY + .15f, cabinZ),
                    new Vector3(.62f, .19f, .30f));
                for (var side = -1; side <= 1; side += 2)
                {
                    b.Box(m, SubmeshTrim, new Vector3(side * halfW * .995f, .58f, 0f),
                        new Vector3(.03f, .15f, length * .84f));
                    if (mediumPlus)
                        for (var cell = 0; cell < 8; cell++)
                            b.Box(m, cell % 2 == 0 ? SubmeshDark : SubmeshTrim,
                                new Vector3(side * (halfW * .995f + .012f), .58f,
                                    Mathf.Lerp(-length * .38f, length * .38f, cell / 7f)),
                                new Vector3(.02f, .11f, length * .07f));
                }
            }
            if (hatch && mediumPlus)
                b.Box(m, SubmeshPaint, new Vector3(0f, roofY + .02f, -length * .40f),
                    new Vector3(width * .78f, .045f, .30f),
                    new Vector3(14f, 0f, 0f)); // hatch roof spoiler
            if (suv && mediumPlus)
                for (var side = -1; side <= 1; side += 2)
                    b.Box(m, SubmeshTrim, new Vector3(side * width * .34f, roofY + .045f, -.25f),
                        new Vector3(.05f, .045f, length * .52f)); // roof rails
            _ = high;
        }

        private static void BuildGlasshouse(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline, float roofY, bool hatch, bool suv)
        {
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var cabinZ = hatch ? -.42f : suv ? -.28f : -.18f;
            var cabinLength = length * (hatch ? .54f : suv ? .60f : .47f);
            var glassBase = beltline - .02f;
            // Raked glasshouse frustum + painted roof cap.
            b.Frustum(m, SubmeshDark,
                new Vector3(0f, glassBase, cabinZ),
                new Vector2(width * .86f, cabinLength),
                new Vector3(0f, roofY - .04f, cabinZ - (hatch ? .03f : suv ? .06f : .11f)),
                new Vector2(width * (suv ? .80f : .73f),
                    cabinLength * (hatch ? .68f : suv ? .82f : .60f)));
            b.Box(m, SubmeshPaint,
                new Vector3(0f, roofY, cabinZ - (hatch ? .03f : suv ? .06f : .11f)),
                new Vector3(width * (suv ? .83f : .76f), .07f,
                    cabinLength * (hatch ? .72f : suv ? .86f : .64f)));
            if (!mediumPlus) return;
            // Pillars + bright beltline surround split the glass band
            // into readable windows.
            for (var side = -1; side <= 1; side += 2)
            {
                var x = side * width * .425f;
                b.Box(m, SubmeshTrim, new Vector3(x, glassBase + .03f, cabinZ),
                    new Vector3(.025f, .035f, cabinLength * .92f));
                var pillars = suv ? 3 : 2;
                for (var pillar = 0; pillar < pillars; pillar++)
                {
                    var t = pillars == 1 ? .5f : pillar / (float)(pillars - 1);
                    b.Box(m, SubmeshPaint,
                        new Vector3(x, (glassBase + roofY) * .5f,
                            cabinZ + Mathf.Lerp(cabinLength * .30f, -cabinLength * .32f, t)),
                        new Vector3(.03f, roofY - glassBase - .06f, .07f));
                }
            }
            // Windshield header + rear wiper hint on the hatch.
            b.Box(m, SubmeshDark, new Vector3(0f, roofY - .10f, cabinZ + cabinLength * .30f),
                new Vector3(width * .70f, .05f, .06f));
            if (hatch)
                b.Box(m, SubmeshDark, new Vector3(.18f, beltline + .16f, -length * .465f),
                    new Vector3(.035f, .03f, .42f), new Vector3(38f, 0f, 24f));
        }

        private static void BuildSides(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline,
            float wheelRadius, float wheelZ, bool taxi, bool suv)
        {
            var high = lod == TrafficLod.High;
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var halfW = width * .5f;
            for (var side = -1; side <= 1; side += 2)
            {
                // Shoulder crease + rubbing strip.
                b.Box(m, SubmeshTrim, new Vector3(side * halfW * .965f, beltline - .14f, 0f),
                    new Vector3(.025f, .035f, length * .82f));
                if (mediumPlus && !taxi)
                    b.Box(m, SubmeshDark, new Vector3(side * halfW * .99f, .55f, 0f),
                        new Vector3(.03f, .07f, length * .80f));
                if (mediumPlus)
                {
                    // Door shut-lines + handles (front and rear doors).
                    foreach (var doorZ in new[] { length * .16f, -length * .14f })
                    {
                        b.Box(m, SubmeshDark, new Vector3(side * halfW * .975f, .55f, doorZ),
                            new Vector3(.02f, .48f, .025f));
                        b.Box(m, SubmeshTrim,
                            new Vector3(side * halfW * .98f, beltline - .20f, doorZ - .16f),
                            new Vector3(.03f, .035f, .19f));
                    }
                    // Side repeater.
                    b.Box(m, SubmeshTrim, new Vector3(side * halfW * .99f, .64f, length * .30f),
                        new Vector3(.025f, .05f, .15f));
                }
                // Mirror on a stalk with indicator strip.
                b.Box(m, SubmeshDark, new Vector3(side * (halfW + .02f), beltline + .16f, length * .17f),
                    new Vector3(.11f, .04f, .05f));
                b.Box(m, SubmeshPaint, new Vector3(side * (halfW + .055f), beltline + .21f, length * .17f),
                    new Vector3(.075f, .14f, .21f));
                if (mediumPlus)
                    b.Box(m, SubmeshTrim, new Vector3(side * (halfW + .095f), beltline + .18f, length * .17f),
                        new Vector3(.02f, .03f, .16f));
                // Wheels in arch wells, with cladding lip on the SUV.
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
                _ = high;
            }
        }

        private static void BuildFascias(
            Builder b, Matrix4x4 m, TrafficLod lod,
            float width, float length, float beltline, bool hatch, bool suv)
        {
            var high = lod == TrafficLod.High;
            var mediumPlus = AtLeast(lod, TrafficLod.Medium);
            var halfL = length * .5f;
            // Bumpers.
            b.Box(m, SubmeshDark, new Vector3(0f, .38f, halfL - .01f),
                new Vector3(width * .99f, .34f, .14f));
            b.Box(m, SubmeshDark, new Vector3(0f, .38f, -halfL + .01f),
                new Vector3(width * .99f, .34f, .14f));
            // Grille with bright slats.
            b.Box(m, SubmeshDark, new Vector3(0f, beltline - .18f, halfL + .005f),
                new Vector3(width * .46f, .22f, .07f));
            if (mediumPlus)
                for (var slat = 0; slat < (high ? 3 : 2); slat++)
                    b.Box(m, SubmeshTrim,
                        new Vector3(0f, beltline - .24f + slat * .07f, halfL + .045f),
                        new Vector3(width * .42f, .025f, .03f));
            // Plates (blank, unbranded).
            b.Box(m, SubmeshTrim, new Vector3(0f, .42f, halfL + .065f),
                new Vector3(.50f, .14f, .03f));
            b.Box(m, SubmeshTrim, new Vector3(0f, beltline - .26f, -halfL - .02f),
                new Vector3(.52f, .15f, .04f));
            for (var side = -1; side <= 1; side += 2)
            {
                // Headlight housing + lens + DRL strip.
                b.Box(m, SubmeshDark, new Vector3(side * width * .335f, beltline - .13f, halfL - .01f),
                    new Vector3(.50f, .20f, .09f));
                b.Box(m, SubmeshHeadlight, new Vector3(side * width * .335f, beltline - .13f, halfL + .025f),
                    new Vector3(.46f, .16f, .06f));
                if (mediumPlus)
                {
                    b.Box(m, SubmeshTrim, new Vector3(side * width * .335f, beltline - .015f, halfL + .02f),
                        new Vector3(.46f, .035f, .05f));
                    // Fog lamp in the bumper corner.
                    b.Box(m, SubmeshHeadlight, new Vector3(side * width * .36f, .32f, halfL + .045f),
                        new Vector3(.20f, .09f, .05f));
                }
                // Taillight: segmented at High, single bar otherwise,
                // plus a bumper reflector.
                if (high)
                    for (var cell = 0; cell < 3; cell++)
                        b.Box(m, SubmeshTaillight,
                            new Vector3(side * width * (.24f + cell * .095f),
                                beltline - .10f, -halfL - .015f),
                            new Vector3(.16f, .15f, .06f));
                else
                    b.Box(m, SubmeshTaillight,
                        new Vector3(side * width * .335f, beltline - .10f, -halfL - .015f),
                        new Vector3(.48f, .15f, .06f));
                if (mediumPlus)
                    b.Box(m, SubmeshTaillight, new Vector3(side * width * .38f, .34f, -halfL - .045f),
                        new Vector3(.24f, .05f, .04f));
            }
            // Exhaust tip(s).
            var tips = suv && mediumPlus ? 2 : 1;
            for (var tip = 0; tip < tips; tip++)
            {
                var x = tips == 1 ? -width * .32f : (tip == 0 ? -width * .32f : width * .32f);
                b.Box(m, SubmeshTrim, new Vector3(x, .20f, -halfL - .03f),
                    new Vector3(.13f, .09f, .10f));
                b.Box(m, SubmeshDark, new Vector3(x, .20f, -halfL - .085f),
                    new Vector3(.09f, .055f, .02f));
            }
            _ = hatch;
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

            /// <summary>Wheel prism, axle along local X, capped outer face,
            /// trim hub and (Medium+) five spoke boxes so it reads as a
            /// wheel from the side instead of a hollow ring.</summary>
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
                CapDisc(parent, SubmeshDark,
                    center + new Vector3(side * half, 0f, 0f), radius, side, sides);
                CapDisc(parent, SubmeshTrim,
                    center + new Vector3(side * (half + .012f), 0f, 0f),
                    radius * .58f, side, sides);
                if (lod == TrafficLod.Low) return;
                // Spokes over the trim disc, dark gaps between them.
                for (var spoke = 0; spoke < 5; spoke++)
                {
                    var angle = spoke * 72f;
                    var rad = angle * Mathf.Deg2Rad;
                    var spokeCenter = center + new Vector3(
                        side * (half + .02f),
                        Mathf.Cos(rad) * radius * .34f,
                        Mathf.Sin(rad) * radius * .34f);
                    Box(parent, SubmeshTrim, spokeCenter,
                        new Vector3(.035f, radius * .92f, radius * .30f),
                        new Vector3(angle, 0f, 0f));
                }
                CapDisc(parent, SubmeshDark,
                    center + new Vector3(side * (half + .042f), 0f, 0f),
                    radius * .16f, side, 10);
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
