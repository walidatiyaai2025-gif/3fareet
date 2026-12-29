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
            var van = variant == 3;
            var hatch = variant == 1;
            var width = van ? 2.0f : 1.8f;
            var length = van ? 5.0f : hatch ? 3.9f : 4.4f;
            var bodyTop = van ? 1.05f : .82f;
            var wheelRadius = .34f;
            var wheelZ = length * .32f;

            // Lower body and slightly tapered-looking upper works via stacked boxes.
            b.Box(m, SubmeshPaint, new Vector3(0f, .52f, 0f), new Vector3(width, .62f, length));
            b.Box(m, SubmeshPaint, new Vector3(0f, bodyTop, length * .30f),
                new Vector3(width * .94f, .30f, length * .34f)); // hood deck
            if (van)
            {
                b.Box(m, SubmeshPaint, new Vector3(0f, 1.55f, -.25f),
                    new Vector3(width * .96f, 1.05f, length * .82f));
                b.Box(m, SubmeshDark, new Vector3(0f, 1.72f, length * .28f),
                    new Vector3(width * .84f, .55f, .08f)); // windshield
                for (var side = -1; side <= 1; side += 2)
                    b.Box(m, SubmeshDark, new Vector3(side * width * .485f, 1.72f, -.35f),
                        new Vector3(.04f, .5f, length * .62f)); // side glass band
            }
            else
            {
                var cabinZ = hatch ? -.45f : -.2f;
                var cabinLength = hatch ? length * .52f : length * .44f;
                b.Box(m, SubmeshDark, new Vector3(0f, 1.13f, cabinZ),
                    new Vector3(width * .82f, .58f, cabinLength)); // glasshouse
                b.Box(m, SubmeshPaint, new Vector3(0f, 1.45f, cabinZ),
                    new Vector3(width * .86f, .09f, cabinLength * .92f)); // roof
                if (variant == 2)
                    b.Box(m, SubmeshTrim, new Vector3(0f, 1.62f, cabinZ),
                        new Vector3(.62f, .2f, .3f)); // fictional taxi roof sign
            }

            // Bumpers, grille, lights: the night read at speed.
            b.Box(m, SubmeshDark, new Vector3(0f, .34f, length * .505f), new Vector3(width * .98f, .3f, .1f));
            b.Box(m, SubmeshDark, new Vector3(0f, .34f, -length * .505f), new Vector3(width * .98f, .3f, .1f));
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(m, SubmeshHeadlight, new Vector3(side * width * .32f, .68f, length * .505f),
                    new Vector3(.42f, .16f, .06f));
                b.Box(m, SubmeshTaillight, new Vector3(side * width * .32f, .72f, -length * .505f),
                    new Vector3(.44f, .14f, .06f));
                b.Box(m, SubmeshTrim, new Vector3(side * width * .505f, .62f, 0f),
                    new Vector3(.03f, .07f, length * .8f)); // side rubbing strip
                for (var axle = -1; axle <= 1; axle += 2)
                    b.WheelPrism(m, new Vector3(side * (width * .5f - .12f), wheelRadius, axle * wheelZ),
                        wheelRadius, .24f);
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

            /// <summary>Eight-sided wheel prism with its axle along local X.</summary>
            public void WheelPrism(Matrix4x4 parent, Vector3 center, float radius, float width)
            {
                const int sides = 8;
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
