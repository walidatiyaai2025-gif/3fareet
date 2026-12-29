using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Traffic
{
    /// <summary>
    /// Original procedural ambient-vehicle geometry (U3D-TRF-001/002): four
    /// unbranded Cairo street archetypes merged into one mesh per variant with
    /// five submeshes (paint / dark glass+tires / headlights / taillights /
    /// trim), so a pooled car costs five draw calls and parked cars can be
    /// merged across the whole street. Forward is +Z, ground plane is y=0.
    /// </summary>
    public static class TrafficVehicleMeshBuilder
    {
        public const int SubmeshPaint = 0;
        public const int SubmeshDark = 1;
        public const int SubmeshHeadlight = 2;
        public const int SubmeshTaillight = 3;
        public const int SubmeshTrim = 4;
        public const int SubmeshCount = 5;

        private static readonly Mesh[] VariantCache = new Mesh[CairoTrafficPolicy.VariantCount];

        public static Mesh MeshForVariant(int variant)
        {
            variant = Mathf.Clamp(variant, 0, CairoTrafficPolicy.VariantCount - 1);
            if (VariantCache[variant] != null) return VariantCache[variant];
            var builder = new Builder();
            BuildVariant(builder, variant, Matrix4x4.identity);
            VariantCache[variant] = builder.ToMesh($"AFAREET_TRAFFIC_VARIANT_{variant}");
            return VariantCache[variant];
        }

        /// <summary>Appends one vehicle, transformed, into a shared builder (parked merge).</summary>
        public static void AppendVariant(Builder builder, int variant, Matrix4x4 transform) =>
            BuildVariant(builder, Mathf.Clamp(variant, 0, CairoTrafficPolicy.VariantCount - 1), transform);

        private static void BuildVariant(Builder b, int variant, Matrix4x4 m)
        {
            // 0 sedan, 1 hatchback, 2 fictional taxi sedan, 3 minibus/van.
            // Tapered frustums (not stacked slabs) give a sloped nose,
            // tucked shoulders and a raked glasshouse readable at speed.
            var van = variant == 3;
            var hatch = variant == 1;
            var width = van ? 2.0f : 1.8f;
            var length = van ? 5.0f : hatch ? 3.9f : 4.4f;
            var wheelRadius = .34f;
            var wheelZ = length * .32f;

            // Lower body: wide at the sills, narrower at the shoulder line.
            b.Frustum(m, SubmeshPaint,
                new Vector3(0f, .22f, 0f), new Vector2(width * .97f, length * .99f),
                new Vector3(0f, .78f, -.04f), new Vector2(width * .90f, length * .95f));
            // Sloped hood deck falling toward the nose.
            b.Frustum(m, SubmeshPaint,
                new Vector3(0f, .76f, length * .27f), new Vector2(width * .88f, length * .42f),
                new Vector3(0f, .87f, length * .18f), new Vector2(width * .82f, length * .30f));
            // Dark sill band grounds the body over the wheels.
            b.Box(m, SubmeshDark, new Vector3(0f, .24f, 0f),
                new Vector3(width * .99f, .16f, length * .92f));

            if (van)
            {
                // Tall cabin with raked windshield and a glass band.
                b.Frustum(m, SubmeshPaint,
                    new Vector3(0f, .78f, -.30f), new Vector2(width * .96f, length * .84f),
                    new Vector3(0f, 2.02f, -.48f), new Vector2(width * .90f, length * .76f));
                b.Frustum(m, SubmeshDark,
                    new Vector3(0f, 1.28f, length * .335f), new Vector2(width * .84f, .30f),
                    new Vector3(0f, 1.88f, length * .26f), new Vector2(width * .80f, .24f));
                for (var side = -1; side <= 1; side += 2)
                    b.Box(m, SubmeshDark, new Vector3(side * width * .485f, 1.62f, -.45f),
                        new Vector3(.04f, .52f, length * .64f)); // side glass band
                b.Box(m, SubmeshTrim, new Vector3(0f, 2.06f, -.48f),
                    new Vector3(width * .92f, .07f, length * .78f)); // roof cap
            }
            else
            {
                var cabinZ = hatch ? -.42f : -.18f;
                var cabinLength = hatch ? length * .54f : length * .46f;
                // Raked glasshouse: long windshield slope, short rear glass
                // (hatchback keeps the rear slope long instead).
                b.Frustum(m, SubmeshDark,
                    new Vector3(0f, .80f, cabinZ), new Vector2(width * .84f, cabinLength),
                    new Vector3(0f, 1.40f, cabinZ - (hatch ? .02f : .10f)),
                    new Vector2(width * .72f, cabinLength * (hatch ? .66f : .58f)));
                b.Box(m, SubmeshPaint, new Vector3(0f, 1.435f, cabinZ - (hatch ? .02f : .10f)),
                    new Vector3(width * .76f, .07f, cabinLength * (hatch ? .70f : .62f))); // roof
                if (variant == 2)
                {
                    b.Box(m, SubmeshTrim, new Vector3(0f, 1.60f, cabinZ),
                        new Vector3(.62f, .20f, .30f)); // fictional taxi roof sign
                    for (var side = -1; side <= 1; side += 2)
                        b.Box(m, SubmeshTrim, new Vector3(side * width * .495f, .58f, 0f),
                            new Vector3(.03f, .14f, length * .82f)); // taxi side band
                }
            }

            // Bumpers, grille, plate recess, lamps: the night read at speed.
            b.Box(m, SubmeshDark, new Vector3(0f, .36f, length * .50f), new Vector3(width * .98f, .32f, .12f));
            b.Box(m, SubmeshDark, new Vector3(0f, .36f, -length * .50f), new Vector3(width * .98f, .32f, .12f));
            b.Box(m, SubmeshDark, new Vector3(0f, .60f, length * .505f), new Vector3(width * .44f, .20f, .06f));
            b.Box(m, SubmeshTrim, new Vector3(0f, .52f, -length * .51f), new Vector3(.52f, .16f, .04f));
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(m, SubmeshHeadlight, new Vector3(side * width * .33f, .66f, length * .50f),
                    new Vector3(.46f, .18f, .08f));
                b.Box(m, SubmeshTrim, new Vector3(side * width * .33f, .52f, length * .505f),
                    new Vector3(.46f, .07f, .06f)); // indicator strip
                b.Box(m, SubmeshTaillight, new Vector3(side * width * .33f, .70f, -length * .50f),
                    new Vector3(.48f, .16f, .08f));
                b.Box(m, SubmeshTrim, new Vector3(side * width * .49f, .62f, 0f),
                    new Vector3(.03f, .06f, length * .80f)); // side rubbing strip
                // Mirror on a short stalk.
                b.Box(m, SubmeshDark, new Vector3(side * (width * .5f + .03f), .98f, length * .16f),
                    new Vector3(.10f, .04f, .05f));
                b.Box(m, SubmeshPaint, new Vector3(side * (width * .5f + .06f), 1.03f, length * .16f),
                    new Vector3(.07f, .13f, .20f));
                for (var axle = -1; axle <= 1; axle += 2)
                {
                    // Dark arch well behind the tyre + capped wheel with hub.
                    b.ArchDisc(m, new Vector3(side * width * .492f, wheelRadius, axle * wheelZ),
                        .43f, side);
                    b.WheelPrism(m, new Vector3(side * (width * .5f - .12f), wheelRadius, axle * wheelZ),
                        wheelRadius, .24f, side);
                }
            }
        }

        /// <summary>Accumulates transformed boxes/wheel prisms into submeshes.</summary>
        public sealed class Builder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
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

            public void Box(Matrix4x4 parent, int submesh, Vector3 center, Vector3 size)
            {
                var h = size * .5f;
                // Six faces, outward normals, counter-clockwise seen from outside.
                Face(parent, submesh, center, new Vector3(0, 0, 1),
                    new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z),
                    new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z));
                Face(parent, submesh, center, new Vector3(0, 0, -1),
                    new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                    new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z));
                Face(parent, submesh, center, new Vector3(1, 0, 0),
                    new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z));
                Face(parent, submesh, center, new Vector3(-1, 0, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, h.z),
                    new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z));
                Face(parent, submesh, center, new Vector3(0, 1, 0),
                    new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z));
                Face(parent, submesh, center, new Vector3(0, -1, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z));
            }

            /// <summary>Box tapered between a bottom and a top rectangle
            /// (sizes are X/Z extents). Sloped faces carry true normals.</summary>
            public void Frustum(Matrix4x4 parent, int submesh,
                Vector3 bottomCenter, Vector2 bottomSize, Vector3 topCenter, Vector2 topSize)
            {
                var b = Corners(bottomCenter, bottomSize);
                var t = Corners(topCenter, topSize);
                // Corners order: (+x,+z), (-x,+z), (-x,-z), (+x,-z).
                Quad(parent, submesh, b[1], b[0], t[0], t[1]); // front
                Quad(parent, submesh, b[3], b[2], t[2], t[3]); // rear
                Quad(parent, submesh, b[0], b[3], t[3], t[0]); // right
                Quad(parent, submesh, b[2], b[1], t[1], t[2]); // left
                Quad(parent, submesh, t[1], t[0], t[3], t[2]); // top
                Quad(parent, submesh, b[2], b[3], b[0], b[1]); // bottom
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

            private void Quad(Matrix4x4 parent, int submesh,
                Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                Face(parent, submesh, Vector3.zero, normal, a, b, c, d);
            }

            /// <summary>Upper-arc dark disc in the YZ plane: the wheel-arch
            /// well. Never dips below the ground plane.</summary>
            public void ArchDisc(Matrix4x4 parent, Vector3 center, float radius, int facing)
            {
                const int sides = 10;
                var start = vertices.Count;
                vertices.Add(parent.MultiplyPoint3x4(center));
                normals.Add(parent.MultiplyVector(new Vector3(facing, 0f, 0f)).normalized);
                for (var i = 0; i <= sides; i++)
                {
                    var a = Mathf.Lerp(-20f, 200f, i / (float)sides) * Mathf.Deg2Rad;
                    vertices.Add(parent.MultiplyPoint3x4(center +
                        new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius)));
                    normals.Add(parent.MultiplyVector(new Vector3(facing, 0f, 0f)).normalized);
                }
                var tris = triangles[SubmeshDark];
                for (var i = 0; i < sides; i++)
                {
                    if (facing > 0) { tris.Add(start); tris.Add(start + i + 2); tris.Add(start + i + 1); }
                    else { tris.Add(start); tris.Add(start + i + 1); tris.Add(start + i + 2); }
                }
            }

            /// <summary>Twelve-sided wheel prism, axle along local X, with
            /// capped outer face and a trim hubcap so it reads as a wheel
            /// from the side instead of a hollow ring.</summary>
            public void WheelPrism(Matrix4x4 parent, Vector3 center, float radius, float width, int side)
            {
                const int sides = 12;
                var half = width * .5f;
                for (var i = 0; i < sides; i++)
                {
                    var a0 = i / (float)sides * Mathf.PI * 2f;
                    var a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    var p0 = new Vector3(0f, Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius);
                    var p1 = new Vector3(0f, Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius);
                    var normal = (p0 + p1).normalized;
                    Face(parent, SubmeshDark, center, normal,
                        p0 + new Vector3(-half, 0, 0), p0 + new Vector3(half, 0, 0),
                        p1 + new Vector3(half, 0, 0), p1 + new Vector3(-half, 0, 0));
                }
                CapDisc(parent, SubmeshDark, center + new Vector3(side * half, 0f, 0f), radius, side);
                CapDisc(parent, SubmeshTrim, center + new Vector3(side * (half + .012f), 0f, 0f),
                    radius * .52f, side);
            }

            private void CapDisc(Matrix4x4 parent, int submesh, Vector3 center, float radius, int facing)
            {
                const int sides = 12;
                var start = vertices.Count;
                vertices.Add(parent.MultiplyPoint3x4(center));
                normals.Add(parent.MultiplyVector(new Vector3(facing, 0f, 0f)).normalized);
                for (var i = 0; i < sides; i++)
                {
                    var a = i / (float)sides * Mathf.PI * 2f;
                    vertices.Add(parent.MultiplyPoint3x4(center +
                        new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius)));
                    normals.Add(parent.MultiplyVector(new Vector3(facing, 0f, 0f)).normalized);
                }
                var tris = triangles[submesh];
                for (var i = 0; i < sides; i++)
                {
                    var next = (i + 1) % sides;
                    if (facing > 0) { tris.Add(start); tris.Add(start + 1 + next); tris.Add(start + 1 + i); }
                    else { tris.Add(start); tris.Add(start + 1 + i); tris.Add(start + 1 + next); }
                }
            }

            private void Face(
                Matrix4x4 parent, int submesh, Vector3 center, Vector3 normal,
                Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var start = vertices.Count;
                var worldNormal = parent.MultiplyVector(normal).normalized;
                vertices.Add(parent.MultiplyPoint3x4(center + a));
                vertices.Add(parent.MultiplyPoint3x4(center + b));
                vertices.Add(parent.MultiplyPoint3x4(center + c));
                vertices.Add(parent.MultiplyPoint3x4(center + d));
                for (var i = 0; i < 4; i++) normals.Add(worldNormal);
                var tris = triangles[submesh];
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.subMeshCount = SubmeshCount;
                for (var i = 0; i < SubmeshCount; i++)
                    mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
