using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-CAM-002 + Q3-CAMERA-001 chase rig (NFS instructions section 4).
    /// This component is the sole owner of camera position/rotation and of
    /// the baseline FOV each frame; the presentation and impact passes run
    /// after it (execution order 940/950) and only add bounded offsets on
    /// top of that baseline, so their offsets can no longer accumulate into
    /// the FOV frame after frame. The obstruction pass runs last (1000) and
    /// only shortens the rig distance.
    ///
    /// Q3 rig: Chase Near/Far + hood/bumper views (C key / CycleViewMode,
    /// persisted), speed pull-back, speed/nitro FOV ladder from config,
    /// exact critically-damped follow with target-velocity feedforward
    /// (zero steady-state lag, no overshoot), corner look-ahead from
    /// steering + lateral velocity, and a drift lateral offset. Rig state
    /// is kept internally instead of read back from the transform, so
    /// shake/obstruction offsets added by later passes never feed back
    /// into the springs. Photo mode is out of scope for Q3.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(900)]
    public sealed class ChaseCamera : MonoBehaviour
    {
        private const string ViewModePrefsKey = "afareet.camera.view_mode";

        public Transform Target { get; private set; }

        /// <summary>Current view: ChaseNear, ChaseFar, Hood or Bumper.</summary>
        public ChaseCameraViewMode ViewMode { get; private set; } = ChaseCameraViewMode.ChaseNear;

        /// <summary>True for rigid hood/bumper mounts (obstruction pass: skip these).</summary>
        public bool IsAttachedView => ChaseCameraRigPolicy.IsAttachedView(ViewMode);

        /// <summary>Smoothed baseline FOV before presentation offsets.</summary>
        public float BaselineFieldOfView => smoothedFieldOfView;

        private ChaseCameraConfig config;
        private Camera racingCamera;
        private ArcadeCarController targetCar;
        private ChaseCameraRigTuning tuning = ChaseCameraRigTuning.Default;

        private Vector3 rigPosition;
        private Vector3 rigVelocity;
        private Vector3 lookPoint;
        private Vector3 lookVelocity;
        private Vector3 previousTargetPosition;
        private float smoothedFieldOfView;
        private float fieldOfViewVelocity;
        private float smoothedSteerInput;
        private float driftBlend;
        private bool hasRigState;

        private void Awake() => racingCamera = GetComponent<Camera>();

        private void OnEnable()
        {
            // Re-enabled after e.g. a free-camera interlude: snap back to the
            // rig instead of swooping across the track. No-op pre-Configure.
            if (Target != null && config != null && hasRigState)
                SnapToRig();
        }

        private void LateUpdate()
        {
            if (Input.GetKeyDown(KeyCode.C))
                CycleViewMode();

            if (Target == null || config == null) return;
            var deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;

            // Normal composition resolves the controller once in Configure. Keep a lazy
            // fallback for unusual initialization order without paying GetComponent every frame.
            if (targetCar == null)
                targetCar = Target.GetComponent<ArcadeCarController>();

            var targetVelocity = targetCar != null
                ? targetCar.Velocity
                : (Target.position - previousTargetPosition) / deltaTime;
            previousTargetPosition = Target.position;

            var speed01 = targetCar == null
                ? ChaseCameraRigPolicy.Speed01(targetVelocity.magnitude * 3.6f, config.speedReferenceKph)
                : ChaseCameraRigPolicy.Speed01(targetCar.SpeedKph, config.speedReferenceKph);
            var lateralSlip = ChaseCameraRigPolicy.LateralSlip(targetVelocity, Target.forward);
            var drifting = targetCar != null && targetCar.IsDrifting;

            smoothedSteerInput = Mathf.Lerp(
                smoothedSteerInput,
                targetCar == null ? 0f : Mathf.Clamp(targetCar.CurrentSteerInput, -1f, 1f),
                ChaseCameraRigPolicy.DampingFactor(tuning.SteerSmoothingRatePerSecond, deltaTime));
            driftBlend = Mathf.Lerp(
                driftBlend,
                drifting ? 1f : 0f,
                ChaseCameraRigPolicy.DampingFactor(tuning.DriftBlendRatePerSecond, deltaTime));

            var attached = IsAttachedView;
            var offset = ChaseCameraRigPolicy.ResolveModeOffset(ViewMode, config.offset, tuning);
            if (!attached)
            {
                // Speed pull-back + drift lateral offset: chase views only,
                // attached mounts must never swim relative to the car.
                offset = ChaseCameraRigPolicy.ResolveOffset(
                    offset, speed01, config.highSpeedExtraDistance, config.highSpeedExtraHeight);
                offset.x += ChaseCameraRigPolicy.ResolveDriftLateralOffset(
                    lateralSlip, driftBlend, tuning);
            }

            var desired = attached
                ? ChaseCameraRigPolicy.ResolveAttachedPosition(Target.position, Target.rotation, offset)
                : ChaseCameraRigPolicy.ResolveDesiredPosition(Target.position, Target.forward, offset);

            var lookAheadMeters = ChaseCameraRigPolicy.ResolveLookAheadMeters(
                config.lookAheadMeters, speed01, tuning);
            var lookLateral = ChaseCameraRigPolicy.ResolveLookAheadLateral(
                smoothedSteerInput, lateralSlip, speed01, tuning);
            var desiredLookPoint = attached
                ? ChaseCameraRigPolicy.ResolveAttachedLookTarget(
                    Target.position, Target.rotation, lookAheadMeters, offset.y, lookLateral)
                : ChaseCameraRigPolicy.ResolveLookTarget(
                    Target.position, Target.forward, lookAheadMeters,
                    config.lookHeightMeters, lookLateral);

            if (!hasRigState
                || Vector3.Distance(rigPosition, desired) > tuning.SnapDistanceMeters)
            {
                // Spawn, teleport/reset, or return from a free camera.
                rigPosition = desired;
                rigVelocity = targetVelocity;
                lookPoint = desiredLookPoint;
                lookVelocity = targetVelocity;
                hasRigState = true;
            }
            else if (attached)
            {
                rigPosition = desired;
                rigVelocity = targetVelocity;
                lookPoint = desiredLookPoint;
                lookVelocity = targetVelocity;
            }
            else
            {
                rigPosition = ChaseCameraRigPolicy.CriticallyDampedStep(
                    rigPosition, rigVelocity, desired, targetVelocity,
                    config.positionDamping * tuning.PositionSpringOmegaScale,
                    deltaTime, out rigVelocity);
                lookPoint = ChaseCameraRigPolicy.CriticallyDampedStep(
                    lookPoint, lookVelocity, desiredLookPoint, targetVelocity,
                    config.rotationDamping * tuning.LookSpringOmegaScale,
                    deltaTime, out lookVelocity);
            }

            transform.position = rigPosition;
            var toLookPoint = lookPoint - rigPosition;
            if (toLookPoint.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(toLookPoint, Vector3.up);

            var targetFieldOfView = ChaseCameraRigPolicy.ResolveFieldOfView(
                config.normalFieldOfView,
                config.highSpeedFieldOfView,
                config.nitroFieldOfView,
                config.driftFieldOfViewBoost,
                speed01,
                targetCar != null && targetCar.NitroActive,
                drifting);
            smoothedFieldOfView = ChaseCameraRigPolicy.CriticallyDampedStep(
                smoothedFieldOfView, fieldOfViewVelocity, targetFieldOfView,
                config.fieldOfViewDamping * tuning.FieldOfViewSpringOmegaScale,
                deltaTime, out fieldOfViewVelocity);
            racingCamera.fieldOfView = smoothedFieldOfView;
        }

        /// <summary>Advance ChaseNear -> ChaseFar -> Hood -> Bumper (HUD entry point).</summary>
        public void CycleViewMode() => SetViewMode(ChaseCameraRigPolicy.NextMode(ViewMode));

        public void SetViewMode(ChaseCameraViewMode mode)
        {
            if (mode == ViewMode && hasRigState) return;
            var wasAttached = IsAttachedView;
            ViewMode = mode;
            PlayerPrefs.SetInt(ViewModePrefsKey, (int)mode);
            PlayerPrefs.Save();

            if (Target == null || config == null || !hasRigState) return;
            // ChaseNear <-> ChaseFar blends through the spring; anything
            // involving a rigid mount snaps so the camera never swoops
            // through the car body.
            if (wasAttached || IsAttachedView)
                SnapToRig();
        }

        public void Configure(Transform target, ChaseCameraConfig cameraConfig)
        {
            if (target == null) throw new System.ArgumentNullException(nameof(target));
            if (cameraConfig == null) throw new System.ArgumentNullException(nameof(cameraConfig));
            if (!cameraConfig.IsValid(out var error))
                throw new System.ArgumentException(error, nameof(cameraConfig));
            Target = target;
            targetCar = target.GetComponent<ArcadeCarController>();
            config = cameraConfig;
            tuning = ChaseCameraRigTuning.Default;

            var savedMode = PlayerPrefs.GetInt(
                ViewModePrefsKey, (int)ChaseCameraViewMode.ChaseNear);
            ViewMode = savedMode >= (int)ChaseCameraViewMode.ChaseNear
                    && savedMode <= (int)ChaseCameraViewMode.Bumper
                ? (ChaseCameraViewMode)savedMode
                : ChaseCameraViewMode.ChaseNear;

            smoothedFieldOfView = config.normalFieldOfView;
            fieldOfViewVelocity = 0f;
            racingCamera.fieldOfView = smoothedFieldOfView;
            smoothedSteerInput = 0f;
            driftBlend = 0f;
            previousTargetPosition = target.position;
            SnapToRig();
        }

        private void SnapToRig()
        {
            var offset = ChaseCameraRigPolicy.ResolveModeOffset(ViewMode, config.offset, tuning);
            rigPosition = IsAttachedView
                ? ChaseCameraRigPolicy.ResolveAttachedPosition(Target.position, Target.rotation, offset)
                : ChaseCameraRigPolicy.ResolveDesiredPosition(Target.position, Target.forward, offset);
            lookPoint = IsAttachedView
                ? ChaseCameraRigPolicy.ResolveAttachedLookTarget(
                    Target.position, Target.rotation, config.lookAheadMeters, offset.y, 0f)
                : ChaseCameraRigPolicy.ResolveLookTarget(
                    Target.position, Target.forward, config.lookAheadMeters, config.lookHeightMeters);
            rigVelocity = targetCar == null ? Vector3.zero : targetCar.Velocity;
            lookVelocity = rigVelocity;
            previousTargetPosition = Target.position;
            hasRigState = true;

            transform.position = rigPosition;
            var toLookPoint = lookPoint - rigPosition;
            if (toLookPoint.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(toLookPoint, Vector3.up);
        }
    }
}
