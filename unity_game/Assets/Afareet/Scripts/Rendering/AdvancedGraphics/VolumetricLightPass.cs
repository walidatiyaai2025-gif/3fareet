using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Fake volumetric light: additive cone shells with depth fade around
    /// street lamps / headlights / fog glow. No raymarching — one cheap
    /// transparent cone per light, capped by tier, nearest-first.
    /// Merge point: call Refresh() after a stage builds its lamps, or let
    /// the bootstrap call it; headlight cones can be added via AddCone.
    /// </summary>
    public sealed class VolumetricLightPass : MonoBehaviour
    {
        private readonly List<MeshRenderer> cones = new List<MeshRenderer>();
        private AdvancedGraphicsSettings settings;
        private Material coneMaterial;
        private Mesh coneMesh;
        private Camera cachedMainCamera;

        public void Configure(AdvancedGraphicsSettings s)
        {
            settings = s;
            ApplyVisibility();
        }

        public void Refresh()
        {
            ClearCones();
            if (!settings.Volumetrics) return;
            // Cached: Camera.main searches tagged objects per call.
            if (cachedMainCamera == null || !cachedMainCamera.enabled ||
                !cachedMainCamera.CompareTag("MainCamera"))
                cachedMainCamera = Camera.main;
            var cam = cachedMainCamera;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            var candidates = new List<Light>();
            foreach (var light in lights)
            {
                if (!light.enabled || light.intensity <= 0.05f) continue;
                if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                candidates.Add(light);
            }
            candidates.Sort((a, b) =>
                (a.transform.position - camPos).sqrMagnitude.CompareTo(
                    (b.transform.position - camPos).sqrMagnitude));
            int count = Mathf.Min(candidates.Count, settings.MaxVolumetricCones);
            for (int i = 0; i < count; i++)
            {
                var light = candidates[i];
                float radius = Mathf.Clamp(light.range * 0.45f, 1.2f, 6f);
                float height = Mathf.Clamp(light.range * 0.9f, 2.5f, 11f);
                AddCone(light.transform.position, Vector3.down, radius, height,
                    light.color, settings.VolumetricIntensity *
                    Mathf.Clamp01(light.intensity));
            }
        }

        public MeshRenderer AddCone(Vector3 origin, Vector3 direction,
            float radius, float height, Color color, float intensity)
        {
            if (direction.sqrMagnitude < 0.0001f || radius <= 0f || height <= 0f)
                return null;
            EnsureAssets();
            if (coneMaterial == null) return null; // shader stripped/missing
            var go = new GameObject("AfareetVolumetricCone");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.FromToRotation(
                Vector3.down, direction.normalized);
            go.transform.localScale = new Vector3(radius * 2f, height, radius * 2f);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = coneMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = coneMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", new Color(color.r, color.g, color.b, intensity));
            renderer.SetPropertyBlock(block);
            cones.Add(renderer);
            ApplyVisibility();
            return renderer;
        }

        private void ApplyVisibility()
        {
            foreach (var cone in cones)
                if (cone != null) cone.enabled = settings.Volumetrics;
        }

        private void ClearCones()
        {
            foreach (var cone in cones)
                if (cone != null) Destroy(cone.gameObject);
            cones.Clear();
        }

        private void EnsureAssets()
        {
            if (coneMaterial == null)
            {
                var shader = Shader.Find("Afareet/VolumetricCone");
                if (shader != null)
                    coneMaterial = new Material(shader) { name = "AfareetVolumetricCone" };
            }
            if (coneMesh == null) coneMesh = BuildConeMesh(20);
        }

        /// <summary>Open cone, apex at origin, opening downward (-Y), UV.y = height fade.</summary>
        public static Mesh BuildConeMesh(int segments)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                verts.Add(Vector3.zero); uvs.Add(new Vector2(i / (float)segments, 1f));
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, -1f, Mathf.Sin(a) * 0.5f));
                uvs.Add(new Vector2(i / (float)segments, 0f));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
            var mesh = new Mesh { name = "AfareetVolumetricCone" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            ClearCones();
            if (coneMaterial != null) Destroy(coneMaterial);
            if (coneMesh != null) Destroy(coneMesh);
        }
    }
}
