using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Afareet.Rendering.NeonNight;

namespace Afareet.Rendering
{
    /// <summary>
    /// U3D-LGT-001/002/003 runtime applier. Self-installing like the other
    /// runtime passes so no bootstrap/scene wiring is needed:
    /// - trilight ambient + restrained fog + reflection intensity replace the
    ///   single flat ambient wash (bright/medium/dark hierarchy, see policy);
    /// - the moon key gets contact-friendly shadow bias;
    /// - non-vehicle practical point/spot lights are budgeted per quality
    ///   tier (nearest/strongest enabled, top set per-pixel, rest vertex,
    ///   far set disabled) instead of every lamp costing every frame;
    /// - pooled blob contact shadows ground the player and rivals.
    /// Vehicle lights and practical intensities are never written here, so
    /// CairoAmbientPulse and vehicle presentation keep owning those values.
    /// </summary>
    public sealed class CairoNightLightingPass : MonoBehaviour
    {
        private const float RefreshIntervalSeconds = 0.5f;
        private const int MaxContactShadows = 8;
        private const float ContactShadowWidthMeters = 2.6f;
        private const float ContactShadowLengthMeters = 5.2f;

        private readonly List<Light> practicals = new List<Light>();
        private readonly List<PracticalLightCandidate> candidates = new List<PracticalLightCandidate>();
        private readonly List<Transform> vehicles = new List<Transform>();
        private readonly List<ContactShadow> contactShadows = new List<ContactShadow>();
        private readonly RaycastHit[] groundHits = new RaycastHit[16];

        private float refreshTimer;
        private float practicalRescanTimer;
        private bool vehiclesResolved;
        private bool hierarchyApplied;
        private bool logged;
        private Mesh quadMesh;
        private Texture2D blobTexture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CairoNightLightingPass>() != null) return;
            var host = new GameObject("AFAREET CAIRO NIGHT LIGHTING");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoNightLightingPass>();
        }

        private void Update()
        {
            refreshTimer -= Time.unscaledDeltaTime;
            if (refreshTimer <= 0f)
            {
                refreshTimer = RefreshIntervalSeconds;
                ApplyHierarchy();
                BudgetPracticals();
                RefreshVehicles();
            }

            UpdateContactShadows();
        }

        private void ApplyHierarchy()
        {
            var h = CairoNightLightingPolicy.Hierarchy;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(h.AmbientSkyR, h.AmbientSkyG, h.AmbientSkyB);
            RenderSettings.ambientEquatorColor = new Color(h.AmbientEquatorR, h.AmbientEquatorG, h.AmbientEquatorB);
            RenderSettings.ambientGroundColor = new Color(h.AmbientGroundR, h.AmbientGroundG, h.AmbientGroundB);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = h.ReflectionIntensity;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            // Convergence wiring: this applier stays the single fog
            // owner, but consumes the per-stage neon-night fog values
            // (the _NeonNightFog* globals' source) when that pass is
            // installed, instead of the one hierarchy fog for all
            // stages. Hierarchy fog remains the pre-install fallback.
            if (NeonNightBootstrap.Instance != null)
            {
                var neon = NeonNightBootstrap.Current;
                RenderSettings.fogColor =
                    new Color(neon.FogR, neon.FogG, neon.FogB);
                RenderSettings.fogDensity = neon.FogDensity;
            }
            else
            {
                RenderSettings.fogColor = new Color(h.FogR, h.FogG, h.FogB);
                RenderSettings.fogDensity = h.FogDensity;
            }

            // Night sky is deep blue city glow, not the near-black clear
            // colour the bootstrap shipped with.
            var mainCamera = Camera.main;
            if (mainCamera != null)
                mainCamera.backgroundColor = new Color(h.SkyR, h.SkyG, h.SkyB);

            var moonObject = GameObject.Find("Moon Light");
            var moon = moonObject != null ? moonObject.GetComponent<Light>() : null;
            if (moon != null && moon.type == LightType.Directional)
            {
                moon.color = new Color(h.MoonR, h.MoonG, h.MoonB);
                moon.intensity = h.MoonIntensity;
                moon.shadows = LightShadows.Soft;
                // Contact-friendly: enough normal bias to stop acne on the
                // crowned road, small enough to keep tyres planted visually.
                moon.shadowBias = 0.02f;
                moon.shadowNormalBias = 0.25f;
                moon.shadowNearPlane = 0.5f;
            }

            hierarchyApplied = true;
        }

        private void BudgetPracticals()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var cameraPosition = camera.transform.position;
            var budget = CairoNightLightingPolicy.BudgetFor(MobileRenderQualityController.CurrentTier);

            // Cache the practical list; only distances change between
            // refreshes. Rescan periodically for late-spawned lights
            // instead of allocating a full scene scan at 2 Hz forever.
            practicalRescanTimer -= RefreshIntervalSeconds;
            if (practicals.Count == 0 || practicalRescanTimer <= 0f)
            {
                practicalRescanTimer = 5f;
                practicals.Clear();
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light == null) continue;
                    if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                    if (IsVehicleLight(light)) continue;
                    practicals.Add(light);
                }
            }

            candidates.Clear();
            for (var i = practicals.Count - 1; i >= 0; i--)
            {
                var light = practicals[i];
                if (light == null)
                {
                    practicals.RemoveAt(i);
                    continue;
                }
                candidates.Add(new PracticalLightCandidate(
                    EntityId.ToULong(light.GetEntityId()),
                    Vector3.Distance(cameraPosition, light.transform.position),
                    light.intensity,
                    light.range));
            }

            var selected = CairoNightLightingPolicy.SelectEnabled(candidates, budget);
            var selectedSet = new HashSet<ulong>(selected);
            foreach (var light in practicals)
            {
                var id = EntityId.ToULong(light.GetEntityId());
                if (!selectedSet.Contains(id))
                {
                    light.enabled = false;
                    continue;
                }

                light.enabled = true;
                light.shadows = LightShadows.None;
                // Reserve one per-pixel slot for the hero underglow/nitro
                // glow (Auto vehicle lights); the rest of the enabled
                // practicals render as vertex lights, which the custom
                // shaders now evaluate via Shade4PointLights.
                var pixelCap = System.Math.Max(1, budget.MaxPixel - 1);
                light.renderMode = selected.IndexOf(id) < pixelCap
                    ? LightRenderMode.ForcePixel
                    : LightRenderMode.ForceVertex;
            }

            if (!logged && hierarchyApplied)
            {
                logged = true;
                Debug.Log(
                    $"AFAREET_U3D_LGT002_NIGHT_LIGHTING_ACTIVE tier={MobileRenderQualityController.CurrentTier} " +
                    $"practicals={practicals.Count} enabled={selected.Count} pixelCap={budget.MaxPixel} " +
                    $"cull={budget.CullDistanceMeters:0}m verified=false");
            }
        }

        private void RefreshVehicles()
        {
            // Vehicles are fixed after bootstrap (hero + 3 rivals): resolve
            // once by name instead of scanning every Transform at 2 Hz.
            if (!vehiclesResolved)
            {
                vehicles.Clear();
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero != null) vehicles.Add(hero.transform);
                for (var i = 1; i <= 3; i++)
                {
                    var rival = GameObject.Find($"RIVAL {i}");
                    if (rival != null) vehicles.Add(rival.transform);
                }
                vehiclesResolved = vehicles.Count >= 4;
            }

            while (contactShadows.Count < vehicles.Count)
                contactShadows.Add(CreateContactShadow(contactShadows.Count));
        }

        private void UpdateContactShadows()
        {
            for (var i = 0; i < contactShadows.Count; i++)
            {
                var shadow = contactShadows[i];
                if (i >= vehicles.Count || vehicles[i] == null)
                {
                    shadow.Renderer.enabled = false;
                    continue;
                }

                var vehicle = vehicles[i];
                if (!TryGroundHeight(vehicle, out var groundY))
                {
                    shadow.Renderer.enabled = false;
                    continue;
                }

                var height = Mathf.Max(0f, vehicle.position.y - groundY);
                var alpha = CairoNightLightingPolicy.ContactShadowAlpha(height);
                if (alpha <= 0.001f)
                {
                    shadow.Renderer.enabled = false;
                    continue;
                }

                var scale = CairoNightLightingPolicy.ContactShadowScale(height);
                if (shadow.Material == null)
                {
                    shadow.Renderer.enabled = false;
                    continue;
                }
                shadow.Renderer.enabled = true;
                shadow.Root.position = new Vector3(vehicle.position.x, groundY + 0.03f, vehicle.position.z);
                shadow.Root.rotation = Quaternion.Euler(0f, vehicle.eulerAngles.y, 0f);
                shadow.Root.localScale = new Vector3(
                    ContactShadowWidthMeters * scale, 1f, ContactShadowLengthMeters * scale);
                var color = shadow.Material.color;
                color.a = alpha;
                shadow.Material.color = color;
            }
        }

        private bool TryGroundHeight(Transform vehicle, out float groundY)
        {
            groundY = 0f;
            var origin = vehicle.position + Vector3.up * 3f;
            var hitCount = Physics.RaycastNonAlloc(
                origin, Vector3.down, groundHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            var bestDistance = float.MaxValue;
            var found = false;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = groundHits[i];
                if (hit.collider == null) continue;
                if (hit.transform.IsChildOf(vehicle)) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                groundY = hit.point.y;
                found = true;
            }

            return found;
        }

        private ContactShadow CreateContactShadow(int index)
        {
            quadMesh ??= BuildQuadMesh();
            blobTexture ??= BuildBlobTexture();

            var root = new GameObject($"AFAREET CONTACT SHADOW {index}");
            root.transform.SetParent(transform, false);
            var filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = quadMesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            // Built-in shader may be stripped from the player build;
            // fall back to the always-included Resources soft-particle
            // shader (same _Color/_MainTex contract) before giving up
            // on contact shadows.
            var shader = Shader.Find("Sprites/Default")
                ?? Resources.Load<Shader>("AfareetSoftParticle");
            if (shader == null)
            {
                renderer.enabled = false;
                return new ContactShadow(root.transform, renderer, null);
            }
            var material = new Material(shader)
            {
                name = $"AFAREET_CONTACT_SHADOW_{index}",
                mainTexture = blobTexture,
                color = new Color(0f, 0f, 0f, CairoNightLightingPolicy.ContactShadowBaseAlpha),
                renderQueue = 3000
            };
            renderer.sharedMaterial = material;
            renderer.enabled = false;
            return new ContactShadow(root.transform, renderer, material);
        }

        private static Mesh BuildQuadMesh()
        {
            var mesh = new Mesh { name = "AFAREET_CONTACT_SHADOW_QUAD" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D BuildBlobTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "AFAREET_CONTACT_SHADOW_BLOB",
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x + 0.5f) / size * 2f - 1f;
                var dy = (y + 0.5f) / size * 2f - 1f;
                var falloff = Mathf.Clamp01(1f - (dx * dx + dy * dy));
                var alpha = (byte)Mathf.RoundToInt(255f * falloff * falloff);
                pixels[y * size + x] = new Color32(0, 0, 0, alpha);
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static bool IsVehicleLight(Light light)
        {
            // transform.root is AFAREET_RUNTIME for every runtime light, so
            // walk ancestors for the vehicle root name instead.
            for (var node = light.transform; node != null; node = node.parent)
            {
                if (node.name.StartsWith("PLAYER HERO") || node.name.StartsWith("RIVAL "))
                    return true;
            }

            return false;
        }

        private sealed class ContactShadow
        {
            public ContactShadow(Transform root, MeshRenderer renderer, Material material)
            {
                Root = root;
                Renderer = renderer;
                Material = material;
            }

            public Transform Root { get; }
            public MeshRenderer Renderer { get; }
            public Material Material { get; }
        }
    }
}
