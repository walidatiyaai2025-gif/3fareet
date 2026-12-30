using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle.Polish
{
    /// <summary>
    /// Accumulated visual damage per car + night headlight road pool.
    /// Self-installing like HeadlightGlowPass / CrashResponsePass: scans for
    /// cars, attaches one component each. Impacts arrive through the
    /// existing CrashResponseRelay event (single impact source — no second
    /// collision listener). Visuals, all driven by VehicleDamagePolicy:
    ///  - engine smoke whose rate/darkness grow with damage,
    ///  - scratch decals (thin dark quads) appearing on the struck side,
    ///  - paint darkening via material property blocks (original colours
    ///    captured once, restored exactly on repair),
    ///  - headlight road pool: an elongated additive quad on the asphalt
    ///    ahead of the car complementing HeadlightGlowPass's volumetric
    ///    cones, strength by stage (night stages full, Giza dusk subtle),
    ///    flickering when nearly wrecked.
    /// Repair: public Repair() for the integrator, plus an automatic reset
    /// when the car teleports (restart-to-grid / recovery reset moves it
    /// far in one frame), so a restarted race always starts clean.
    /// </summary>
    public sealed class VehicleDamagePass : MonoBehaviour
    {
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<VehicleDamagePass>() != null) return;
            var host = new GameObject("AFAREET VEHICLE DAMAGE PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<VehicleDamagePass>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            foreach (var car in FindObjectsByType<ArcadeCarController>(
                         FindObjectsSortMode.None))
            {
                if (car.GetComponent<VehicleDamageVisual>() == null)
                    car.gameObject.AddComponent<VehicleDamageVisual>();
            }
        }
    }

    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class VehicleDamageVisual : MonoBehaviour
    {
        private ArcadeCarController car;
        private CrashResponseRelay crash;
        private ParticleSystem smoke;
        private readonly List<MeshRenderer> scratches = new();
        private readonly List<Renderer> paintRenderers = new();
        private readonly List<Color> paintOriginals = new();
        private MeshRenderer pool;
        private MaterialPropertyBlock block;
        private Vector3 lastPosition;
        private float nextBindScan;
        private float nextPaintRefresh;
        private float flickerSeed;

        public float Damage01 { get; private set; }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            block = new MaterialPropertyBlock();
            lastPosition = transform.position;
            flickerSeed = Random.Range(0f, 100f);
            BuildSmoke();
            BuildScratches();
            BuildPool();
            CapturePaint();
        }

        private void OnDestroy()
        {
            if (crash != null) crash.Impacted -= OnImpact;
        }

        /// <summary>Full repair: smoke off, scratches hidden, paint restored.</summary>
        public void Repair()
        {
            Damage01 = 0f;
            ApplyVisuals();
        }

        private void OnImpact(float speed, Vector3 point)
        {
            var before = Damage01;
            Damage01 = VehicleDamagePolicy.Accumulate(Damage01, speed);
            if (Damage01 <= before) return;
            // Newest scratch appears on the struck side of the body.
            var local = transform.InverseTransformPoint(point);
            var index = VehicleDamagePolicy.ScratchCount(Damage01) - 1;
            if (index >= 0 && index < scratches.Count && scratches[index] != null)
            {
                var scratch = scratches[index].transform;
                var side = local.x >= 0f ? 1f : -1f;
                scratch.localPosition = new Vector3(
                    side * 0.94f,
                    Mathf.Clamp(local.y, 0.3f, 0.95f),
                    Mathf.Clamp(local.z, -1.9f, 2.1f));
                scratch.localRotation = Quaternion.Euler(
                    0f, side > 0f ? 90f : -90f, Random.Range(-24f, 24f));
            }
            ApplyVisuals();
        }

        private void Update()
        {
            if (crash == null && Time.unscaledTime >= nextBindScan)
            {
                nextBindScan = Time.unscaledTime + 0.25f;
                crash = GetComponent<CrashResponseRelay>();
                if (crash != null) crash.Impacted += OnImpact;
            }

            // Restart/recovery teleport => repaired car on the grid.
            var position = transform.position;
            if (Damage01 > 0f &&
                (position - lastPosition).sqrMagnitude > 25f * 25f)
                Repair();
            lastPosition = position;

            UpdatePool();

            // Other passes occasionally rewrite property blocks; re-assert
            // the darkening a couple of times a second while damaged.
            if (Damage01 > 0f && Time.unscaledTime >= nextPaintRefresh)
            {
                nextPaintRefresh = Time.unscaledTime + 0.5f;
                ApplyPaint();
            }
        }

        private void ApplyVisuals()
        {
            if (smoke != null)
            {
                var emission = smoke.emission;
                emission.rateOverTime =
                    VehicleDamagePolicy.SmokeRatePerSecond(Damage01);
                var main = smoke.main;
                var darkness = VehicleDamagePolicy.SmokeDarkness(Damage01);
                var grey = Mathf.Lerp(0.72f, 0.16f, darkness);
                main.startColor = new Color(grey, grey, grey,
                    Mathf.Lerp(0.30f, 0.52f, darkness));
            }
            var visible = VehicleDamagePolicy.ScratchCount(Damage01);
            for (var i = 0; i < scratches.Count; i++)
                if (scratches[i] != null)
                    scratches[i].enabled = i < visible;
            ApplyPaint();
        }

        private void CapturePaint()
        {
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null || !material.HasProperty("_Color")) continue;
                var name = renderer.gameObject.name;
                if (name.Contains("Glow") || name.Contains("Cone") ||
                    name.Contains("Light") || name.Contains("Scratch") ||
                    name.Contains("Pool") || name.Contains("Streak"))
                    continue;
                paintRenderers.Add(renderer);
                paintOriginals.Add(material.GetColor("_Color"));
            }
        }

        private void ApplyPaint()
        {
            var factor = VehicleDamagePolicy.PaintDarkening(Damage01);
            for (var i = 0; i < paintRenderers.Count; i++)
            {
                var renderer = paintRenderers[i];
                if (renderer == null) continue;
                renderer.GetPropertyBlock(block);
                var original = paintOriginals[i];
                block.SetColor("_Color", new Color(
                    original.r * factor, original.g * factor,
                    original.b * factor, original.a));
                renderer.SetPropertyBlock(block);
            }
        }

        private void BuildSmoke()
        {
            var host = new GameObject("Damage Engine Smoke");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = new Vector3(0f, 0.78f, 1.35f);
            smoke = host.AddComponent<ParticleSystem>();
            var main = smoke.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            main.startColor = new Color(0.7f, 0.7f, 0.7f, 0.32f);
            main.gravityModifier = -0.30f; // hot smoke rises
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;
            var emission = smoke.emission;
            emission.rateOverTime = 0f;
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.28f;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = VfxMaterials.SmokeAlpha();
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void BuildScratches()
        {
            // Original procedural decal: thin dark quad, no texture asset.
            var material = new Material(Resources.Load<Shader>("AfareetSoftParticle"))
            {
                name = "AFAREET_SCRATCH_DECAL"
            };
            material.SetTexture("_MainTex", VfxMaterials.SmokeSprite());
            material.SetFloat("_SrcBlend", 5f);   // SrcAlpha
            material.SetFloat("_DstBlend", 10f);  // OneMinusSrcAlpha
            material.renderQueue = 2950;
            for (var i = 0; i < VehicleDamagePolicy.MaxScratches; i++)
            {
                var host = new GameObject($"Damage Scratch {i + 1}");
                host.transform.SetParent(transform, false);
                host.transform.localPosition = new Vector3(0.94f, 0.55f, 0f);
                host.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                host.transform.localScale = new Vector3(1.15f, 0.34f, 1f);
                var filter = host.AddComponent<MeshFilter>();
                filter.sharedMesh = QuadMesh();
                var renderer = host.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                renderer.GetPropertyBlock(block);
                block.SetColor("_Color", new Color(0.05f, 0.05f, 0.06f, 0.78f));
                renderer.SetPropertyBlock(block);
                scratches.Add(renderer);
            }
        }

        private void BuildPool()
        {
            var host = new GameObject("Headlight Road Pool");
            host.transform.SetParent(transform, false);
            // Flat on the asphalt ahead of the lamps; parented to the car so
            // it tracks steering, pitched with the body only slightly.
            host.transform.localPosition = new Vector3(0f, 0.05f, 6.4f);
            host.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var filter = host.AddComponent<MeshFilter>();
            filter.sharedMesh = QuadMesh();
            pool = host.AddComponent<MeshRenderer>();
            pool.sharedMaterial = VfxMaterials.GlowSprite();
            pool.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            pool.receiveShadows = false;
        }

        private void UpdatePool()
        {
            if (pool == null || car == null) return;
            var stageStrength = VehicleDamagePolicy.HeadlightPoolStrength(
                AfareetPostFxPass.CurrentStageId);
            var flicker = VehicleDamagePolicy.HeadlightFlicker(Damage01);
            var flickerFactor = 1f - flicker *
                Mathf.Clamp01(Mathf.PerlinNoise(
                    Time.time * 17f + flickerSeed, 3.7f) * 1.6f - 0.55f);
            var length = VehicleDamagePolicy.HeadlightPoolLength(car.SpeedKph);
            pool.transform.localScale = new Vector3(3.4f, length, 1f);
            pool.transform.localPosition = new Vector3(0f, 0.05f, 1.8f + length * 0.5f);
            pool.GetPropertyBlock(block);
            block.SetColor("_Color", new Color(0.78f, 0.88f, 1f));
            block.SetFloat("_Intensity",
                0.42f * stageStrength * flickerFactor);
            pool.SetPropertyBlock(block);
        }

        private static Mesh quadMesh;
        private static Mesh QuadMesh()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "AFAREET_POLISH_QUAD" };
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            quadMesh.normals = new[]
            {
                Vector3.forward, Vector3.forward,
                Vector3.forward, Vector3.forward,
            };
            quadMesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f),
            };
            quadMesh.SetIndices(new[] { 0, 2, 1, 2, 3, 1 },
                MeshTopology.Triangles, 0);
            quadMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return quadMesh;
        }
    }
}
