using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.World.Environment
{
    /// <summary>
    /// Merged-geometry batcher for environment dressing: one mesh (one draw
    /// call) per material per chunk, no colliders, no per-frame work.
    /// Vertex colours are written on every vertex (ground wear, glow-pool
    /// falloff, facade grime gradient) so a future vertex-colour-aware lit
    /// shader picks the variation up for free; today's AfareetLit ignores
    /// COLOR, so all visible variation is also encoded in material choice —
    /// nothing depends on vertex colour to read correctly.
    /// </summary>
    public sealed class EnvironmentMeshBatch
    {
        private sealed class Data
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();
        }

        private readonly Dictionary<Material, Data> byMaterial =
            new Dictionary<Material, Data>();

        public int TriangleCount { get; private set; }
        public int MaterialCount => byMaterial.Count;

        private Data For(Material material)
        {
            if (!byMaterial.TryGetValue(material, out var data))
            {
                data = new Data();
                byMaterial[material] = data;
            }
            return data;
        }

        public void AddTri(Material material, Vector3 a, Vector3 b, Vector3 c,
            Color color, bool doubleSided = false)
        {
            var data = For(material);
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-10f) return;
            normal.Normalize();
            Emit(data, a, b, c, normal, color, color, color);
            if (doubleSided) Emit(data, a, c, b, -normal, color, color, color);
        }

        private void Emit(Data data, Vector3 a, Vector3 b, Vector3 c,
            Vector3 normal, Color ca, Color cb, Color cc)
        {
            var start = data.Vertices.Count;
            data.Vertices.Add(a); data.Vertices.Add(b); data.Vertices.Add(c);
            data.Normals.Add(normal); data.Normals.Add(normal); data.Normals.Add(normal);
            data.Colors.Add(ca); data.Colors.Add(cb); data.Colors.Add(cc);
            data.Triangles.Add(start); data.Triangles.Add(start + 1); data.Triangles.Add(start + 2);
            TriangleCount++;
        }

        /// <summary>Quad a-b-c-d (counter-clockwise seen from the front).</summary>
        public void AddQuad(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color color, bool doubleSided = false)
        {
            AddTri(material, a, b, c, color, doubleSided);
            AddTri(material, a, c, d, color, doubleSided);
        }

        /// <summary>Quad with a vertical vertex-colour gradient (grime at the
        /// base, cleaner at the top; glow pools use the disc variant).</summary>
        public void AddQuadGradient(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color bottom, Color top)
        {
            var data = For(material);
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-10f) return;
            normal.Normalize();
            Emit(data, a, b, c, normal, bottom, bottom, top);
            Emit(data, a, c, d, normal, bottom, top, top);
        }

        public void AddBox(Material material, Vector3 centre, Vector3 size,
            Quaternion rotation, Color color)
        {
            var h = size * 0.5f;
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                var local = new Vector3(
                    (i & 1) == 0 ? -h.x : h.x,
                    (i & 2) == 0 ? -h.y : h.y,
                    (i & 4) == 0 ? -h.z : h.z);
                corners[i] = centre + rotation * local;
            }
            AddQuad(material, corners[1], corners[0], corners[2], corners[3], color);
            AddQuad(material, corners[4], corners[5], corners[7], corners[6], color);
            AddQuad(material, corners[0], corners[4], corners[6], corners[2], color);
            AddQuad(material, corners[5], corners[1], corners[3], corners[7], color);
            AddQuad(material, corners[0], corners[1], corners[5], corners[4], color);
            AddQuad(material, corners[2], corners[6], corners[7], corners[3], color);
        }

        /// <summary>Box without its bottom face (rooftop props, awnings slabs).</summary>
        public void AddOpenBox(Material material, Vector3 centre, Vector3 size,
            Quaternion rotation, Color color)
        {
            var h = size * 0.5f;
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                var local = new Vector3(
                    (i & 1) == 0 ? -h.x : h.x,
                    (i & 2) == 0 ? -h.y : h.y,
                    (i & 4) == 0 ? -h.z : h.z);
                corners[i] = centre + rotation * local;
            }
            AddQuad(material, corners[1], corners[0], corners[2], corners[3], color);
            AddQuad(material, corners[4], corners[5], corners[7], corners[6], color);
            AddQuad(material, corners[0], corners[4], corners[6], corners[2], color);
            AddQuad(material, corners[5], corners[1], corners[3], corners[7], color);
            AddQuad(material, corners[2], corners[6], corners[7], corners[3], color);
        }

        public void AddBeam(Material material, Vector3 from, Vector3 to,
            float thickness, Color color)
        {
            var direction = to - from;
            var length = direction.magnitude;
            if (length < 0.001f) return;
            direction /= length;
            var nearVertical = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.98f;
            var rotation = nearVertical
                ? Quaternion.LookRotation(Vector3.forward, direction)
                : Quaternion.LookRotation(direction);
            var size = nearVertical
                ? new Vector3(thickness, length, thickness)
                : new Vector3(thickness, thickness, length);
            AddBox(material, (from + to) * 0.5f, size, rotation, color);
        }

        public void AddCylinder(Material material, Vector3 from, Vector3 to,
            float radius, int sides, Color color, bool capTop = true)
        {
            var axis = to - from;
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            var helper = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f
                ? Vector3.forward : Vector3.up;
            var u = Vector3.Cross(helper, axis).normalized;
            var v = Vector3.Cross(axis, u).normalized;
            for (var s = 0; s < sides; s++)
            {
                var a0 = s / (float)sides * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var o0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius;
                var o1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
                AddQuad(material, from + o0, from + o1, to + o1, to + o0, color);
                if (capTop) AddTri(material, to, to + o0, to + o1, color);
            }
        }

        /// <summary>Tapered cylinder (palm trunk segments, cone bodies).</summary>
        public void AddFrustum(Material material, Vector3 from, Vector3 to,
            float radiusFrom, float radiusTo, int sides, Color color)
        {
            var axis = to - from;
            if (axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            var helper = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f
                ? Vector3.forward : Vector3.up;
            var u = Vector3.Cross(helper, axis).normalized;
            var v = Vector3.Cross(axis, u).normalized;
            for (var s = 0; s < sides; s++)
            {
                var a0 = s / (float)sides * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var f0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radiusFrom;
                var f1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radiusFrom;
                var t0 = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radiusTo;
                var t1 = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radiusTo;
                AddQuad(material, from + f0, from + f1, to + t1, to + t0, color);
            }
        }

        public void AddCone(Material material, Vector3 baseCentre, float radius,
            float height, int sides, Color color)
        {
            var apex = baseCentre + Vector3.up * height;
            for (var s = 0; s < sides; s++)
            {
                var a0 = s / (float)sides * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var p0 = baseCentre + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                var p1 = baseCentre + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                AddTri(material, p1, p0, apex, color);
            }
        }

        /// <summary>Flat disc; centre/edge vertex colours give glow-pool and
        /// moon-halo falloff when the shader reads COLOR.</summary>
        public void AddDisc(Material material, Vector3 centre, float radius,
            Vector3 facing, int sides, Color centreColor, Color edgeColor,
            bool doubleSided = false)
        {
            var normal = facing.normalized;
            var helper = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.9f
                ? Vector3.forward : Vector3.up;
            var u = Vector3.Cross(helper, normal).normalized;
            var v = Vector3.Cross(normal, u).normalized;
            var data = For(material);
            for (var s = 0; s < sides; s++)
            {
                var a0 = s / (float)sides * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var p0 = centre + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius;
                var p1 = centre + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
                Emit(data, centre, p1, p0, normal, centreColor, edgeColor, edgeColor);
                if (doubleSided)
                    Emit(data, centre, p0, p1, -normal, centreColor, edgeColor, edgeColor);
            }
        }

        /// <summary>Low-poly ellipsoid (cloud puffs, tree canopies, date
        /// clusters). rings x sides quads; keep both small.</summary>
        public void AddEllipsoid(Material material, Vector3 centre, Vector3 radii,
            int sides, int rings, Color color, float squashBottom = 1f)
        {
            for (var r = 0; r < rings; r++)
            {
                var phi0 = r / (float)rings * Mathf.PI;
                var phi1 = (r + 1) / (float)rings * Mathf.PI;
                for (var s = 0; s < sides; s++)
                {
                    var th0 = s / (float)sides * Mathf.PI * 2f;
                    var th1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                    var p00 = EllipsoidPoint(centre, radii, phi0, th0, squashBottom);
                    var p01 = EllipsoidPoint(centre, radii, phi0, th1, squashBottom);
                    var p10 = EllipsoidPoint(centre, radii, phi1, th0, squashBottom);
                    var p11 = EllipsoidPoint(centre, radii, phi1, th1, squashBottom);
                    if (r == 0) AddTri(material, p00, p11, p10, color);
                    else if (r == rings - 1) AddTri(material, p00, p01, p10, color);
                    else AddQuad(material, p00, p01, p11, p10, color);
                }
            }
        }

        private static Vector3 EllipsoidPoint(Vector3 centre, Vector3 radii,
            float phi, float theta, float squashBottom)
        {
            var y = Mathf.Cos(phi);
            if (y < 0f) y *= squashBottom;
            return centre + new Vector3(
                Mathf.Sin(phi) * Mathf.Cos(theta) * radii.x,
                y * radii.y,
                Mathf.Sin(phi) * Mathf.Sin(theta) * radii.z);
        }

        /// <summary>Creates one static renderer per material under parent.
        /// Returns the number of draw calls created.</summary>
        public int Flush(Transform parent, string namePrefix)
        {
            var index = 0;
            foreach (var pair in byMaterial)
            {
                var data = pair.Value;
                if (data.Vertices.Count == 0) continue;
                var mesh = new Mesh
                {
                    name = $"{namePrefix} {index:00}",
                    indexFormat = data.Vertices.Count > 65000
                        ? IndexFormat.UInt32 : IndexFormat.UInt16
                };
                mesh.SetVertices(data.Vertices);
                mesh.SetNormals(data.Normals);
                mesh.SetColors(data.Colors);
                mesh.SetTriangles(data.Triangles, 0);
                mesh.RecalculateBounds();

                var host = new GameObject($"{namePrefix} {index:00}");
                host.transform.SetParent(parent, false);
                host.isStatic = true;
                host.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = host.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                index++;
            }
            byMaterial.Clear();
            return index;
        }
    }
}
