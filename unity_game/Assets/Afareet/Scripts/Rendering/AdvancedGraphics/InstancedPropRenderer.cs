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
        private Camera cachedCamera;

        public int RegisteredInstances { get; private set; }
        /// <summary>QA diagnostics (Q6): instances/draws submitted last frame.</summary>
        public int VisibleInstancesLastFrame { get; private set; }
        public int DrawCallsLastFrame { get; private set; }

        public void Configure(AdvancedGraphicsSettings s) => settings = s;

        public void Register(Mesh mesh, Material material,
            IReadOnlyList<Matrix4x4> matrices, IReadOnlyList<Color> colors = null)
        {
            if (mesh == null || material == null || matrices == null || matrices.Count == 0)
                return;
            material.enableInstancing = true;
            // Register-before-Configure must not shard into 1-instance batches.
            int cap = settings.MaxInstancesPerBatch <= 0
                ? 1023
                : Mathf.Clamp(settings.MaxInstancesPerBatch, 1, 1023);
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
            VisibleInstancesLastFrame = 0;
            DrawCallsLastFrame = 0;
            if (!settings.Instancing || batches.Count == 0) return;
            // The main-camera lookup is a tagged search; cache it and only
            // re-resolve when the cached camera dies or is disabled.
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
                cachedCamera = Camera.main;
            if (cachedCamera == null) return;
            using (AfareetPerfMarkers.InstancedProps.Auto())
            {
                GeometryUtility.CalculateFrustumPlanes(cachedCamera, frustum);
                Vector3 camPos = cachedCamera.transform.position;
                float cull = settings.InstanceCullMeters;
                block ??= new MaterialPropertyBlock();

                for (int b = 0; b < batches.Count; b++)
                {
                    var batch = batches[b];
                    visibleMatrices.Clear();
                    visibleColors.Clear();
                    for (int i = 0; i < batch.Matrices.Length; i++)
                    {
                        // Distance-cull against the bounds sphere, not the
                        // centre: a long barrier whose centre is past the
                        // cull range but whose body is on screen must not pop.
                        if (cull > 0f)
                        {
                            float range = cull + batch.Bounds[i].extents.magnitude;
                            if ((batch.Bounds[i].center - camPos).sqrMagnitude > range * range)
                                continue;
                        }
                        if (!GeometryUtility.TestPlanesAABB(frustum, batch.Bounds[i])) continue;
                        visibleMatrices.Add(batch.Matrices[i]);
                        visibleColors.Add(batch.Colors[i]);
                        if (visibleMatrices.Count == 1023) Flush(batch);
                    }
                    Flush(batch);
                }
            }
        }

        private void Flush(Batch batch)
        {
            if (visibleMatrices.Count == 0) return;
            block.Clear();
            block.SetVectorArray("_InstanceColor", visibleColors);
            VisibleInstancesLastFrame += visibleMatrices.Count;
            DrawCallsLastFrame++;
            Graphics.DrawMeshInstanced(batch.Mesh, 0, batch.Material,
                visibleMatrices, block, ShadowCastingMode.Off, false);
            visibleMatrices.Clear();
            visibleColors.Clear();
        }
    }
}
