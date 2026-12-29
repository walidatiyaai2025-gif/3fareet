using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Stage-build collector for repeated props (lamp lanterns, windows,
    /// barriers, bollards, palm trunks/fronds, neon strips...). Builders
    /// offer each prop box/cylinder/sphere/cone here first; when
    /// <see cref="Active"/> the prop is grouped by unit mesh + PBR twin
    /// material and <see cref="Flush"/> registers the groups with
    /// InstancedPropRenderer. When inactive (Low tier, no instancing
    /// support, bootstrap absent, PBR shader missing) every Try* returns
    /// false and the builder keeps its merged fallback mesh, so the
    /// stage looks identical either way.
    /// </summary>
    public sealed class InstancedPropCollector
    {
        private enum Shape { Box, Cylinder, Sphere, Cone }

        private sealed class Group
        {
            public Shape Shape;
            public Material Material;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
            public readonly List<Color> Colors = new List<Color>();
        }

        // Struct key: the old string key allocated once per collected prop
        // (thousands at stage build) for zero benefit.
        private readonly struct GroupKey : IEquatable<GroupKey>
        {
            private readonly Shape shape;
            private readonly ulong materialId;
            public GroupKey(Shape shape, ulong materialId)
            { this.shape = shape; this.materialId = materialId; }
            public bool Equals(GroupKey other) =>
                shape == other.shape && materialId == other.materialId;
            public override bool Equals(object obj) => obj is GroupKey other && Equals(other);
            public override int GetHashCode() =>
                ((int)shape * 397) ^ materialId.GetHashCode();
        }

        private readonly Dictionary<GroupKey, Group> groups =
            new Dictionary<GroupKey, Group>();
        private readonly Dictionary<Material, Material> pbrTwins =
            new Dictionary<Material, Material>();
        private readonly float wetness;

        public bool Active { get; }
        public int Collected { get; private set; }

        public InstancedPropCollector(string stageId)
        {
            var profile = StageGraphicsProfiles.ForStage(stageId);
            wetness = profile.RoadWetness;
            Active = AdvancedGraphicsBootstrap.Instance != null &&
                StageGraphicsProfiles.UseInstancing(
                    MobileRenderQualityController.CurrentTier,
                    SystemInfo.supportsInstancing);
        }

        public bool TryAddBox(Material material, Vector3 centre, Vector3 size,
            Quaternion rotation) =>
            TryAdd(Shape.Box, material,
                Matrix4x4.TRS(centre, rotation, size), centre);

        /// <summary>Unit cylinder (radius 0.5, height 1, axis +Y) stretched
        /// between two points; taper is approximated by the mean radius.</summary>
        public bool TryAddCylinder(Material material, Vector3 from, Vector3 to,
            float radius)
        {
            var axis = to - from;
            float length = axis.magnitude;
            if (length < 0.001f) return false;
            var rotation = Quaternion.FromToRotation(Vector3.up, axis / length);
            return TryAdd(Shape.Cylinder, material,
                Matrix4x4.TRS((from + to) * 0.5f, rotation,
                    new Vector3(radius * 2f, length, radius * 2f)),
                (from + to) * 0.5f);
        }

        public bool TryAddSphere(Material material, Vector3 centre, Vector3 radii) =>
            TryAdd(Shape.Sphere, material,
                Matrix4x4.TRS(centre, Quaternion.identity, radii * 2f), centre);

        /// <summary>Cone with its base at <paramref name="baseCentre"/>,
        /// apex up, matching the builders' AddCone convention.</summary>
        public bool TryAddCone(Material material, Vector3 baseCentre,
            float radius, float height) =>
            TryAdd(Shape.Cone, material,
                Matrix4x4.TRS(baseCentre + Vector3.up * (height * 0.5f),
                    Quaternion.identity,
                    new Vector3(radius * 2f, height, radius * 2f)),
                baseCentre);

        private bool TryAdd(Shape shape, Material source, Matrix4x4 matrix,
            Vector3 position)
        {
            if (!Active || source == null) return false;
            if (!pbrTwins.TryGetValue(source, out var twin))
            {
                twin = PbrMaterialFactory.FromLitMaterial(source, wetness * 0.5f);
                pbrTwins[source] = twin;
            }
            if (twin == null) return false;
            var key = new GroupKey(shape, EntityId.ToULong(twin.GetEntityId()));
            if (!groups.TryGetValue(key, out var group))
            {
                group = new Group { Shape = shape, Material = twin };
                groups[key] = group;
            }
            group.Matrices.Add(matrix);
            // Deterministic per-instance tint variation (0.92..1.0) so
            // rows of windows/lanterns do not read as clones.
            float v = 0.92f + 0.08f * Hash01(position);
            group.Colors.Add(new Color(v, v, v, 1f));
            Collected++;
            return true;
        }

        /// <summary>Registers every collected group with the bootstrap's
        /// InstancedPropRenderer. Returns instances registered.</summary>
        public int Flush()
        {
            var bootstrap = AdvancedGraphicsBootstrap.Instance;
            if (!Active || bootstrap == null || bootstrap.Instancing == null)
                return 0;
            int registered = 0;
            foreach (var group in groups.Values)
            {
                bootstrap.Instancing.Register(
                    UnitMesh(group.Shape), group.Material,
                    group.Matrices, group.Colors);
                registered += group.Matrices.Count;
            }
            groups.Clear();
            return registered;
        }

        private static float Hash01(Vector3 p)
        {
            unchecked
            {
                int h = Mathf.RoundToInt(p.x * 8f) * 374761393 +
                        Mathf.RoundToInt(p.y * 8f) * 668265263 +
                        Mathf.RoundToInt(p.z * 8f) * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        // ---- shared unit meshes (UVs + tangents for Afareet/Pbr) ----

        private static Mesh boxMesh, cylinderMesh, sphereMesh, coneMesh;

        private static Mesh UnitMesh(Shape shape) => shape switch
        {
            Shape.Cylinder => cylinderMesh ??= BuildCylinder(10),
            Shape.Sphere => sphereMesh ??= BuildSphere(12, 8),
            Shape.Cone => coneMesh ??= BuildCone(10),
            _ => boxMesh ??= BuildBox()
        };

        private static Mesh Finish(string name, List<Vector3> verts,
            List<Vector3> normals, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildBox()
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var faces = new[]
            {
                Vector3.right, Vector3.left, Vector3.up,
                Vector3.down, Vector3.forward, Vector3.back
            };
            foreach (var normal in faces)
            {
                var tangent = Mathf.Abs(normal.y) > 0.5f
                    ? Vector3.right
                    : Vector3.Cross(Vector3.up, normal);
                var bitangent = Vector3.Cross(normal, tangent);
                int start = verts.Count;
                foreach (var (u, v) in new[] { (-.5f, -.5f), (.5f, -.5f), (.5f, .5f), (-.5f, .5f) })
                {
                    verts.Add(normal * 0.5f + tangent * u + bitangent * v);
                    normals.Add(normal);
                    uvs.Add(new Vector2(u + 0.5f, v + 0.5f));
                }
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }
            return Finish("AfareetUnitBox", verts, normals, uvs, tris);
        }

        private static Mesh BuildCylinder(int sides)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a0 = s / (float)sides * Mathf.PI * 2f;
                float a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                int start = verts.Count;
                verts.Add(n0 * 0.5f + Vector3.down * 0.5f);
                verts.Add(n1 * 0.5f + Vector3.down * 0.5f);
                verts.Add(n1 * 0.5f + Vector3.up * 0.5f);
                verts.Add(n0 * 0.5f + Vector3.up * 0.5f);
                normals.Add(n0); normals.Add(n1); normals.Add(n1); normals.Add(n0);
                uvs.Add(new Vector2(s / (float)sides, 0f));
                uvs.Add(new Vector2((s + 1) / (float)sides, 0f));
                uvs.Add(new Vector2((s + 1) / (float)sides, 1f));
                uvs.Add(new Vector2(s / (float)sides, 1f));
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 1);
                tris.Add(start); tris.Add(start + 3); tris.Add(start + 2);
                // Top cap fan.
                int cap = verts.Count;
                verts.Add(Vector3.up * 0.5f);
                verts.Add(n0 * 0.5f + Vector3.up * 0.5f);
                verts.Add(n1 * 0.5f + Vector3.up * 0.5f);
                normals.Add(Vector3.up); normals.Add(Vector3.up); normals.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f, 0.5f));
                uvs.Add(new Vector2(0.5f + n0.x * 0.5f, 0.5f + n0.z * 0.5f));
                uvs.Add(new Vector2(0.5f + n1.x * 0.5f, 0.5f + n1.z * 0.5f));
                tris.Add(cap); tris.Add(cap + 2); tris.Add(cap + 1);
            }
            return Finish("AfareetUnitCylinder", verts, normals, uvs, tris);
        }

        private static Mesh BuildSphere(int segments, int rings)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int ring = 0; ring <= rings; ring++)
            {
                float phi = ring / (float)rings * Mathf.PI;
                for (int seg = 0; seg <= segments; seg++)
                {
                    float theta = seg / (float)segments * Mathf.PI * 2f;
                    var n = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta));
                    verts.Add(n * 0.5f);
                    normals.Add(n);
                    uvs.Add(new Vector2(seg / (float)segments, ring / (float)rings));
                }
            }
            for (int ring = 0; ring < rings; ring++)
            for (int seg = 0; seg < segments; seg++)
            {
                int a = ring * (segments + 1) + seg;
                int b = a + segments + 1;
                tris.Add(a); tris.Add(a + 1); tris.Add(b);
                tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
            }
            return Finish("AfareetUnitSphere", verts, normals, uvs, tris);
        }

        private static Mesh BuildCone(int sides)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a0 = s / (float)sides * Mathf.PI * 2f;
                float a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, -0.5f, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, -0.5f, Mathf.Sin(a1) * 0.5f);
                var apex = Vector3.up * 0.5f;
                var normal = Vector3.Cross(p1 - p0, apex - p0).normalized;
                int start = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(apex);
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                uvs.Add(new Vector2(s / (float)sides, 0f));
                uvs.Add(new Vector2((s + 1) / (float)sides, 0f));
                uvs.Add(new Vector2((s + 0.5f) / sides, 1f));
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 1);
            }
            return Finish("AfareetUnitCone", verts, normals, uvs, tris);
        }
    }
}
