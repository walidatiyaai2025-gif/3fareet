using Afareet.World;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-VFX-001/002/003: pooled tire smoke + bounded skid marks, nitro
    /// spirit burst, and collision sparks/dust. Additive and self-installing
    /// (same pattern as ImpactBoostFeedbackPass); existing drift-glow trails,
    /// nitro trail/light, and impact/boost flashes are left untouched.
    /// All counts come from VehicleVfxBudgetPolicy (documented budget,
    /// low-tier scaling, reduced-motion halving). Nothing here writes to
    /// physics, camera, world, or UI state, and every system degrades to a
    /// no-op if its material/shader is unavailable.
    /// </summary>
    public sealed class PooledVehicleVfxPass : MonoBehaviour
    {
        private float nextScan;
        private bool logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<PooledVehicleVfxPass>() != null) return;
            var host = new GameObject("AFAREET POOLED VEHICLE VFX PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<PooledVehicleVfxPass>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;

            foreach (var car in FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None))
            {
                if (car.GetComponent<VehiclePooledVfx>() == null)
                    car.gameObject.AddComponent<VehiclePooledVfx>();
            }

            if (!logged)
            {
                logged = true;
                var budget = VehiclePooledVfx.CurrentBudget();
                Debug.Log(
                    "AFAREET_U3D_VFX_ACTIVE smokeMax=" + budget.SmokeMaxParticles +
                    " skidSegments=" + budget.SkidMaxSegments +
                    " worstCaseParticles=" + budget.WorstCaseParticles +
                    " verified=false");
            }
        }
    }

    public sealed class VehiclePooledVfx : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private const string RenderQualityOverrideKey = "afareet.render_quality";

        private ArcadeCarController car;
        private CrashResponseRelay crash;
        private VehicleVfxBudget budget;
        private ParticleSystem smokeLeft;
        private ParticleSystem smokeRight;
        private ParticleSystem nitroBurst;
        private ParticleSystem sparks;
        private ParticleSystem dust;
        private SkidMarkPool skidMarks;
        private Vector3 lastSkidLeft;
        private Vector3 lastSkidRight;
        private bool skidAnchored;
        private bool nitroWasActive;
        // Rear contact-patch offsets derived from the WheelPivot RL/RR
        // contract (Worker C) so a wheelbase/track change cannot silently
        // desync smoke/skid placement; constants are the fallback.
        private Vector3 rearLeftContact = new Vector3(-.92f, .03f, -1.32f);
        private Vector3 rearRightContact = new Vector3(.92f, .03f, -1.32f);

        public static VehicleVfxBudget CurrentBudget()
        {
            var tier = VehicleVfxBudgetPolicy.TierFromOverride(
                PlayerPrefs.GetString(RenderQualityOverrideKey, string.Empty),
                VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(SystemInfo.systemMemorySize));
            return VehicleVfxBudgetPolicy.ForTier(tier, PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1);
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            budget = CurrentBudget();

            rearLeftContact = RearContactOffset("WheelPivot RL", rearLeftContact);
            rearRightContact = RearContactOffset("WheelPivot RR", rearRightContact);
            smokeLeft = CreateSmoke("Tire Smoke Left",
                rearLeftContact + Vector3.up * .13f);
            smokeRight = CreateSmoke("Tire Smoke Right",
                rearRightContact + Vector3.up * .13f);
            nitroBurst = CreateBurst(
                "Nitro Spirit Burst",
                new Vector3(0f, .42f, -2.05f),
                new Color(.35f, .55f, 1f, .9f),
                budget.NitroBurstParticles,
                speed: 6.5f,
                size: .34f,
                lifetime: .5f,
                gravity: -0.15f);
            sparks = CreateBurst(
                "Collision Sparks",
                Vector3.zero,
                new Color(1f, .62f, .12f, 1f),
                budget.ImpactSparkParticles,
                speed: 7.5f,
                size: .07f,
                lifetime: .45f,
                gravity: 1.6f);
            dust = CreateBurst(
                "Collision Dust",
                Vector3.zero,
                new Color(.62f, .58f, .52f, .55f),
                budget.ImpactDustParticles,
                speed: 2.6f,
                size: .55f,
                lifetime: .9f,
                gravity: -0.25f);

            var skidHost = new GameObject("Skid Marks (pooled)");
            skidMarks = skidHost.AddComponent<SkidMarkPool>();
            skidMarks.Configure(budget.SkidMaxSegments, budget.SkidLifetimeSeconds);
        }

        private Vector3 RearContactOffset(string pivotName, Vector3 fallback)
        {
            var pivot = transform.Find(pivotName);
            if (pivot == null)
                return fallback;
            var local = pivot.localPosition;
            // Slightly inboard of the pivot centre, at contact height,
            // a touch ahead of the axle: the original tuned placement.
            return new Vector3(local.x * .9f, .03f, local.z + .03f);
        }

        private void OnEnable() => TryBindCrash();

        private void OnDisable()
        {
            if (crash != null) crash.Impacted -= OnImpact;
            crash = null; // allow TryBindCrash to resubscribe on re-enable
            SetSmokeEmitting(false, 0f);
            skidAnchored = false;
        }

        private void OnDestroy()
        {
            if (skidMarks != null) Destroy(skidMarks.gameObject);
        }

        private void Update()
        {
            TryBindCrash();
            if (car == null) return;

            var emitting = VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                car.IsDrifting, car.IsGrounded, car.SpeedKph);
            var intensity = VehicleVfxBudgetPolicy.DriftIntensity(car.SpeedKph);
            SetSmokeEmitting(emitting, intensity);
            UpdateSkidMarks(emitting);

            var nitroActive = car.NitroActive && car.NitroEnergy > 0f;
            if (nitroActive && !nitroWasActive && nitroBurst != null)
                nitroBurst.Emit(budget.NitroBurstParticles);
            nitroWasActive = nitroActive;
        }

        private void SetSmokeEmitting(bool emitting, float intensity)
        {
            var rate = emitting ? VehicleVfxBudgetPolicy.SmokeRate(budget, intensity) * 0.5f : 0f;
            ApplySmokeRate(smokeLeft, rate);
            ApplySmokeRate(smokeRight, rate);
        }

        private static void ApplySmokeRate(ParticleSystem system, float rate)
        {
            if (system == null) return;
            var emission = system.emission;
            emission.rateOverTime = rate;
            if (rate > 0f && !system.isPlaying) system.Play();
        }

        private void UpdateSkidMarks(bool laying)
        {
            if (skidMarks == null) return;
            if (!laying)
            {
                skidAnchored = false;
                return;
            }

            var left = transform.TransformPoint(rearLeftContact);
            var right = transform.TransformPoint(rearRightContact);
            if (!skidAnchored)
            {
                lastSkidLeft = left;
                lastSkidRight = right;
                skidAnchored = true;
                return;
            }

            // Bounded cadence: a segment at most every ~0.55 m of travel.
            if ((left - lastSkidLeft).sqrMagnitude < 0.3f) return;
            var side = transform.right;
            skidMarks.AddSegment(lastSkidLeft, left, side);
            skidMarks.AddSegment(lastSkidRight, right, side);
            lastSkidLeft = left;
            lastSkidRight = right;
        }

        private void OnImpact(float speed, Vector3 worldPoint)
        {
            EmitAt(sparks, worldPoint,
                VehicleVfxBudgetPolicy.ImpactBurstCount(budget.ImpactSparkParticles, speed));
            EmitAt(dust, worldPoint,
                VehicleVfxBudgetPolicy.ImpactBurstCount(budget.ImpactDustParticles, speed));
        }

        private static void EmitAt(ParticleSystem system, Vector3 worldPoint, int count)
        {
            if (system == null || count <= 0) return;
            system.transform.position = worldPoint;
            system.Emit(count);
        }

        private void TryBindCrash()
        {
            if (crash != null) return;
            crash = GetComponent<CrashResponseRelay>();
            if (crash != null) crash.Impacted += OnImpact;
        }

        private ParticleSystem CreateSmoke(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition, budget.SmokeMaxParticles / 2);
            if (system == null) return null;

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.55f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(.34f, .62f);
            main.startColor = new Color(.72f, .70f, .68f, .34f);
            main.gravityModifier = -0.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = .16f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.9f));

            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(.72f, .70f, .68f), 0f),
                    new GradientColorKey(new Color(.55f, .54f, .54f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(.34f, .18f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;

            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateBurst(
            string name,
            Vector3 localPosition,
            Color color,
            int maxParticles,
            float speed,
            float size,
            float lifetime,
            float gravity)
        {
            var system = CreateSystem(name, localPosition, maxParticles);
            if (system == null) return null;

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * .6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .6f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .12f;

            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateSystem(string name, Vector3 localPosition, int maxParticles)
        {
            var material = ParticleMaterial();
            if (material == null) return null;

            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            host.transform.localPosition = localPosition;
            var system = host.AddComponent<ParticleSystem>();

            var main = system.main;
            main.maxParticles = Mathf.Max(1, maxParticles);
            main.playOnAwake = false;
            main.loop = true;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.material = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        private static Material cachedParticleMaterial;
        private static bool particleMaterialResolved;

        private static Material ParticleMaterial()
        {
            if (particleMaterialResolved) return cachedParticleMaterial;
            particleMaterialResolved = true;

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Particles/Standard Unlit")
                         ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (shader != null)
            {
                cachedParticleMaterial = new Material(shader) { name = "AFAREET_VFX_PARTICLE" };
                return cachedParticleMaterial;
            }

            try
            {
                cachedParticleMaterial = RuntimeMaterials.Trail(Color.white);
            }
            catch (MissingReferenceException)
            {
                cachedParticleMaterial = null;
            }

            return cachedParticleMaterial;
        }
    }

    /// <summary>
    /// Bounded skid-mark ribbon pool: one mesh, fixed ring buffer of quads,
    /// oldest segments recycled, vertex-alpha fade over the budget lifetime.
    /// </summary>
    public sealed class SkidMarkPool : MonoBehaviour
    {
        private const float HalfWidth = .14f;
        private const float PeakAlpha = .5f;

        private int capacity;
        private float lifetime = 9f;
        private Vector3[] vertices;
        private Color[] colors;
        private float[] bornAt;
        private int cursor;
        private Mesh mesh;
        private bool dirty;

        public void Configure(int maxSegments, float lifetimeSeconds)
        {
            capacity = Mathf.Max(8, maxSegments);
            lifetime = Mathf.Max(.5f, lifetimeSeconds);
            vertices = new Vector3[capacity * 4];
            colors = new Color[capacity * 4];
            bornAt = new float[capacity];
            for (var i = 0; i < bornAt.Length; i++) bornAt[i] = -1000f;

            mesh = new Mesh { name = "AFAREET_SKID_MARKS" };
            mesh.MarkDynamic();
            var indices = new int[capacity * 6];
            for (var segment = 0; segment < capacity; segment++)
            {
                var v = segment * 4;
                var t = segment * 6;
                indices[t] = v;
                indices[t + 1] = v + 1;
                indices[t + 2] = v + 2;
                indices[t + 3] = v + 2;
                indices[t + 4] = v + 1;
                indices[t + 5] = v + 3;
            }

            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);

            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            try
            {
                renderer.material = RuntimeMaterials.Trail(new Color(.04f, .04f, .05f));
            }
            catch (MissingReferenceException)
            {
                renderer.enabled = false;
            }
        }

        public void AddSegment(Vector3 from, Vector3 to, Vector3 side)
        {
            if (mesh == null) return;
            var offset = side.normalized * HalfWidth;
            var v = cursor * 4;
            vertices[v] = from - offset;
            vertices[v + 1] = from + offset;
            vertices[v + 2] = to - offset;
            vertices[v + 3] = to + offset;
            bornAt[cursor] = Time.time;
            cursor = (cursor + 1) % capacity;
            dirty = true;
        }

        private void LateUpdate()
        {
            if (mesh == null) return;
            var anyAlive = false;
            for (var segment = 0; segment < capacity; segment++)
            {
                var alpha = VehicleVfxBudgetPolicy.SkidAlpha(
                    Time.time - bornAt[segment], lifetime, PeakAlpha);
                if (alpha > 0f) anyAlive = true;
                var color = new Color(1f, 1f, 1f, alpha);
                var v = segment * 4;
                if (colors[v].a != alpha)
                {
                    colors[v] = color;
                    colors[v + 1] = color;
                    colors[v + 2] = color;
                    colors[v + 3] = color;
                    dirty = true;
                }
            }

            if (!dirty) return;
            dirty = false;
            mesh.vertices = vertices;
            mesh.colors = colors;
            if (!anyAlive) mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
        }
    }
}
