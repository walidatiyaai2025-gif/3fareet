using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
        private readonly List<ulong> selected = new List<ulong>();
        private readonly List<(ulong id, float score)> scoredScratch =
            new List<(ulong id, float score)>();
        private readonly Dictionary<ulong, int> selectedRank = new Dictionary<ulong, int>();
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
        private Cubemap reflectionCubemap;
        private int reflectionCubemapSize;
        private Light moonLight;
        private int moonLookupRetryFrames;

        private static string stageId;

        /// <summary>Integrator hook, mirroring AfareetPostFxPass.SetStageId:
        /// call beside it at race start. Stages with their own atmosphere
        /// applier (downtown/nile_corniche/giza) then own ambient/fog/moon
        /// colour and this pass stops rewriting them; practical budget,
        /// shadow corridor, probes and contact shadows stay universal.
        /// Never called = hero cairo_night behaviour, as before Q4.</summary>
        public static void SetStageId(string id) =>
            stageId = string.IsNullOrWhiteSpace(id) ? null : id.Trim().ToLowerInvariant();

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
                if (CairoNightLightingPolicy.OwnsHierarchyFor(stageId))
                    ApplyHierarchy();
                ApplyShadowCorridor();
                ApplyReflectionProbe();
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
            RenderSettings.fogColor = new Color(h.FogR, h.FogG, h.FogB);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = h.FogDensity;

            // Night sky is deep blue city glow, not the near-black clear
            // colour the bootstrap shipped with.
            var mainCamera = Camera.main;
            if (mainCamera != null)
                mainCamera.backgroundColor = new Color(h.SkyR, h.SkyG, h.SkyB);

            var moon = ResolveMoon();
            if (moon != null)
            {
                moon.color = new Color(h.MoonR, h.MoonG, h.MoonB);
                moon.intensity = h.MoonIntensity;
            }

            hierarchyApplied = true;
        }

        private Light ResolveMoon()
        {
            if (moonLight != null) return moonLight;
            if (--moonLookupRetryFrames > 0) return null;
            moonLookupRetryFrames = 4; // ~2 s at the 0.5 s refresh cadence
            var moonObject = GameObject.Find("Moon Light");
            var light = moonObject != null ? moonObject.GetComponent<Light>() : null;
            moonLight = light != null && light.type == LightType.Directional ? light : null;
            return moonLight;
        }

        /// <summary>Universal (every stage): corridor cascade splits +
        /// moon shadow bias/type by tier. Distance/cascades/resolution
        /// stay owned by MobileRenderQualityController's tier config —
        /// this pass never rewrites them, so the two cannot fight.</summary>
        private void ApplyShadowCorridor()
        {
            var corridor = CairoNightLightingPolicy.ShadowCorridorFor(
                MobileRenderQualityController.CurrentTier);
            if (corridor.Cascades == 2)
                QualitySettings.shadowCascade2Split = corridor.Split2;
            else if (corridor.Cascades == 4)
                QualitySettings.shadowCascade4Split = new Vector3(
                    corridor.Split4X, corridor.Split4Y, corridor.Split4Z);
            QualitySettings.shadowNearPlaneOffset = corridor.NearPlaneOffset;

            var moon = ResolveMoon();
            if (moon == null) return;
            // Tier-honest: Low config is hard shadows / no cascades;
            // claiming Soft there was decoration the quality settings
            // silently overrode.
            moon.shadows = corridor.SoftShadows ? LightShadows.Soft : LightShadows.Hard;
            // Contact-friendly: enough normal bias to stop acne on the
            // crowned road, small enough to keep tyres planted visually;
            // coarser Low map needs more.
            moon.shadowBias = corridor.Bias;
            moon.shadowNormalBias = corridor.NormalBias;
            moon.shadowNearPlane = 0.5f;
        }

        /// <summary>One procedural gradient cubemap as the custom default
        /// reflection (navy zenith, gold-violet horizon, dark ground):
        /// the runtime-built scene has no reflection/light probes, so
        /// this is the honest env-specular source for hero paint and
        /// wet-look PBR. Built once per tier size, never per frame.</summary>
        private void ApplyReflectionProbe()
        {
            var size = CairoNightLightingPolicy.ProbeFor(
                MobileRenderQualityController.CurrentTier).CubemapSize;
            if (reflectionCubemap == null || reflectionCubemapSize != size)
            {
                if (reflectionCubemap != null) Destroy(reflectionCubemap);
                reflectionCubemap = BuildReflectionCubemap(size);
                reflectionCubemapSize = size;
            }
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflectionCubemap;
            RenderSettings.reflectionBounces = 1;
            if (CairoNightLightingPolicy.OwnsHierarchyFor(stageId))
                RenderSettings.reflectionIntensity =
                    CairoNightLightingPolicy.Hierarchy.ReflectionIntensity;
        }

        private static Cubemap BuildReflectionCubemap(int size)
        {
            var cubemap = new Cubemap(size, TextureFormat.RGBA32, true)
            {
                name = "AFAREET_CAIRO_NIGHT_REFLECTION"
            };
            var zenith = new Color(
                CairoNightLightingPolicy.ZenithR,
                CairoNightLightingPolicy.ZenithG,
                CairoNightLightingPolicy.ZenithB);
            var horizon = new Color(
                CairoNightLightingPolicy.HorizonR,
                CairoNightLightingPolicy.HorizonG,
                CairoNightLightingPolicy.HorizonB);
            var gold = new Color(
                CairoNightLightingPolicy.GoldPracticalR,
                CairoNightLightingPolicy.GoldPracticalG,
                CairoNightLightingPolicy.GoldPracticalB);
            var ground = new Color(0.05f, 0.04f, 0.05f);
            var pixels = new Color[size * size];
            for (var face = 0; face < 6; face++)
            {
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size * 2f - 1f;
                    var v = (y + 0.5f) / size * 2f - 1f;
                    var dir = FaceDirection((CubemapFace)face, u, v).normalized;
                    Color color;
                    if (dir.y >= 0f)
                    {
                        color = Color.Lerp(horizon, zenith,
                            Mathf.Pow(Mathf.Clamp01(dir.y), 0.6f));
                        // Warm city-glow lobe low on one horizon side:
                        // gold practicals reflect in paint, not flat violet.
                        var glow = Mathf.Pow(Mathf.Clamp01(-dir.z), 3f) *
                                   Mathf.Pow(1f - Mathf.Clamp01(dir.y), 4f);
                        color = Color.Lerp(color, gold * 0.55f, glow * 0.6f);
                    }
                    else
                    {
                        color = Color.Lerp(horizon, ground,
                            Mathf.Clamp01(-dir.y * 2.5f));
                    }
                    pixels[y * size + x] = color;
                }
                cubemap.SetPixels(pixels, (CubemapFace)face);
            }
            cubemap.Apply(true);
            return cubemap;
        }

        private static Vector3 FaceDirection(CubemapFace face, float u, float v) => face switch
        {
            CubemapFace.PositiveX => new Vector3(1f, -v, -u),
            CubemapFace.NegativeX => new Vector3(-1f, -v, u),
            CubemapFace.PositiveY => new Vector3(u, 1f, v),
            CubemapFace.NegativeY => new Vector3(u, -1f, -v),
            CubemapFace.PositiveZ => new Vector3(u, -v, 1f),
            _ => new Vector3(-u, -v, -1f)
        };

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

            CairoNightLightingPolicy.SelectEnabledInto(
                candidates, budget, selected, scoredScratch);
            selectedRank.Clear();
            for (var i = 0; i < selected.Count; i++) selectedRank[selected[i]] = i;
            // Reserve one per-pixel slot for the hero underglow/nitro
            // glow (Auto vehicle lights); the rest of the enabled
            // practicals render as vertex lights, which the custom
            // shaders evaluate via Shade4PointLights (nearest four per
            // object — see VertexLightsEvaluatedPerObject).
            var pixelCap = System.Math.Max(1, budget.MaxPixel - 1);
            foreach (var light in practicals)
            {
                var id = EntityId.ToULong(light.GetEntityId());
                if (!selectedRank.TryGetValue(id, out var rank))
                {
                    light.enabled = false;
                    continue;
                }

                light.enabled = true;
                light.shadows = LightShadows.None;
                light.renderMode = rank < pixelCap
                    ? LightRenderMode.ForcePixel
                    : LightRenderMode.ForceVertex;
            }

            if (!logged)
            {
                logged = true;
                var tier = MobileRenderQualityController.CurrentTier;
                Debug.Log(
                    $"AFAREET_U3D_LGT002_NIGHT_LIGHTING_ACTIVE tier={tier} " +
                    $"stage={stageId ?? "cairo_night"} hierarchyOwned={hierarchyApplied} " +
                    $"practicals={practicals.Count} enabled={selected.Count} pixelCap={budget.MaxPixel} " +
                    $"cull={budget.CullDistanceMeters:0}m " +
                    $"cascades={CairoNightLightingPolicy.ShadowCorridorFor(tier).Cascades} " +
                    $"probeCube={reflectionCubemapSize} verified=false");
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

            while (contactShadows.Count < System.Math.Min(vehicles.Count, MaxContactShadows))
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
                if (!TryGroundHeight(vehicle, out var groundY, out var groundNormal))
                {
                    shadow.Renderer.enabled = false;
                    continue;
                }

                var height = Mathf.Max(0f, vehicle.position.y - groundY);
                var alpha = CairoNightLightingPolicy.ContactShadowAlpha(height) *
                    CairoNightLightingPolicy.ContactShadowAlphaScaleFor(
                        MobileRenderQualityController.CurrentTier);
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
                // Slope-aligned: a flat quad clips/floats on crowned or
                // banked road; tilt to the ground normal, keep vehicle yaw.
                shadow.Root.rotation =
                    Quaternion.FromToRotation(Vector3.up, groundNormal) *
                    Quaternion.Euler(0f, vehicle.eulerAngles.y, 0f);
                shadow.Root.localScale = new Vector3(
                    ContactShadowWidthMeters * scale, 1f, ContactShadowLengthMeters * scale);
                var color = shadow.Material.color;
                color.a = alpha;
                shadow.Material.color = color;
            }
        }

        private bool TryGroundHeight(Transform vehicle, out float groundY, out Vector3 groundNormal)
        {
            groundY = 0f;
            groundNormal = Vector3.up;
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
                groundNormal = hit.normal.sqrMagnitude > 0.001f
                    ? hit.normal.normalized : Vector3.up;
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
