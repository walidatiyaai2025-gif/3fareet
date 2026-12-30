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
        // G95: the cone shader peaks at _Color.a * 0.16 additive.
        // The old alpha chain (tier x grade x neon ~= 0.48 on High)
        // peaked at ~0.08 — invisible. ConeGain lifts the apex to
        // ~0.25 additive with height/base/near fades intact, so
        // shafts read under streetlights without becoming fog walls.
        private const float ConeGain = 3.2f;
        private const float ConeAlphaCap = 1.6f;
        // Low tier: volumetrics reduced, not removed (6 nearest
        // lamps, dimmer) even though the tier policy ships them off.
        private const int LowTierMaxCones = 6;
        private const float LowTierIntensity = 0.30f;

        private readonly List<MeshRenderer> cones = new List<MeshRenderer>();
        private AdvancedGraphicsSettings settings;
        private bool effectiveEnabled;
        private int effectiveMaxCones;
        private float effectiveIntensity;
        private Material coneMaterial;
        private Mesh coneMesh;

        public void Configure(AdvancedGraphicsSettings s)
        {
            settings = s;
            effectiveEnabled = s.Volumetrics ||
                MobileRenderQualityController.CurrentTier == MobileRenderTier.Low;
            effectiveMaxCones = s.Volumetrics
                ? s.MaxVolumetricCones : LowTierMaxCones;
            effectiveIntensity = s.Volumetrics
                ? s.VolumetricIntensity : LowTierIntensity;
            ApplyVisibility();
        }

        public void Refresh()
        {
            ClearCones();
            if (!effectiveEnabled) return;
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            var candidates = new List<Light>();
            foreach (var light in lights)
            {
                if (!light.enabled || light.intensity <= 0.05f) continue;
                if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                // Streetlight shafts only: lamps sit high; vehicle
                // underglow/headlight accents sit low and would draw
                // downward cones through the car.
                if (light.transform.position.y < 2.5f) continue;
                if (IsVehicleLight(light)) continue;
                candidates.Add(light);
            }
            candidates.Sort((a, b) =>
                (a.transform.position - camPos).sqrMagnitude.CompareTo(
                    (b.transform.position - camPos).sqrMagnitude));
            int count = Mathf.Min(candidates.Count, effectiveMaxCones);
            for (int i = 0; i < count; i++)
            {
                var light = candidates[i];
                // Tighter than the light pool: a shaft, not a wall.
                float radius = Mathf.Clamp(light.range * 0.32f, 1.0f, 4.2f);
                float height = Mathf.Clamp(light.range * 0.75f, 2.5f, 9.5f);
                // FPS guardrail step >= 4 halves volumetric cost
                // (FpsGuardrailPolicy ladder); global set by the
                // quality controller, 0 when the ladder is idle.
                var guardrailTrim =
                    Shader.GetGlobalFloat("_AfareetGuardrailStep") >= 4f
                        ? 0.5f : 1f;
                AddCone(light.transform.position, Vector3.down, radius, height,
                    light.color, Mathf.Min(ConeAlphaCap,
                        effectiveIntensity * ConeGain *
                        guardrailTrim * Mathf.Clamp01(light.intensity)));
            }
        }

        public MeshRenderer AddCone(Vector3 origin, Vector3 direction,
            float radius, float height, Color color, float intensity)
        {
            EnsureAssets();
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
                if (cone != null) cone.enabled = effectiveEnabled;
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

        private static bool IsVehicleLight(Light light)
        {
            for (var node = light.transform; node != null; node = node.parent)
            {
                if (node.name.StartsWith("PLAYER HERO") ||
                    node.name.StartsWith("RIVAL "))
                    return true;
            }
            return false;
        }

        private void OnDestroy() => ClearCones();
    }
}
