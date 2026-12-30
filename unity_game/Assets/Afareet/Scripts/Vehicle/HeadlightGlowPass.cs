using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Headlight light cones + lamp glow sprites for hero and nearby rivals,
    /// plus a wet-road reflection streak under the car on wet/rain stages.
    /// No new real lights are added (the signature/underglow/lamp vertex
    /// lights already spend that budget); cones are additive shells with a
    /// view-angle fade and glow sprites are camera-facing quads, so the cost
    /// is a handful of transparent draws. Cone count is budgeted per tier
    /// (PostFxPolicy.HeadlightConeCars): hero first, then nearest rivals.
    /// Lamp positions match CarFactory's hero lamp contract
    /// (±0.56, 0.62, 2.25); taillight glow sits at the rear fascia.
    /// </summary>
    public sealed class HeadlightGlowPass : MonoBehaviour
    {
        private const string RenderQualityOverrideKey = "afareet.render_quality";
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeadlightGlowPass>() != null) return;
            var host = new GameObject("AFAREET HEADLIGHT GLOW PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<HeadlightGlowPass>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;

            var tier = VehicleVfxBudgetPolicy.TierFromOverride(
                PlayerPrefs.GetString(RenderQualityOverrideKey, string.Empty),
                VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(SystemInfo.systemMemorySize));
            var coneBudget = PostFxPolicy.BudgetForTier(tier, false).HeadlightConeCars;

            var camera = Camera.main;
            var cars = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            var ranked = new List<ArcadeCarController>(cars);
            ranked.Sort((a, b) =>
            {
                var heroA = a.CompareTag("Player") ? 0 : 1;
                var heroB = b.CompareTag("Player") ? 0 : 1;
                if (heroA != heroB) return heroA - heroB;
                if (camera == null) return 0;
                var da = (a.transform.position - camera.transform.position).sqrMagnitude;
                var db = (b.transform.position - camera.transform.position).sqrMagnitude;
                return da.CompareTo(db);
            });

            for (var i = 0; i < ranked.Count; i++)
            {
                var glow = ranked[i].GetComponent<VehicleHeadlightGlow>();
                if (glow == null)
                    glow = ranked[i].gameObject.AddComponent<VehicleHeadlightGlow>();
                var near = camera == null ||
                           (ranked[i].transform.position - camera.transform.position).sqrMagnitude < 70f * 70f;
                glow.SetConesEnabled(i < coneBudget && near);
            }
        }
    }

    public sealed class VehicleHeadlightGlow : MonoBehaviour
    {
        private static Mesh coneMesh;
        private static Mesh quadMesh;

        private ArcadeCarController car;
        private MeshRenderer leftCone;
        private MeshRenderer rightCone;
        private Transform leftGlow;
        private Transform rightGlow;
        private Transform leftTailGlow;
        private Transform rightTailGlow;
        private MeshRenderer wetStreak;
        private MaterialPropertyBlock block;
        private bool conesEnabled = true;
        private bool isHero;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            isHero = CompareTag("Player");
            block = new MaterialPropertyBlock();

            var lampColor = new Color(0.82f, 0.92f, 1f);
            leftCone = CreateCone("Headlight Cone Left", new Vector3(-0.56f, 0.62f, 2.25f), lampColor);
            rightCone = CreateCone("Headlight Cone Right", new Vector3(0.56f, 0.62f, 2.25f), lampColor);
            leftGlow = CreateGlow("Headlight Glow Left", new Vector3(-0.56f, 0.62f, 2.32f),
                lampColor, 0.85f);
            rightGlow = CreateGlow("Headlight Glow Right", new Vector3(0.56f, 0.62f, 2.32f),
                lampColor, 0.85f);
            var tailColor = new Color(1f, 0.10f, 0.16f);
            leftTailGlow = CreateGlow("Taillight Glow Left", new Vector3(-0.62f, 0.66f, -2.14f),
                tailColor, 0.62f);
            rightTailGlow = CreateGlow("Taillight Glow Right", new Vector3(0.62f, 0.66f, -2.14f),
                tailColor, 0.62f);

            wetStreak = CreateStreak();
        }

        public void SetConesEnabled(bool enabled)
        {
            conesEnabled = enabled;
            if (leftCone != null) leftCone.enabled = enabled;
            if (rightCone != null) rightCone.enabled = enabled;
        }

        private void LateUpdate()
        {
            var camera = Camera.main;
            if (camera == null) return;
            Billboard(leftGlow, camera);
            Billboard(rightGlow, camera);
            Billboard(leftTailGlow, camera);
            Billboard(rightTailGlow, camera);

            // Brake lights flare; headlights steady. Wet streak appears on
            // wet/rain stages and stretches with speed.
            var braking = car != null && car.CurrentBrakeInput;
            SetGlowIntensity(leftTailGlow, braking ? 1.6f : 0.75f);
            SetGlowIntensity(rightTailGlow, braking ? 1.6f : 0.75f);

            var wet = AfareetPostFxPass.CurrentWeather != AfareetWeather.Dry;
            if (wetStreak != null)
            {
                wetStreak.enabled = wet && conesEnabled;
                if (wetStreak.enabled)
                {
                    var speed01 = car != null ? Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 160f) : 0f;
                    wetStreak.transform.localScale = new Vector3(
                        2.6f, 7f + speed01 * 6f, 1f);
                    SetBlock(wetStreak, new Color(0.55f, 0.75f, 1f), 0.16f + speed01 * 0.14f);
                }
            }
        }

        private static void Billboard(Transform glow, Camera camera)
        {
            if (glow == null) return;
            glow.rotation = Quaternion.LookRotation(
                glow.position - camera.transform.position, Vector3.up);
        }

        private void SetGlowIntensity(Transform glow, float intensity)
        {
            if (glow == null) return;
            var renderer = glow.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            renderer.GetPropertyBlock(block);
            block.SetFloat("_Intensity", intensity);
            renderer.SetPropertyBlock(block);
        }

        private void SetBlock(MeshRenderer renderer, Color color, float intensity)
        {
            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", color);
            block.SetFloat("_Intensity", intensity);
            renderer.SetPropertyBlock(block);
        }

        private MeshRenderer CreateCone(string name, Vector3 localPosition, Color color)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            host.transform.localPosition = localPosition;
            // Slight downward aim so the cone pool lands on the road.
            host.transform.localRotation = Quaternion.Euler(4.5f, 0f, 0f);
            host.transform.localScale = new Vector3(1f, 1f, isHero ? 11f : 9f);
            var filter = host.AddComponent<MeshFilter>();
            filter.sharedMesh = ConeMesh();
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = VfxMaterials.LightCone();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetBlock(renderer, color, isHero ? 0.34f : 0.26f);
            return renderer;
        }

        private Transform CreateGlow(string name, Vector3 localPosition, Color color, float size)
        {
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            host.transform.localPosition = localPosition;
            host.transform.localScale = new Vector3(size, size, 1f);
            var filter = host.AddComponent<MeshFilter>();
            filter.sharedMesh = QuadMesh();
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = VfxMaterials.GlowSprite();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetBlock(renderer, color, 0.9f);
            return host.transform;
        }

        private MeshRenderer CreateStreak()
        {
            var host = new GameObject("Wet Road Reflection Streak");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = new Vector3(0f, 0.04f, 1.2f);
            host.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var filter = host.AddComponent<MeshFilter>();
            filter.sharedMesh = QuadMesh();
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = VfxMaterials.GlowSprite();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>Open cone along +Z: apex at origin (uv.y=0), base radius
        /// 1.55 at z=1 (uv.y=1); length comes from the host scale.</summary>
        private static Mesh ConeMesh()
        {
            if (coneMesh != null) return coneMesh;
            const int segments = 18;
            const float baseRadius = 0.16f; // x host z-scale keeps the pool sane
            var vertices = new Vector3[segments * 2 + 1];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            vertices[0] = Vector3.zero;
            normals[0] = Vector3.forward;
            uvs[0] = new Vector2(0.5f, 0f);
            for (var i = 0; i < segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                // Two rings (mid + base) so the length fade is smooth.
                vertices[1 + i] = dir * baseRadius * 5.5f + Vector3.forward * 0.5f;
                normals[1 + i] = dir;
                uvs[1 + i] = new Vector2(i / (float)segments, 0.5f);
                vertices[1 + segments + i] = dir * baseRadius * 11f + Vector3.forward;
                normals[1 + segments + i] = dir;
                uvs[1 + segments + i] = new Vector2(i / (float)segments, 1f);
            }
            var indices = new int[segments * 9];
            var t = 0;
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                indices[t++] = 0;
                indices[t++] = 1 + next;
                indices[t++] = 1 + i;
                indices[t++] = 1 + i;
                indices[t++] = 1 + next;
                indices[t++] = 1 + segments + next;
                indices[t++] = 1 + i;
                indices[t++] = 1 + segments + next;
                indices[t++] = 1 + segments + i;
            }
            coneMesh = new Mesh { name = "AFAREET_HEADLIGHT_CONE" };
            coneMesh.vertices = vertices;
            coneMesh.normals = normals;
            coneMesh.uv = uvs;
            coneMesh.SetIndices(indices, MeshTopology.Triangles, 0);
            coneMesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(4f, 4f, 1.2f));
            return coneMesh;
        }

        private static Mesh QuadMesh()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "AFAREET_GLOW_QUAD" };
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            quadMesh.normals = new[]
                { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            quadMesh.uv = new[]
                { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            quadMesh.SetIndices(new[] { 0, 2, 1, 2, 3, 1 }, MeshTopology.Triangles, 0);
            quadMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return quadMesh;
        }
    }
}
