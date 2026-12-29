using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure math for the visual grounding cues (U3D-VEH-001/002): front-wheel
    /// steering angle, wheel spin, and sprung-body roll/pitch/heave targets.
    /// Kept free of scene state so the sign conventions and clamps are unit
    /// testable without a running vehicle.
    ///
    /// Sign conventions (vehicle local space, +X right, +Y up, +Z forward):
    /// - Positive steer input turns right and yaws the front wheels right.
    /// - Positive lateral acceleration (turning right) rolls the body outward:
    ///   positive roll about +Z lifts the right side, dropping the left.
    /// - Positive longitudinal acceleration squats the rear (nose up, negative
    ///   pitch about +X); braking dives the nose down (positive pitch).
    /// - Heave is a downward compression offset, so it is never positive.
    /// </summary>
    public static class VehicleGroundingPresentationPolicy
    {
        public static float WheelSteerAngleDegrees(
            float steerInput,
            float maxSteerDegrees,
            float forwardSpeedMetersPerSecond,
            float maxSpeedMetersPerSecond,
            float highSpeedSteerScale)
        {
            if (maxSteerDegrees < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxSteerDegrees));
            if (maxSpeedMetersPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(maxSpeedMetersPerSecond));
            if (highSpeedSteerScale < 0f || highSpeedSteerScale > 1f)
                throw new ArgumentOutOfRangeException(nameof(highSpeedSteerScale));

            // Full visual lock at parking speeds, easing toward the high-speed
            // scale so fast direction changes do not look like a forklift.
            var speedRatio = Mathf.Clamp01(Mathf.Abs(forwardSpeedMetersPerSecond) / maxSpeedMetersPerSecond);
            var scale = Mathf.Lerp(1f, highSpeedSteerScale, speedRatio);
            return Mathf.Clamp(steerInput, -1f, 1f) * maxSteerDegrees * scale;
        }

        public static float WheelSpinDeltaDegrees(
            float forwardSpeedMetersPerSecond,
            float wheelRadiusMeters,
            float deltaTimeSeconds)
        {
            if (wheelRadiusMeters <= 0f)
                throw new ArgumentOutOfRangeException(nameof(wheelRadiusMeters));
            if (deltaTimeSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTimeSeconds));

            // Rolling without slipping: angle = arc / radius. Positive forward
            // speed rotates the top of the wheel forward (+X rotation).
            return forwardSpeedMetersPerSecond / wheelRadiusMeters * Mathf.Rad2Deg * deltaTimeSeconds;
        }

        public static float BodyRollDegrees(
            float lateralAccelerationMetersPerSecondSquared,
            float rollDegreesPerLateralAcceleration,
            float maxRollDegrees,
            bool grounded)
        {
            if (rollDegreesPerLateralAcceleration < 0f)
                throw new ArgumentOutOfRangeException(nameof(rollDegreesPerLateralAcceleration));
            if (maxRollDegrees < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxRollDegrees));
            if (!grounded)
                return 0f;

            return Mathf.Clamp(
                lateralAccelerationMetersPerSecondSquared * rollDegreesPerLateralAcceleration,
                -maxRollDegrees,
                maxRollDegrees);
        }

        public static float BodyPitchDegrees(
            float longitudinalAccelerationMetersPerSecondSquared,
            float pitchDegreesPerLongitudinalAcceleration,
            float maxPitchDegrees,
            bool grounded)
        {
            if (pitchDegreesPerLongitudinalAcceleration < 0f)
                throw new ArgumentOutOfRangeException(nameof(pitchDegreesPerLongitudinalAcceleration));
            if (maxPitchDegrees < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxPitchDegrees));
            if (!grounded)
                return 0f;

            // Acceleration squats (nose up = negative pitch); braking dives.
            return Mathf.Clamp(
                -longitudinalAccelerationMetersPerSecondSquared * pitchDegreesPerLongitudinalAcceleration,
                -maxPitchDegrees,
                maxPitchDegrees);
        }

        public static float BodyHeaveMeters(
            float lateralAccelerationMetersPerSecondSquared,
            float longitudinalAccelerationMetersPerSecondSquared,
            float heaveMetersPerAcceleration,
            float maxHeaveMeters,
            bool grounded)
        {
            if (heaveMetersPerAcceleration < 0f)
                throw new ArgumentOutOfRangeException(nameof(heaveMetersPerAcceleration));
            if (maxHeaveMeters < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxHeaveMeters));
            if (!grounded)
                return 0f;

            var load = Mathf.Abs(lateralAccelerationMetersPerSecondSquared) +
                       Mathf.Abs(longitudinalAccelerationMetersPerSecondSquared);
            return -Mathf.Min(load * heaveMetersPerAcceleration, maxHeaveMeters);
        }

        /// <summary>
        /// Frame-rate independent exponential smoothing toward a target, so the
        /// sprung body settles like a damped spring instead of snapping.
        /// </summary>
        public static float Smooth(
            float current,
            float target,
            float smoothingPerSecond,
            float deltaTimeSeconds)
        {
            if (smoothingPerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(smoothingPerSecond));
            if (deltaTimeSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTimeSeconds));
            if (deltaTimeSeconds == 0f || smoothingPerSecond == 0f)
                return current;

            var blend = 1f - Mathf.Exp(-smoothingPerSecond * deltaTimeSeconds);
            return current + (target - current) * blend;
        }
    }
}
