using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Visual-only grounding presentation (U3D-VEH-002): steers and spins the
    /// factory wheel pivots and rolls/pitches/heaves the sprung body visual so
    /// the car reads as having mass and ground contact instead of sliding like
    /// a sprite. It never touches physics state; the wheels stay planted at
    /// their factory height while the body moves relative to them, which is
    /// what sells suspension travel.
    ///
    /// Expected hierarchy (built by <see cref="CarFactory"/>):
    /// - "BodyVisual" child holding the sprung body parts.
    /// - "WheelPivot ..." children (front pivots steer), each holding a
    ///   "WheelSpin" child that carries the tire/rim/hub meshes.
    /// Missing pieces are tolerated so production visuals that replace the
    /// procedural parts do not break the component.
    /// </summary>
    [RequireComponent(typeof(ArcadeCarController))]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleGroundingPresentation : MonoBehaviour
    {
        private sealed class WheelRig
        {
            public Transform Pivot;
            public Transform Spin;
            public bool IsFront;
            public float SpinDegrees;
        }

        private ArcadeCarConfig config;
        private ArcadeCarController controller;
        private Rigidbody body;
        private Transform bodyVisual;
        private Vector3 bodyVisualBasePosition;
        private readonly List<WheelRig> wheels = new List<WheelRig>();

        private Vector3 previousLocalVelocity;
        private bool hasPreviousLocalVelocity;
        private float currentSteerDegrees;
        private float currentRollDegrees;
        private float currentPitchDegrees;
        private float currentHeaveMeters;

        public int WheelCount => wheels.Count;
        public float CurrentSteerDegrees => currentSteerDegrees;
        public float CurrentRollDegrees => currentRollDegrees;
        public float CurrentPitchDegrees => currentPitchDegrees;
        public float CurrentHeaveMeters => currentHeaveMeters;

        private void Awake()
        {
            controller = GetComponent<ArcadeCarController>();
            body = GetComponent<Rigidbody>();
            DiscoverRig();
        }

        public void Configure(ArcadeCarConfig vehicleConfig)
        {
            if (vehicleConfig == null) throw new System.ArgumentNullException(nameof(vehicleConfig));
            if (!vehicleConfig.IsValid(out var error))
                throw new System.ArgumentException(error, nameof(vehicleConfig));
            config = vehicleConfig;
            if (wheels.Count == 0 && bodyVisual == null)
                DiscoverRig();
        }

        private void DiscoverRig()
        {
            wheels.Clear();
            bodyVisual = null;
            foreach (Transform child in transform)
            {
                if (child.name == "BodyVisual")
                {
                    bodyVisual = child;
                    bodyVisualBasePosition = child.localPosition;
                }
                else if (child.name.StartsWith("WheelPivot"))
                {
                    var spin = child.Find("WheelSpin");
                    if (spin == null)
                        continue;
                    wheels.Add(new WheelRig
                    {
                        Pivot = child,
                        Spin = spin,
                        // Front axle sits ahead of the origin in factory space.
                        IsFront = child.localPosition.z > 0f,
                    });
                }
            }
        }

        private void LateUpdate()
        {
            if (config == null || controller == null || body == null)
                return;

            var deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            var localVelocity = transform.InverseTransformDirection(body.linearVelocity);
            var localAcceleration = Vector3.zero;
            if (hasPreviousLocalVelocity)
                localAcceleration = (localVelocity - previousLocalVelocity) / deltaTime;
            previousLocalVelocity = localVelocity;
            hasPreviousLocalVelocity = true;

            var grounded = controller.IsGrounded;
            var smoothing = config.groundingPresentationSmoothingPerSecond;

            var steerTarget = VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(
                controller.CurrentSteerInput,
                config.maxWheelSteerDegrees,
                localVelocity.z,
                config.maxSpeedMetersPerSecond,
                config.highSpeedWheelSteerScale);
            currentSteerDegrees = VehicleGroundingPresentationPolicy.Smooth(
                currentSteerDegrees, steerTarget, smoothing, deltaTime);

            var spinDelta = VehicleGroundingPresentationPolicy.WheelSpinDeltaDegrees(
                localVelocity.z, config.wheelRadiusMeters, deltaTime);

            foreach (var wheel in wheels)
            {
                wheel.SpinDegrees = Mathf.Repeat(wheel.SpinDegrees + spinDelta, 360f);
                if (wheel.IsFront)
                    wheel.Pivot.localRotation = Quaternion.Euler(0f, currentSteerDegrees, 0f);
                wheel.Spin.localRotation = Quaternion.Euler(wheel.SpinDegrees, 0f, 0f);
            }

            if (bodyVisual == null)
                return;

            var rollTarget = VehicleGroundingPresentationPolicy.BodyRollDegrees(
                localAcceleration.x,
                config.bodyRollDegreesPerLateralAcceleration,
                config.maxBodyRollDegrees,
                grounded);
            var pitchTarget = VehicleGroundingPresentationPolicy.BodyPitchDegrees(
                localAcceleration.z,
                config.bodyPitchDegreesPerLongitudinalAcceleration,
                config.maxBodyPitchDegrees,
                grounded);
            var heaveTarget = VehicleGroundingPresentationPolicy.BodyHeaveMeters(
                localAcceleration.x,
                localAcceleration.z,
                config.bodyHeaveMetersPerAcceleration,
                config.maxBodyHeaveMeters,
                grounded);

            currentRollDegrees = VehicleGroundingPresentationPolicy.Smooth(
                currentRollDegrees, rollTarget, smoothing, deltaTime);
            currentPitchDegrees = VehicleGroundingPresentationPolicy.Smooth(
                currentPitchDegrees, pitchTarget, smoothing, deltaTime);
            currentHeaveMeters = VehicleGroundingPresentationPolicy.Smooth(
                currentHeaveMeters, heaveTarget, smoothing, deltaTime);

            bodyVisual.localRotation = Quaternion.Euler(currentPitchDegrees, 0f, currentRollDegrees);
            bodyVisual.localPosition = bodyVisualBasePosition + Vector3.up * currentHeaveMeters;
        }

        /// <summary>
        /// Clears accumulated presentation state so a teleport/recovery does not
        /// leave the body rolled or the wheels locked at a stale angle.
        /// </summary>
        public void ResetPresentation()
        {
            hasPreviousLocalVelocity = false;
            currentSteerDegrees = 0f;
            currentRollDegrees = 0f;
            currentPitchDegrees = 0f;
            currentHeaveMeters = 0f;
            foreach (var wheel in wheels)
            {
                if (wheel.IsFront)
                    wheel.Pivot.localRotation = Quaternion.identity;
            }
            if (bodyVisual != null)
            {
                bodyVisual.localRotation = Quaternion.identity;
                bodyVisual.localPosition = bodyVisualBasePosition;
            }
        }
    }
}
