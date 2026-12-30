using UnityEngine;

namespace Afareet.Rendering.NeonNight
{
    /// <summary>
    /// Skyline glow layer: one inverted cylinder (1 draw call, also on
    /// Low at reduced intensity) that follows the camera in XZ and
    /// renders the city-light horizon — blue haze band, warm sodium
    /// core, procedural distant window sparkle — behind the real
    /// buildings, so the skyline never falls to pitch black between
    /// facades. Radius sits inside typical far planes; depth write off,
    /// rendered early so geometry overdraws it.
    /// </summary>
    public sealed class NeonSkylineGlow : MonoBehaviour
    {
        // G95: radius must sit INSIDE the Low far clip (env detail
        // 240m; Mid 340m). At 340m the dome was clipped away on
        // Low/Mid, leaving the flat clear-colour sky. 205m keeps it
        // on every tier; base dropped to -34m so the orange horizon
        // band sits at eye level (uv.y ~0.17) instead of below the
        // road, and 185m height carries the teal gradient overhead.
        private const float Radius = 205f;
        private const float Height = 185f;
        private const float BaseY = -34f;
        private Transform dome;
        private Material material;
        private NeonNightSettings settings;
        private bool configured;

        public void Configure(NeonNightSettings s)
        {
            settings = s;
            configured = true;
            EnsureDome();
            if (material != null)
            {
                // Boosted so the horizon actually glows orange/teal
                // against the silhouettes (was ~0.24 peak, washed).
                material.SetFloat("_GlowIntensity",
                    Mathf.Min(1.6f, s.SkylineGlow * 1.45f));
                var fog = CairoNightLightingPolicy.FogForStage(
                    NeonNightBootstrap.Instance != null
                        ? NeonNightBootstrap.Instance.StageId : "cairo_night");
                material.SetColor("_FogColor",
                    new Color(fog.R * 1.25f, fog.G * 1.25f, fog.B * 1.25f, 1f));
            }
            if (dome != null)
                dome.gameObject.SetActive(s.SkylineGlow > 0.02f);
        }

        private void EnsureDome()
        {
            if (dome != null) return;
            var shader = Shader.Find("Afareet/NeonNightSkyline") ??
                         Resources.Load<Shader>("NeonNightSkyline");
            if (shader == null) return;
            material = new Material(shader) { name = "NeonNightSkyline" };
            var go = new GameObject("NeonSkylineGlow");
            go.transform.SetParent(transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildCylinder(64);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            dome = go.transform;
        }

        private static Mesh BuildCylinder(int segments)
        {
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float x = Mathf.Cos(a) * Radius;
                float z = Mathf.Sin(a) * Radius;
                vertices[i * 2] = new Vector3(x, BaseY, z);
                vertices[i * 2 + 1] = new Vector3(x, Height, z);
                uv[i * 2] = new Vector2(i / (float)segments, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
            }
            for (int i = 0; i < segments; i++)
            {
                int b = i * 2, t = i * 6;
                // Inward-facing winding (viewed from inside).
                triangles[t] = b; triangles[t + 1] = b + 1; triangles[t + 2] = b + 2;
                triangles[t + 3] = b + 1; triangles[t + 4] = b + 3; triangles[t + 5] = b + 2;
            }
            var mesh = new Mesh { name = "NeonSkylineCylinder" };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero,
                new Vector3(Radius * 2f, Height * 2f, Radius * 2f));
            return mesh;
        }

        private void LateUpdate()
        {
            if (!configured || dome == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            var p = cam.transform.position;
            dome.position = new Vector3(p.x, 0f, p.z);
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
