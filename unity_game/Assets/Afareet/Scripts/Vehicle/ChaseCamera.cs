using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-CAM-002 perspective chase rig. This component is the sole owner of
    /// camera position/rotation and of the baseline FOV each frame; the
    /// presentation and impact passes run after it (execution order 940/950)
    /// and only add bounded offsets on top of that baseline, so their offsets
    /// can no longer accumulate into the FOV frame after frame. The
    /// obstruction pass runs last (1000) and only shortens the rig distance.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(900)]
    public sealed class ChaseCamera : MonoBehaviour
    {
        public Transform Target { get; private set; }

        /// <summary>Smoothed baseline FOV before presentation offsets.</summary>
        public float BaselineFieldOfView => smoothedFieldOfView;

        private ChaseCameraConfig config;
        private Camera racingCamera;
        private ArcadeCarController targetCar;
        private float smoothedFieldOfView;

        private void Awake() => racingCamera = GetComponent<Camera>();

        private void LateUpdate()
        {
            if (Target == null || config == null) return;

            // Normal composition resolves the controller once in Configure. Keep a lazy
            // fallback for unusual initialization order without paying GetComponent every frame.
            if (targetCar == null)
                targetCar = Target.GetComponent<ArcadeCarController>();

            var speed01 = targetCar == null
                ? 0f
                : ChaseCameraRigPolicy.Speed01(targetCar.SpeedKph, config.speedReferenceKph);
            var offset = ChaseCameraRigPolicy.ResolveOffset(
                config.offset, speed01, config.highSpeedExtraDistance, config.highSpeedExtraHeight);
            var desired = ChaseCameraRigPolicy.ResolveDesiredPosition(Target.position, Target.forward, offset);
            transform.position = Vector3.Lerp(
                transform.position,
                desired,
                ChaseCameraRigPolicy.DampingFactor(config.positionDamping, Time.deltaTime));

            var lookAt = ChaseCameraRigPolicy.ResolveLookTarget(
                Target.position, Target.forward, config.lookAheadMeters, config.lookHeightMeters);
            var toLookTarget = lookAt - transform.position;
            if (toLookTarget.sqrMagnitude > 0.000001f)
            {
                var rotation = Quaternion.LookRotation(toLookTarget, Vector3.up);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    rotation,
                    ChaseCameraRigPolicy.DampingFactor(config.rotationDamping, Time.deltaTime));
            }

            var targetFieldOfView = ChaseCameraRigPolicy.ResolveFieldOfView(
                config.normalFieldOfView,
                config.highSpeedFieldOfView,
                config.nitroFieldOfView,
                config.driftFieldOfViewBoost,
                speed01,
                targetCar != null && targetCar.NitroActive,
                targetCar != null && targetCar.IsDrifting);
            smoothedFieldOfView = Mathf.Lerp(
                smoothedFieldOfView,
                targetFieldOfView,
                ChaseCameraRigPolicy.DampingFactor(config.fieldOfViewDamping, Time.deltaTime));
            racingCamera.fieldOfView = smoothedFieldOfView;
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
            smoothedFieldOfView = config.normalFieldOfView;
            racingCamera.fieldOfView = smoothedFieldOfView;

            // Snap to the rig on spawn instead of swooping in from the origin.
            transform.position = ChaseCameraRigPolicy.ResolveDesiredPosition(
                target.position, target.forward, config.offset);
            var lookAt = ChaseCameraRigPolicy.ResolveLookTarget(
                target.position, target.forward, config.lookAheadMeters, config.lookHeightMeters);
            var toLookTarget = lookAt - transform.position;
            if (toLookTarget.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(toLookTarget, Vector3.up);
        }
    }
}
