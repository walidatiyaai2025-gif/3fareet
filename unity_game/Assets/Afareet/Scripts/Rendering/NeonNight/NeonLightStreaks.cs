using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Rendering.NeonNight
{
    /// <summary>
    /// Two pooled additive sets pinned to the nearest practical
    /// point/spot lights, sign/lamp colour + position:
    /// 1) ground reflection streaks — flat quads on the wet asphalt
    ///    stretched toward the camera, always on; concept streaks at
    ///    standstill, on Low they are the only reflection cue;
    /// 2) camera-facing speed smears above 45 kph.
    /// One shared material; per-streak colour via MaterialPropertyBlock.
    /// </summary>
    public sealed class NeonLightStreaks : MonoBehaviour
    {
        private NeonNightSettings settings;
        private bool configured;
        private readonly List<Light> lamps = new List<Light>();
        private readonly List<MeshRenderer> pool = new List<MeshRenderer>();
        private readonly List<Transform> poolTransforms = new List<Transform>();
        private readonly List<MeshRenderer> groundPool = new List<MeshRenderer>();
        private readonly List<Transform> groundTransforms = new List<Transform>();
        private Mesh groundMesh;
        private Material streakMaterial;
        private Mesh quadMesh;
        private float rescanTimer;
        private Vector3 lastCameraPos;
        private float smoothedKph;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        public void Configure(NeonNightSettings s)
        {
            settings = s;
            configured = true;
            EnsurePool(s.StreakMax);
        }

        private void EnsurePool(int count)
        {
            if (count <= 0)
            {
                foreach (var r in pool) if (r != null) r.enabled = false;
                foreach (var r in groundPool) if (r != null) r.enabled = false;
                return;
            }
            if (streakMaterial == null)
            {
                var shader = Shader.Find("Afareet/NeonNightStreak") ??
                             Resources.Load<Shader>("NeonNightStreak");
                if (shader == null) return;
                streakMaterial = new Material(shader) { name = "NeonNightStreak" };
                quadMesh = BuildQuad();
                groundMesh = BuildGroundQuad();
            }
            while (pool.Count < count)
            {
                var go = new GameObject("NeonStreak" + pool.Count);
                go.transform.SetParent(transform, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = quadMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = streakMaterial;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                pool.Add(renderer);
                poolTransforms.Add(go.transform);
            }
            while (groundPool.Count < count)
            {
                var go = new GameObject("NeonGroundStreak" + groundPool.Count);
                go.transform.SetParent(transform, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = groundMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = streakMaterial;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                groundPool.Add(renderer);
                groundTransforms.Add(go.transform);
            }
        }

        // Flat quad, length along +Z, uv.x along length so the streak
        // shader's long falloff runs toward the camera.
        private static Mesh BuildGroundQuad()
        {
            var mesh = new Mesh { name = "NeonGroundStreakQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(1f, 0f), new Vector2(1f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "NeonStreakQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private void LateUpdate()
        {
            if (!configured || settings.StreakMax <= 0 || pool.Count == 0)
                return;
            var cam = Camera.main;
            if (cam == null) return;

            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            float kph = Vector3.Distance(cam.transform.position, lastCameraPos)
                        / dt * 3.6f;
            lastCameraPos = cam.transform.position;
            // Camera teleports (race reset) must not spike streaks.
            smoothedKph = Mathf.Lerp(smoothedKph,
                Mathf.Min(kph, 220f), 1f - Mathf.Exp(-dt * 6f));

            float length = NeonNightPolicy.StreakLengthMeters(smoothedKph, settings);
            float alpha = NeonNightPolicy.StreakAlpha(smoothedKph, settings);
            bool speedSmear = length > 0.01f && alpha > 0.01f;

            rescanTimer -= dt;
            if (rescanTimer <= 0f)
            {
                rescanTimer = 0.5f;
                RescanLamps(cam.transform.position);
            }

            int active = Mathf.Min(pool.Count, lamps.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                var renderer = pool[i];
                if (renderer == null) continue;
                if (i >= active || lamps[i] == null || !lamps[i].enabled)
                {
                    renderer.enabled = false;
                    if (i < groundPool.Count && groundPool[i] != null)
                        groundPool[i].enabled = false;
                    continue;
                }
                var lamp = lamps[i];
                var t = poolTransforms[i];
                t.position = lamp.transform.position;
                // Billboard with screen-horizontal stretch: the classic
                // night-street smear as lamps whip past.
                t.rotation = cam.transform.rotation;
                float dist = Vector3.Distance(
                    cam.transform.position, lamp.transform.position);
                float fade = Mathf.Clamp01(1f - dist / 90f);
                t.localScale = new Vector3(
                    0.6f + length, 0.18f + length * 0.03f, 1f);
                Color c = lamp.color;
                block.SetColor("_Color",
                    new Color(c.r, c.g, c.b, alpha * fade * 0.85f));
                renderer.SetPropertyBlock(block);
                renderer.enabled = speedSmear && fade > 0.02f;

                // Ground streak: from the lamp/sign base stretched
                // toward the camera on the asphalt (y just above road).
                if (i < groundPool.Count && groundPool[i] != null)
                {
                    var gt = groundTransforms[i];
                    Vector3 toCam = cam.transform.position - lamp.transform.position;
                    toCam.y = 0f;
                    float groundLen = NeonNightPolicy.GroundStreakLengthMeters(settings);
                    float groundAlpha = NeonNightPolicy.GroundStreakAlpha(settings, dist);
                    if (toCam.sqrMagnitude > 0.01f && groundAlpha > 0.01f)
                    {
                        toCam.Normalize();
                        Vector3 basePos = lamp.transform.position;
                        gt.position = new Vector3(basePos.x, 0.04f, basePos.z)
                            + toCam * (groundLen * 0.32f);
                        gt.rotation = Quaternion.LookRotation(toCam, Vector3.up);
                        gt.localScale = new Vector3(
                            0.9f + dist * 0.012f, 1f, groundLen);
                        block.SetColor("_Color",
                            new Color(c.r, c.g, c.b, groundAlpha));
                        groundPool[i].SetPropertyBlock(block);
                        groundPool[i].enabled = true;
                    }
                    else groundPool[i].enabled = false;
                }
            }
        }

        private void RescanLamps(Vector3 cameraPos)
        {
            lamps.Clear();
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light == null || !light.enabled) continue;
                if (light.type != LightType.Point && light.type != LightType.Spot)
                    continue;
                lamps.Add(light);
            }
            lamps.Sort((a, b) =>
                Vector3.Distance(cameraPos, a.transform.position).CompareTo(
                    Vector3.Distance(cameraPos, b.transform.position)));
            if (lamps.Count > settings.StreakMax)
                lamps.RemoveRange(settings.StreakMax,
                    lamps.Count - settings.StreakMax);
        }

        private void OnDestroy()
        {
            if (streakMaterial != null) Destroy(streakMaterial);
            if (quadMesh != null) Destroy(quadMesh);
            if (groundMesh != null) Destroy(groundMesh);
        }
    }
}
