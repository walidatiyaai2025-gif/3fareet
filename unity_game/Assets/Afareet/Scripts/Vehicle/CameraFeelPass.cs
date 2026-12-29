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

        // Subtle-shake caps (Q3: "subtle impact/rumble shake only").
        // ChaseCamera re-damps position/rotation from last frame's shaken
        // transform, so part of each offset is retained and re-added;
        // the nominal amplitudes are therefore kept well under the
        // ~0.17 m / 1.6° the previous constants could stack to, and the
        // noise rate is lowered so 30 Hz does not alias it into jitter.
        public const float MaxShakeLateralMeters = 0.11f;
        public const float MaxShakeVerticalMeters = 0.08f;
        public const float MaxShakeRollDegrees = 1f;
        private const float ShakeNoiseRate = 22f;

        /// <summary>Pure shake offset for unit noise inputs in [0, 1].</summary>
        public static Vector3 ShakeOffset(float noiseX, float noiseY, float amplitude)
        {
            var scale = SafeAmplitude(amplitude);
            return new Vector3(
                (Mathf.Clamp01(noiseX) - 0.5f) * 2f * MaxShakeLateralMeters,
                (Mathf.Clamp01(noiseY) - 0.5f) * 2f * MaxShakeVerticalMeters,
                0f) * scale;
        }

        /// <summary>Pure shake roll for a unit noise input in [0, 1].</summary>
        public static float ShakeRollDegrees(float noise, float amplitude) =>
            (Mathf.Clamp01(noise) - 0.5f) * 2f * MaxShakeRollDegrees
            * SafeAmplitude(amplitude);

        private static float SafeAmplitude(float amplitude) =>
            float.IsNaN(amplitude) || float.IsInfinity(amplitude)
                ? 0f
                : Mathf.Clamp01(amplitude);

        private Camera racingCamera;
        private ChaseCamera chase;
        private Transform boundTarget;
        private ArcadeCarController car;
        private Rigidbody carBody;
        private CrashResponseRelay crash;
        private float trauma;
        private float noiseSeed;
        private float airtime;
        private float fallSpeed;
        private bool wasGrounded = true;
        private float nitroPunch;
        private bool wasNitroActive;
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
            var reducedMotion = ReducedMotion;

            UpdateLanding(dt, reducedMotion);
            UpdateNearMiss(dt, reducedMotion);

            // Nitro FOV punch: fast attack, slower release, on top of the
            // baseline + presentation offsets, capped with every other
            // pass at the Q3 78° ceiling. Under reduced motion the blend
            // is cleared outright so re-enabling motion cannot punch.
            var nitroActive = car.NitroActive && car.NitroEnergy > 0f;
            if (nitroActive && !wasNitroActive && !reducedMotion)
            {
                // Rising-edge hook: post-FX already floors speed-line
                // intensity while nitro burns; this burst marks the kick
                // itself. (True radial blur does not exist in the post
                // shader yet — speed lines + nitro CA/vignette are the
                // current radial treatment; see handoff.)
                AfareetPostFxPass.BurstSpeedLines(0.55f);
            }
            wasNitroActive = nitroActive;
            nitroPunch = reducedMotion
                ? 0f
                : Mathf.MoveTowards(nitroPunch, nitroActive ? 1f : 0f,
                    dt * (nitroActive ? 2.6f : 1.5f));
            var punch = PostFxPolicy.NitroFovPunch(nitroPunch, reducedMotion);
            if (punch > 0f)
                racingCamera.fieldOfView = ChaseCameraConfig.ClampComposedFieldOfView(
                    racingCamera.fieldOfView + punch);

            trauma = reducedMotion ? 0f : Mathf.MoveTowards(trauma, 0f, dt * 1.15f);
            var amplitude = PostFxPolicy.ShakeAmplitude(trauma, reducedMotion);
            if (amplitude <= 0.0001f) return;

            var t = Time.time * ShakeNoiseRate + noiseSeed;
            var offset = ShakeOffset(
                Mathf.PerlinNoise(t, 0.3f), Mathf.PerlinNoise(0.7f, t), amplitude);
            transform.position += transform.TransformDirection(offset);
            var roll = ShakeRollDegrees(Mathf.PerlinNoise(t * 0.8f, 9.1f), amplitude);
            transform.rotation *= Quaternion.Euler(0f, 0f, roll);
        }

        private void UpdateLanding(float dt, bool reducedMotion)
        {
            var grounded = car.IsGrounded;
            if (reducedMotion)
            {
                // No thump and no flash, and no stored airtime that could
                // thump the frame reduced motion is switched off.
                airtime = 0f;
                fallSpeed = 0f;
                wasGrounded = grounded;
                return;
            }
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

        private void UpdateNearMiss(float dt, bool reducedMotion)
        {
            nearMissCooldown -= dt;
            // Gate before scanning: FindObjectsByType allocates, so do not
            // pay it while slow, cooling down, or under reduced motion.
            // (A shared rival registry would remove the scan entirely;
            // that lives outside this pass.)
            if (nearMissCooldown > 0f || reducedMotion) return;
            if (Mathf.Abs(car.SpeedKph) < 70f) return;
            rivalScanTimer -= dt;
            if (rivalScanTimer <= 0f)
            {
                rivalScanTimer = 2f;
                rivals = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            }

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
            // Reduced motion covers flash as well as shake: previously
            // the impact/landing edge-flashes fired regardless.
            if (ReducedMotion) return;
            var impactTrauma = PostFxPolicy.TraumaForImpact(speed);
            trauma = Mathf.Clamp01(trauma + impactTrauma);
            AfareetPostFxPass.Flash(new Color(1f, 0.62f, 0.15f), impactTrauma * 0.55f);
        }

        private bool ResolveCar()
        {
            if (chase == null) chase = GetComponent<ChaseCamera>();
            if (chase == null || chase.Target == null) return false;
            if (boundTarget != chase.Target || car == null)
            {
                // Hero car swapped (respawn/stage rebuild): move every
                // binding instead of shaking for the old car forever.
                if (crash != null) crash.Impacted -= OnImpact;
                boundTarget = chase.Target;
                car = boundTarget.GetComponent<ArcadeCarController>();
                carBody = car != null ? car.GetComponent<Rigidbody>() : null;
                crash = car != null ? car.GetComponent<CrashResponseRelay>() : null;
                if (crash != null) crash.Impacted += OnImpact;
                trauma = 0f;
                nitroPunch = 0f;
                wasNitroActive = false;
                rivalScanTimer = 0f;
            }
            else if (car != null && crash == null && Time.unscaledTime >= nextCrashBindScan)
            {
                nextCrashBindScan = Time.unscaledTime + 0.25f;
                crash = car.GetComponent<CrashResponseRelay>();
                if (crash != null) crash.Impacted += OnImpact;
            }
            return car != null;
        }
    }
}
