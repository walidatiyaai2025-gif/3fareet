using UnityEngine;

namespace Afareet.Vehicle.Polish
{
    /// <summary>
    /// Self-installing chase-camera polish (execution order 965: after
    /// CameraFeelPass 960, before obstruction 1000 so offsets can never push
    /// the camera through a wall). Adds drift-angle yaw/lateral offset,
    /// speed FOV kick, landing dip, directional near-miss whoosh nudge and
    /// a scaled crash jolt on top of the rig baseline. It never writes a
    /// persistent transform state: ChaseCamera re-derives position/rotation/
    /// FOV every frame, so these bounded offsets cannot accumulate.
    /// Reduced motion (shared PlayerPrefs key, same as CameraFeelPass /
    /// AfareetPostFxPass) zeroes everything.
    /// Merge note: if the content/settings worker adds a settings toggle,
    /// point it at the same "afareet.camera.reduced_motion" key.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(965)]
    public sealed class ChaseCameraPolishPass : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";

        private Camera racingCamera;
        private ArcadeCarController car;
        private Rigidbody carBody;
        private CrashResponseRelay crash;
        private float smoothedYaw;
        private float smoothedLateral;
        private float smoothedKick;
        private float airtime;
        private float fallSpeed;
        private bool wasGrounded = true;
        private float dipDepth;
        private float dipElapsed = 1f;
        private const float DipDuration = 0.42f;
        private float whooshEnvelope;
        private float whooshSide = 1f;
        private float whooshCooldown;
        private float crashEnvelope;
        private Vector3 crashDirection = Vector3.back;
        private float rivalScanTimer;
        private ArcadeCarController[] rivals = new ArcadeCarController[0];
        private float nextBindScan;

        private static bool ReducedMotion =>
            PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var host = new GameObject("AFAREET CAMERA POLISH INSTALLER");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<Installer>();
        }

        private sealed class Installer : MonoBehaviour
        {
            private float nextScan;
            private void Update()
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    if (!camera.CompareTag("MainCamera")) continue;
                    if (camera.GetComponent<ChaseCamera>() != null &&
                        camera.GetComponent<ChaseCameraPolishPass>() == null)
                        camera.gameObject.AddComponent<ChaseCameraPolishPass>();
                }
            }
        }

        private void Awake() => racingCamera = GetComponent<Camera>();

        private void OnDestroy()
        {
            if (crash != null) crash.Impacted -= OnImpact;
        }

        private void OnImpact(float speed, Vector3 point)
        {
            crashEnvelope = Mathf.Max(crashEnvelope,
                PolishCameraPolicy.CrashKickMeters(speed, ReducedMotion));
            var away = transform.position - point;
            away.y = 0f;
            if (away.sqrMagnitude > 0.001f)
                crashDirection = away.normalized;
        }

        private void LateUpdate()
        {
            if (!ResolveCar()) return;
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            var reduced = ReducedMotion;

            // --- drift angle offset (smoothed, dead-zoned by policy) ---
            var slip = PolishCameraPolicy.SlipAngleDegrees(
                car.transform.forward, car.Velocity);
            var yawTarget = PolishCameraPolicy.DriftYawOffsetDegrees(
                slip, car.IsDrifting, reduced);
            var lateralTarget = PolishCameraPolicy.DriftLateralMeters(
                slip, car.IsDrifting, reduced);
            var blend = ChaseCameraRigPolicy.DampingFactor(6f, dt);
            smoothedYaw = Mathf.Lerp(smoothedYaw, yawTarget, blend);
            smoothedLateral = Mathf.Lerp(smoothedLateral, lateralTarget, blend);
            if (Mathf.Abs(smoothedLateral) > 0.001f)
                transform.position += transform.right * smoothedLateral;
            if (Mathf.Abs(smoothedYaw) > 0.01f)
                transform.rotation *= Quaternion.Euler(0f, smoothedYaw, 0f);

            // --- speed FOV kick on top of rig + feel offsets ---
            var kickTarget = PolishCameraPolicy.SpeedFovKick(
                car.SpeedKph, 150f, car.NitroActive,
                racingCamera.fieldOfView, reduced);
            smoothedKick = Mathf.Lerp(smoothedKick, kickTarget,
                ChaseCameraRigPolicy.DampingFactor(
                    kickTarget > smoothedKick ? 3.2f : 1.8f, dt));
            if (smoothedKick > 0.01f)
                racingCamera.fieldOfView = Mathf.Min(
                    racingCamera.fieldOfView + smoothedKick,
                    PolishCameraPolicy.FovCeilingDegrees);

            // --- landing dip ---
            UpdateLanding(dt, reduced);
            if (dipElapsed < DipDuration && dipDepth > 0f)
            {
                dipElapsed += dt;
                var profile = PolishCameraPolicy.LandingDipProfile(
                    dipElapsed / DipDuration);
                transform.position += Vector3.down * (dipDepth * profile);
            }

            // --- near-miss whoosh: directional lateral nudge away ---
            UpdateNearMiss(dt, reduced);
            if (whooshEnvelope > 0.002f)
            {
                var wobble = Mathf.Sin(Time.time * 46f) * whooshEnvelope;
                transform.position += transform.right * (-whooshSide * wobble);
                whooshEnvelope = PolishCameraPolicy.DecayEnvelope(
                    whooshEnvelope, 7f, dt);
            }

            // --- crash jolt away from contact point ---
            if (crashEnvelope > 0.002f)
            {
                var jolt = Mathf.Sin(Time.time * 58f) * crashEnvelope;
                transform.position += crashDirection * jolt;
                transform.rotation *= Quaternion.Euler(0f, 0f,
                    jolt * 6f * Mathf.Sign(crashDirection.x));
                crashEnvelope = PolishCameraPolicy.DecayEnvelope(
                    crashEnvelope, 9f, dt);
            }
        }

        private void UpdateLanding(float dt, bool reduced)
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
                var dip = PolishCameraPolicy.LandingDipMeters(
                    airtime, fallSpeed, reduced);
                if (dip > 0f)
                {
                    dipDepth = dip;
                    dipElapsed = 0f;
                }
                airtime = 0f;
                fallSpeed = 0f;
            }
            wasGrounded = grounded;
        }

        private void UpdateNearMiss(float dt, bool reduced)
        {
            whooshCooldown -= dt;
            rivalScanTimer -= dt;
            if (rivalScanTimer <= 0f)
            {
                rivalScanTimer = 0.5f;
                rivals = FindObjectsByType<ArcadeCarController>(
                    FindObjectsSortMode.None);
            }
            if (whooshCooldown > 0f || reduced) return;
            foreach (var other in rivals)
            {
                if (other == null || other == car) continue;
                var local = car.transform.InverseTransformPoint(
                    other.transform.position);
                if (Mathf.Abs(local.z) > 3.2f) continue;
                var amplitude = PolishCameraPolicy.NearMissWhooshMeters(
                    local.x, car.SpeedKph - other.SpeedKph, car.SpeedKph, reduced);
                if (amplitude <= 0f) continue;
                whooshCooldown = 1.6f;
                whooshEnvelope = amplitude;
                whooshSide = Mathf.Sign(local.x == 0f ? 1f : local.x);
                break;
            }
        }

        private bool ResolveCar()
        {
            if (car != null)
            {
                if (crash == null && Time.unscaledTime >= nextBindScan)
                {
                    nextBindScan = Time.unscaledTime + 0.25f;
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
