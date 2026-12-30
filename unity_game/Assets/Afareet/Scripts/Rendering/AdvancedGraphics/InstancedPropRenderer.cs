using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// GPU procedural instancing for repeated props (lamps, barriers,
    /// cones, palms, windows, traffic details): one DrawMeshInstanced per
    /// batch of up to 1023, frustum + distance culling per instance,
    /// per-instance colour variation via instanced property block.
    /// Register once at stage build; callers keep ownership of transforms.
    /// Merge point: stage builders call Register(mesh, material, matrices,
    /// colors) instead of spawning a GameObject per prop.
    /// </summary>
    public sealed class InstancedPropRenderer : MonoBehaviour
    {
        private sealed class Batch
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4[] Matrices;
            public Vector4[] Colors;
            public Bounds[] Bounds;
        }

        private readonly List<Batch> batches = new List<Batch>();
        private readonly List<Matrix4x4> visibleMatrices = new List<Matrix4x4>(1023);
        private readonly List<Vector4> visibleColors = new List<Vector4>(1023);
        private MaterialPropertyBlock block;
        private AdvancedGraphicsSettings settings;
        private Plane[] frustum = new Plane[6];

        public int RegisteredInstances { get; private set; }

        public void Configure(AdvancedGraphicsSettings s) => settings = s;

        public void Register(Mesh mesh, Material material,
            IReadOnlyList<Matrix4x4> matrices, IReadOnlyList<Color> colors = null)
        {
            if (mesh == null || material == null || matrices == null || matrices.Count == 0)
                return;
            material.enableInstancing = true;
            int cap = Mathf.Clamp(settings.MaxInstancesPerBatch, 1, 1023);
            for (int start = 0; start < matrices.Count; start += cap)
            {
                int count = Mathf.Min(cap, matrices.Count - start);
                var batch = new Batch
                {
                    Mesh = mesh, Material = material,
                    Matrices = new Matrix4x4[count],
                    Colors = new Vector4[count],
                    Bounds = new Bounds[count]
                };
                for (int i = 0; i < count; i++)
                {
                    var m = matrices[start + i];
                    batch.Matrices[i] = m;
                    Color c = colors != null && start + i < colors.Count
                        ? colors[start + i] : Color.white;
                    batch.Colors[i] = new Vector4(c.r, c.g, c.b, c.a);
                    Vector3 pos = m.GetColumn(3);
                    float scale = Mathf.Max(m.GetColumn(0).magnitude,
                        Mathf.Max(m.GetColumn(1).magnitude, m.GetColumn(2).magnitude));
                    float r = mesh.bounds.extents.magnitude * Mathf.Max(scale, 0.01f);
                    batch.Bounds[i] = new Bounds(pos, Vector3.one * r * 2f);
                }
                batches.Add(batch);
                RegisteredInstances += count;
            }
        }

        public void Clear()
        {
            batches.Clear();
            RegisteredInstances = 0;
        }

        private void LateUpdate()
        {
            if (!settings.Instancing || batches.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 camPos = cam.transform.position;
            float cullSqr = settings.InstanceCullMeters * settings.InstanceCullMeters;
            block ??= new MaterialPropertyBlock();

            foreach (var batch in batches)
            {
                visibleMatrices.Clear();
                visibleColors.Clear();
                for (int i = 0; i < batch.Matrices.Length; i++)
                {
                    Vector3 pos = batch.Bounds[i].center;
                    if ((pos - camPos).sqrMagnitude > cullSqr) continue;
                    if (!GeometryUtility.TestPlanesAABB(frustum, batch.Bounds[i])) continue;
                    visibleMatrices.Add(batch.Matrices[i]);
                    visibleColors.Add(batch.Colors[i]);
                    if (visibleMatrices.Count == 1023) Flush(batch);
                }
                Flush(batch);
            }
        }

        private void Flush(Batch batch)
        {
            if (visibleMatrices.Count == 0) return;
            block.Clear();
            block.SetVectorArray("_InstanceColor", visibleColors);
            Graphics.DrawMeshInstanced(batch.Mesh, 0, batch.Material,
                visibleMatrices, block, ShadowCastingMode.Off, false);
            visibleMatrices.Clear();
            visibleColors.Clear();
        }
    }
}
