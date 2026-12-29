using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-VFX-001/002/003 + AAA uplift + Q4-GRAPHICS-001: pooled tire
    /// smoke + bounded skid marks (drift/burnout/braking), continuous nitro
    /// exhaust flames + heat shimmer, wet-road spray, off-road dust,
    /// vehicle speed streaks, collision sparks/dust, scrape sparks. Self-installing (same
    /// pattern as ImpactBoostFeedbackPass); existing drift-glow trails,
    /// nitro trail/light, and impact/boost flashes are left untouched.
    /// All counts come from VehicleVfxBudgetPolicy (documented budget,
    /// low-tier scaling, reduced-motion halving). Materials come from
    /// VfxMaterials (Resources shaders + procedural soft sprites — the
    /// grey-square fix). Nothing here writes to physics, camera, world, or
    /// UI state, and every system degrades to a no-op if its material is
    /// unavailable.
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
                    " dust=" + budget.DustParticles +
                    " heat=" + budget.NitroHeatParticles +
                    " streaks=" + budget.SpeedStreakParticles +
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
        private ParticleSystem flameLeft;
        private ParticleSystem flameRight;
        private ParticleSystem sprayLeft;
        private ParticleSystem sprayRight;
        private ParticleSystem sparks;
        private ParticleSystem scrapeSparks;
        private ParticleSystem dust;
        private ParticleSystem dustLeft;
        private ParticleSystem dustRight;
        private ParticleSystem heatLeft;
        private ParticleSystem heatRight;
        private ParticleSystem streakLeft;
        private ParticleSystem streakRight;
        private bool reducedMotion;
        private float nextCrashBind;
        private float scrapeAccumulator;
        private float flameFlickerSeed;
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

        public static VehicleVfxBudget CurrentBudget() => CurrentBudget(out _);

        /// <summary>Budget + reduced-motion flag (read once at Awake; the
        /// per-frame path must never touch PlayerPrefs).</summary>
        public static VehicleVfxBudget CurrentBudget(out bool reducedMotion)
        {
            var tier = VehicleVfxBudgetPolicy.TierFromOverride(
                PlayerPrefs.GetString(RenderQualityOverrideKey, string.Empty),
                VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(SystemInfo.systemMemorySize));
            reducedMotion = PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;
            return VehicleVfxBudgetPolicy.ForTier(tier, reducedMotion);
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            budget = CurrentBudget(out reducedMotion);

            rearLeftContact = RearContactOffset("WheelPivot RL", rearLeftContact);
            rearRightContact = RearContactOffset("WheelPivot RR", rearRightContact);
            smokeLeft = CreateSmoke("Tire Smoke Left",
                rearLeftContact + Vector3.up * .13f);
            smokeRight = CreateSmoke("Tire Smoke Right",
                rearRightContact + Vector3.up * .13f);
            flameLeft = CreateFlame("Nitro Flame Left", new Vector3(-.42f, .42f, -2.08f));
            flameRight = CreateFlame("Nitro Flame Right", new Vector3(.42f, .42f, -2.08f));
            sprayLeft = CreateSpray("Wet Spray Left",
                rearLeftContact + Vector3.up * .10f);
            sprayRight = CreateSpray("Wet Spray Right",
                rearRightContact + Vector3.up * .10f);
            scrapeSparks = CreateBurst(
                "Scrape Sparks",
                Vector3.zero,
                new Color(1f, .72f, .22f, 1f),
                budget.ScrapeSparkParticles,
                speed: 6f,
                size: .055f,
                lifetime: .38f,
                gravity: 1.9f);
            // Q4 systems: created only when the tier budgets them, so Low
            // pays no GameObject/ParticleSystem cost for heat/streaks.
            if (budget.DustParticles > 0)
            {
                dustLeft = CreateDust("OffRoad Dust Left",
                    rearLeftContact + Vector3.up * .12f);
                dustRight = CreateDust("OffRoad Dust Right",
                    rearRightContact + Vector3.up * .12f);
            }
            if (budget.NitroHeatParticles > 0)
            {
                heatLeft = CreateHeat("Nitro Heat Left", new Vector3(-.42f, .46f, -2.18f));
                heatRight = CreateHeat("Nitro Heat Right", new Vector3(.42f, .46f, -2.18f));
            }
            if (budget.SpeedStreakParticles > 0)
            {
                streakLeft = CreateStreak("Speed Streak Left", new Vector3(-1.15f, .5f, -.4f));
                streakRight = CreateStreak("Speed Streak Right", new Vector3(1.15f, .5f, -.4f));
            }
            flameFlickerSeed = Random.Range(0f, 100f);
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
            if (crash != null) { crash.Impacted -= OnImpact; crash.Scraped -= OnImpact; }
            crash = null; // allow TryBindCrash to resubscribe on re-enable
            SetSmokeEmitting(false, 0f);
            ApplySmokeRate(flameLeft, 0f);
            ApplySmokeRate(flameRight, 0f);
            ApplySmokeRate(sprayLeft, 0f);
            ApplySmokeRate(sprayRight, 0f);
            ApplySmokeRate(dustLeft, 0f);
            ApplySmokeRate(dustRight, 0f);
            ApplySmokeRate(heatLeft, 0f);
            ApplySmokeRate(heatRight, 0f);
            ApplySmokeRate(streakLeft, 0f);
            ApplySmokeRate(streakRight, 0f);
            scrapeAccumulator = 0f;
            nitroWasActive = true; // no spurious burst on re-enable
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
                car.IsDrifting, car.IsGrounded, car.SpeedKph,
                car.CurrentThrottleInput, car.CurrentBrakeInput);
            // Burnout smoke is dense even at ~0 kph; drift intensity alone
            // would make it near-invisible.
            var intensity = car.IsDrifting
                ? VehicleVfxBudgetPolicy.DriftIntensity(car.SpeedKph)
                : 0.8f;
            SetSmokeEmitting(emitting, intensity);
            UpdateSkidMarks(emitting);
            UpdateDust();

            var nitroActive = car.NitroActive && car.NitroEnergy > 0f;
            if (nitroActive && !nitroWasActive && nitroBurst != null)
                nitroBurst.Emit(budget.NitroBurstParticles);
            nitroWasActive = nitroActive;
            UpdateFlames(nitroActive);
            UpdateSpray();
            UpdateStreaks(nitroActive);
            if (skidMarks != null)
                skidMarks.SetWet(AfareetPostFxPass.CurrentWeather != AfareetWeather.Dry);
        }

        private void UpdateFlames(bool nitroActive)
        {
            // Flicker: layered sine so the flame breathes instead of reading
            // as a constant cone; rate and length grow with speed.
            var flicker = .82f + .18f * Mathf.Sin(Time.time * 47f + flameFlickerSeed)
                        + .10f * Mathf.Sin(Time.time * 83f + flameFlickerSeed * 2f);
            var speed01 = Mathf.Clamp01(Mathf.Abs(car.SpeedKph) / 170f);
            var rate = nitroActive
                ? VehicleVfxBudgetPolicy.FlameRate(budget, speed01, flicker)
                : 0f;
            ApplyFlame(flameLeft, rate * .5f, speed01);
            ApplyFlame(flameRight, rate * .5f, speed01);
            // Heat shimmer tail: faint, large, rising — reads as hot gas
            // behind the flame without a distortion pass. Nitro-gated.
            var heatRate = nitroActive ? budget.NitroHeatParticles * 0.55f * flicker : 0f;
            ApplySmokeRate(heatLeft, heatRate * .5f);
            ApplySmokeRate(heatRight, heatRate * .5f);
        }

        private static void ApplyFlame(ParticleSystem system, float rate, float speed01)
        {
            if (system == null) return;
            var emission = system.emission;
            emission.rateOverTime = rate;
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(
                .16f + speed01 * .10f, .26f + speed01 * .16f);
            if (rate > 0f && !system.isPlaying) system.Play();
        }

        private void UpdateDust()
        {
            if (dustLeft == null && dustRight == null) return;
            var emitting = VehicleVfxBudgetPolicy.ShouldEmitDust(
                car.CurrentSurface == ArcadeSurfaceKind.OffRoad,
                car.IsGrounded, car.SpeedKph);
            var intensity = Mathf.Clamp01(
                (Mathf.Abs(car.SpeedKph) - VehicleVfxBudgetPolicy.DustMinimumSpeedKph) / 85f);
            var rate = emitting
                ? VehicleVfxBudgetPolicy.DustRate(budget, intensity) * .5f
                : 0f;
            ApplySmokeRate(dustLeft, rate);
            ApplySmokeRate(dustRight, rate);
        }

        private void UpdateStreaks(bool nitroActive)
        {
            if (streakLeft == null && streakRight == null) return;
            var intensity = VehicleVfxBudgetPolicy.SpeedStreakIntensity(
                car.SpeedKph, nitroActive, reducedMotion);
            // Rate x lifetime (.3s avg) stays under the streak cap.
            var rate = budget.SpeedStreakParticles * 1.6f * intensity * .5f;
            ApplySmokeRate(streakLeft, rate);
            ApplySmokeRate(streakRight, rate);
        }

        private void UpdateSpray()
        {
            var wet = AfareetPostFxPass.CurrentWeather != AfareetWeather.Dry;
            var speed01 = Mathf.Clamp01((Mathf.Abs(car.SpeedKph) - 35f) / 110f);
            var rate = wet && car.IsGrounded && budget.WetSprayParticles > 0
                ? budget.WetSprayParticles * 1.1f * speed01
                : 0f;
            ApplySmokeRate(sprayLeft, rate * .5f);
            ApplySmokeRate(sprayRight, rate * .5f);
        }

        // Sustained grinding contact: shower sparks at the contact patch,
        // rate scaled by tangential speed (PostFxPolicy.ScrapeSparkRate).
        private void OnCollisionStay(Collision collision)
        {
            if (scrapeSparks == null || collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            // True tangential speed: relativeVelocity magnitude includes the
            // normal impact component, which showered sparks on a head-on
            // stop with no grinding at all.
            var relative = collision.relativeVelocity;
            var tangential = (relative - contact.normal *
                Vector3.Dot(relative, contact.normal)).magnitude;
            var rate = PostFxPolicy.ScrapeSparkRate(tangential, budget.ScrapeSparkParticles);
            if (rate <= 0f)
            {
                scrapeAccumulator = 0f; // no stale fraction on next contact
                return;
            }
            scrapeAccumulator += rate * Time.fixedDeltaTime;
            var count = Mathf.Min(Mathf.FloorToInt(scrapeAccumulator),
                budget.ScrapeSparkParticles);
            if (count <= 0) return;
            scrapeAccumulator -= count;
            EmitAt(scrapeSparks, contact.point, count);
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
            // Throttled: a car without a relay must not pay GetComponent
            // every frame for the whole race (zero-alloc hot loop, §14).
            if (Time.unscaledTime < nextCrashBind) return;
            nextCrashBind = Time.unscaledTime + 0.5f;
            crash = GetComponent<CrashResponseRelay>();
            if (crash != null) { crash.Impacted += OnImpact; crash.Scraped += OnImpact; }
        }

        private ParticleSystem CreateSmoke(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition, budget.SmokeMaxParticles / 2,
                VfxMaterials.SmokeAlpha());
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

            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = .55f;
            noise.frequency = .9f;
            noise.scrollSpeed = .6f;

            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateFlame(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition,
                Mathf.Max(1, budget.NitroFlameParticles / 2), VfxMaterials.SoftAdditive());
            if (system == null) return null;

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .30f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 13f);
            main.startSize = new ParticleSystem.MinMaxCurve(.30f, .48f);
            main.startColor = Color.white;
            main.gravityModifier = -0.35f; // hot gas rises as it trails
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = .07f;
            // Cone emits along local +Z; point it out of the exhaust (-Z).
            system.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .12f));

            // Spirit flame: white-hot core -> purple -> cyan -> out.
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, .97f, .92f), 0f),
                    new GradientColorKey(new Color(.62f, .18f, 1f), .38f),
                    new GradientColorKey(new Color(.05f, .75f, 1f), .78f),
                    new GradientColorKey(new Color(.02f, .35f, .8f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(.95f, 0f),
                    new GradientAlphaKey(.85f, .45f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .045f;
            renderer.lengthScale = 1.6f;

            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateSpray(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition,
                Mathf.Max(1, budget.WetSprayParticles / 2), VfxMaterials.SoftAlpha());
            if (system == null) return null;

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.35f, .7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(.22f, .5f);
            main.startColor = new Color(.78f, .86f, .98f, .30f);
            main.gravityModifier = .55f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = .13f;
            shape.rotation = new Vector3(-68f, 0f, 0f); // rooster-tail up/back

            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(.82f, .90f, 1f), 0f),
                    new GradientColorKey(new Color(.65f, .75f, .95f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(.30f, 0f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;

            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateDust(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition,
                Mathf.Max(1, budget.DustParticles / 2), VfxMaterials.SmokeAlpha());
            if (system == null) return null;
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.7f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(.45f, .85f);
            main.startColor = new Color(.72f, .62f, .48f, .30f); // dry dirt/sand
            main.gravityModifier = -0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = .18f;
            shape.rotation = new Vector3(-55f, 0f, 0f); // kicked up/back
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(.72f, .62f, .48f), 0f),
                    new GradientColorKey(new Color(.60f, .52f, .42f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(.30f, .2f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateHeat(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition,
                Mathf.Max(1, budget.NitroHeatParticles / 2), VfxMaterials.SoftAdditive());
            if (system == null) return null;
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(.5f, .85f);
            main.startColor = new Color(.45f, .65f, 1f, .10f);
            main.gravityModifier = -0.55f; // hot gas rises
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = .09f;
            system.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(.45f, .65f, 1f), 0f),
                    new GradientColorKey(new Color(.30f, .45f, .9f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(.10f, 0f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            return system;
        }

        private ParticleSystem CreateStreak(string name, Vector3 localPosition)
        {
            var system = CreateSystem(name, localPosition,
                Mathf.Max(1, budget.SpeedStreakParticles / 2), VfxMaterials.SoftAdditive());
            if (system == null) return null;
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.22f, .38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16f, 24f);
            main.startSize = new ParticleSystem.MinMaxCurve(.05f, .09f);
            main.startColor = new Color(.65f, .85f, 1f, .55f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.35f, .7f, 1.6f);
            // Box shape emits along +Z; point the stream past the car (-Z).
            system.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .06f;
            renderer.lengthScale = 2.2f;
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
            // Dust is alpha-blended; sparks and the nitro burst are additive.
            var additive = color.a > .8f;
            var system = CreateSystem(name, localPosition, maxParticles,
                additive ? VfxMaterials.SoftAdditive() : VfxMaterials.SoftAlpha());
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

        private ParticleSystem CreateSystem(
            string name, Vector3 localPosition, int maxParticles, Material material)
        {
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
    }

    /// <summary>
    /// Bounded skid-mark ribbon pool: one mesh, fixed ring buffer of quads,
    /// oldest segments recycled, vertex-alpha fade over the budget lifetime.
    /// Each segment is a 4-column ribbon (feathered edges, solid centre) so
    /// marks read as rubber laid on asphalt instead of hard-edged strips;
    /// on wet stages they lay darker and glossier-looking (higher alpha).
    /// </summary>
    public sealed class SkidMarkPool : MonoBehaviour
    {
        private const float HalfWidth = .15f;
        private const int Columns = 4;
        private static readonly float[] ColumnOffsets = { -1f, -.52f, .52f, 1f };
        private static readonly float[] ColumnAlpha = { 0f, 1f, 1f, 0f };

        private int capacity;
        private float lifetime = 9f;
        private float peakAlpha = .52f;
        private Vector3[] vertices;
        private Color[] colors;
        private Vector2[] uvs;
        private float[] bornAt;
        private int cursor;
        private Mesh mesh;
        private bool verticesDirty;
        private bool colorsDirty;
        private float lastExpiry;

        public void SetWet(bool wet) => peakAlpha = wet ? .68f : .52f;

        public void Configure(int maxSegments, float lifetimeSeconds)
        {
            capacity = Mathf.Max(8, maxSegments);
            lifetime = Mathf.Max(.5f, lifetimeSeconds);
            vertices = new Vector3[capacity * Columns * 2];
            colors = new Color[capacity * Columns * 2];
            uvs = new Vector2[capacity * Columns * 2];
            bornAt = new float[capacity];
            for (var i = 0; i < bornAt.Length; i++) bornAt[i] = -1000f;
            for (var segment = 0; segment < capacity; segment++)
            {
                for (var row = 0; row < 2; row++)
                {
                    for (var col = 0; col < Columns; col++)
                    {
                        var v = (segment * 2 + row) * Columns + col;
                        // Sample the sprite centre row: alpha varies across the
                        // ribbon only, so segments join without dashing.
                        uvs[v] = new Vector2(col / (float)(Columns - 1), .5f);
                        colors[v] = new Color(.03f, .03f, .04f, 0f);
                    }
                }
            }

            mesh = new Mesh { name = "AFAREET_SKID_MARKS" };
            mesh.MarkDynamic();
            var indices = new int[capacity * (Columns - 1) * 6];
            var t = 0;
            for (var segment = 0; segment < capacity; segment++)
            {
                var row0 = segment * 2 * Columns;
                var row1 = row0 + Columns;
                for (var col = 0; col < Columns - 1; col++)
                {
                    indices[t++] = row0 + col;
                    indices[t++] = row1 + col;
                    indices[t++] = row0 + col + 1;
                    indices[t++] = row0 + col + 1;
                    indices[t++] = row1 + col;
                    indices[t++] = row1 + col + 1;
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);

            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var material = VfxMaterials.SoftAlpha();
            if (material != null)
                renderer.material = material;
            else
                renderer.enabled = false;
        }

        public void AddSegment(Vector3 from, Vector3 to, Vector3 side)
        {
            if (mesh == null) return;
            var offset = side.normalized * HalfWidth;
            // Lift a hair above the asphalt to avoid z-fighting at glancing
            // angles; the feathered edges hide the seam.
            var lift = Vector3.up * .015f;
            for (var col = 0; col < Columns; col++)
            {
                var row0 = (cursor * 2) * Columns + col;
                var row1 = row0 + Columns;
                vertices[row0] = from + offset * ColumnOffsets[col] + lift;
                vertices[row1] = to + offset * ColumnOffsets[col] + lift;
            }
            bornAt[cursor] = Time.time;
            lastExpiry = Mathf.Max(lastExpiry, Time.time + lifetime);
            cursor = (cursor + 1) % capacity;
            verticesDirty = true;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh); // runtime mesh, not an asset
        }

        private void LateUpdate()
        {
            if (mesh == null) return;
            // Idle pool (no live marks, nothing pending): skip the full
            // capacity scan + uploads entirely.
            if (!verticesDirty && !colorsDirty && Time.time >= lastExpiry) return;
            for (var segment = 0; segment < capacity; segment++)
            {
                var alpha = VehicleVfxBudgetPolicy.SkidAlpha(
                    Time.time - bornAt[segment], lifetime, peakAlpha);
                for (var row = 0; row < 2; row++)
                {
                    for (var col = 0; col < Columns; col++)
                    {
                        var v = (segment * 2 + row) * Columns + col;
                        var target = alpha * ColumnAlpha[col];
                        if (Mathf.Abs(colors[v].a - target) > .004f)
                        {
                            colors[v] = new Color(.03f, .03f, .04f, target);
                            colorsDirty = true;
                        }
                    }
                }
            }

            // SetVertices/SetColors upload the preallocated arrays without
            // the managed copy mesh.vertices/colors setters make, and a
            // fade-only frame no longer re-uploads vertices.
            if (verticesDirty)
            {
                verticesDirty = false;
                mesh.SetVertices(vertices);
            }
            if (colorsDirty)
            {
                colorsDirty = false;
                mesh.SetColors(colors);
            }
        }
    }

}
