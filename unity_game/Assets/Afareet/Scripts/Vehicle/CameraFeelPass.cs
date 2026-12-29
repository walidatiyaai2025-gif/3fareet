using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Camera polish layered on the existing rig: ChaseCamera (900) owns the
    /// baseline, presentation pulse (940) and impact accessibility (950) add
    /// their FOV offsets, this pass (960) adds trauma shake, landing thump,
    /// near-miss pulse and the nitro FOV punch, and obstruction (1000) still
    /// runs last so shake can never push the camera through a wall.
    /// Everything here is zero under reduced motion.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(960)]
    public sealed class CameraFeelPass : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";

        private Camera racingCamera;
        private ArcadeCarController car;
        private Rigidbody carBody;
        private CrashResponseRelay crash;
        private float trauma;
        private float noiseSeed;
        private float airtime;
        private float fallSpeed;
        private bool wasGrounded = true;
        private float nitroPunch;
        private float nearMissCooldown;
        private float rivalScanTimer;
        private float nextCrashBindScan;
        private ArcadeCarController[] rivals = new ArcadeCarController[0];

        private static bool ReducedMotion => PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        private void Awake()
        {
            racingCamera = GetComponent<Camera>();
            noiseSeed = Random.Range(0f, 100f);
        }

        private void OnDestroy()
        {
            if (crash != null) crash.Impacted -= OnImpact;
        }

        private void LateUpdate()
        {
            if (!ResolveCar()) return;
            var dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateLanding(dt);
            UpdateNearMiss(dt);

            // Nitro FOV punch: fast attack, slower release, on top of the
            // baseline + presentation offsets (clamped like the other passes).
            var nitroTarget = car.NitroActive && car.NitroEnergy > 0f ? 1f : 0f;
            nitroPunch = Mathf.MoveTowards(nitroPunch, nitroTarget,
                dt * (nitroTarget > nitroPunch ? 2.6f : 1.5f));
            var punch = PostFxPolicy.NitroFovPunch(nitroPunch, ReducedMotion);
            if (punch > 0f)
                racingCamera.fieldOfView = Mathf.Clamp(racingCamera.fieldOfView + punch, 55f, 86f);

            trauma = Mathf.MoveTowards(trauma, 0f, dt * 1.15f);
            var amplitude = PostFxPolicy.ShakeAmplitude(trauma, ReducedMotion);
            if (amplitude <= 0.0001f) return;

            var t = Time.time * 34f + noiseSeed;
            var offset = new Vector3(
                (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 0.34f,
                (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 0.26f,
                0f) * amplitude;
            transform.position += transform.TransformDirection(offset);
            var roll = (Mathf.PerlinNoise(t * 0.8f, 9.1f) - 0.5f) * 3.2f * amplitude;
            transform.rotation *= Quaternion.Euler(0f, 0f, roll);
        }

        private void UpdateLanding(float dt)
        {
            var grounded = car.IsGrounded;
            if (!grounded)
            {
                airtime += dt;
                if (carBody != null)
                    fallSpeed = Mathf.Max(fallSpeed, -carBody.linearVelocity.y);
            }
            else if (!wasGrounded)
            {
                var landing = PostFxPolicy.TraumaForLanding(airtime, fallSpeed);
                if (landing > 0f)
                {
                    trauma = Mathf.Clamp01(trauma + landing);
                    AfareetPostFxPass.Flash(new Color(0.9f, 0.85f, 0.75f), landing * 0.35f);
                }
                airtime = 0f;
                fallSpeed = 0f;
            }
            wasGrounded = grounded;
        }

        private void UpdateNearMiss(float dt)
        {
            nearMissCooldown -= dt;
            rivalScanTimer -= dt;
            if (rivalScanTimer <= 0f)
            {
                rivalScanTimer = 0.5f;
                rivals = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            }
            if (nearMissCooldown > 0f || ReducedMotion) return;
            if (Mathf.Abs(car.SpeedKph) < 70f) return;

            foreach (var other in rivals)
            {
                if (other == null || other == car) continue;
                var local = car.transform.InverseTransformPoint(other.transform.position);
                if (Mathf.Abs(local.x) > 3.4f || Mathf.Abs(local.z) > 3.2f) continue;
                var relativeKph = car.SpeedKph - other.SpeedKph;
                if (!PostFxPolicy.IsNearMiss(local.x, local.z, relativeKph, car.SpeedKph))
                    continue;
                nearMissCooldown = 1.6f;
                trauma = Mathf.Clamp01(trauma + 0.22f);
                AfareetPostFxPass.BurstSpeedLines(0.85f);
                AfareetPostFxPass.Flash(new Color(0.35f, 0.9f, 1f), 0.30f);
                break;
            }
        }

        private void OnImpact(float speed, Vector3 point)
        {
            trauma = Mathf.Clamp01(trauma + PostFxPolicy.TraumaForImpact(speed));
            AfareetPostFxPass.Flash(new Color(1f, 0.62f, 0.15f),
                PostFxPolicy.TraumaForImpact(speed) * 0.55f);
        }

        private bool ResolveCar()
        {
            if (car != null)
            {
                if (crash == null && Time.unscaledTime >= nextCrashBindScan)
                {
                    nextCrashBindScan = Time.unscaledTime + 0.25f;
                    crash = car.GetComponent<CrashResponseRelay>();
                    if (crash != null) crash.Impacted += OnImpact;
                }
                return true;
            }
            var chase = GetComponent<ChaseCamera>();
            if (chase == null || chase.Target == null) return false;
            car = chase.Target.GetComponent<ArcadeCarController>();
            if (car == null) return false;
            carBody = car.GetComponent<Rigidbody>();
            crash = car.GetComponent<CrashResponseRelay>();
            if (crash != null) crash.Impacted += OnImpact;
            return true;
        }
    }
}
