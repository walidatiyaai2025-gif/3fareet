using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-CAM-001/002: pure chase-rig math, separated from the MonoBehaviour so
    /// the presentation rules can be unit-tested without a scene.
    ///
    /// Audit findings this closes:
    /// - The old rig inherited the vehicle's pitch/roll through
    ///   Transform.TransformPoint, so the frame rolled rigidly with the car body
    ///   and read as flat/rigid. Desired position is now built from a yaw-only
    ///   heading basis with world up.
    /// - FOV only had a binary normal/nitro switch and used a frame-rate
    ///   dependent lerp factor. FOV is now speed-responsive (normal -> high
    ///   speed, nitro as the ceiling, small drift boost) and every smoothing
    ///   step uses an exponential factor, so 30 Hz and 120 Hz converge alike.
    /// - Obstruction pull-in snapped instantly and recovered instantly when the
    ///   occluder cleared. Distance is now pulled in fast and recovered slowly.
    /// </summary>
    public static class ChaseCameraRigPolicy
    {
        /// <summary>Frame-rate independent exponential damping factor in [0, 1].</summary>
        public static float DampingFactor(float ratePerSecond, float deltaTime)
        {
            if (ratePerSecond <= 0f || deltaTime <= 0f)
                return 0f;
            return 1f - Mathf.Exp(-ratePerSecond * deltaTime);
        }

        /// <summary>Absolute speed normalized against the tuning reference, in [0, 1].</summary>
        public static float Speed01(float speedKph, float referenceKph)
        {
            if (referenceKph <= 0f)
                return 0f;
            return Mathf.Clamp01(Mathf.Abs(speedKph) / referenceKph);
        }

        /// <summary>
        /// Target FOV: normal at rest, easing to the high-speed value with speed,
        /// nitro raises the floor to the nitro value, drifting adds a small boost.
        /// The result never exceeds the nitro ceiling.
        /// </summary>
        public static float ResolveFieldOfView(
            float normalFieldOfView,
            float highSpeedFieldOfView,
            float nitroFieldOfView,
            float driftBoost,
            float speed01,
            bool nitroActive,
            bool drifting)
        {
            var eased = SmoothStep(Mathf.Clamp01(speed01));
            var target = Mathf.Lerp(normalFieldOfView, highSpeedFieldOfView, eased);
            if (nitroActive)
                target = Mathf.Max(target, nitroFieldOfView);
            if (drifting)
                target += Mathf.Max(0f, driftBoost);
            return Mathf.Min(target, nitroFieldOfView);
        }

        /// <summary>
        /// Speed stretches the rig slightly backwards and upwards so the vehicle
        /// stays framed with more road visible instead of filling the screen.
        /// </summary>
        public static Vector3 ResolveOffset(
            Vector3 baseOffset,
            float speed01,
            float highSpeedExtraDistance,
            float highSpeedExtraHeight)
        {
            var eased = SmoothStep(Mathf.Clamp01(speed01));
            return new Vector3(
                baseOffset.x,
                baseOffset.y + Mathf.Max(0f, highSpeedExtraHeight) * eased,
                baseOffset.z - Mathf.Max(0f, highSpeedExtraDistance) * eased);
        }

        /// <summary>
        /// Desired camera position from a yaw-only heading: vehicle pitch and
        /// roll never tilt the camera, only its heading steers the rig.
        /// </summary>
        public static Vector3 ResolveDesiredPosition(
            Vector3 targetPosition,
            Vector3 targetForward,
            Vector3 offset)
        {
            var forward = FlattenNormalized(targetForward);
            var right = new Vector3(forward.z, 0f, -forward.x);
            return targetPosition
                + right * offset.x
                + Vector3.up * offset.y
                + forward * offset.z;
        }

        /// <summary>Look target ahead of the vehicle, raised above its center.</summary>
        public static Vector3 ResolveLookTarget(
            Vector3 targetPosition,
            Vector3 targetForward,
            float lookAheadMeters,
            float lookHeightMeters)
        {
            var forward = FlattenNormalized(targetForward);
            return targetPosition
                + forward * Mathf.Max(0f, lookAheadMeters)
                + Vector3.up * lookHeightMeters;
        }

        /// <summary>
        /// Obstruction distance: pull in immediately so geometry never clips
        /// the near plane, recover slowly so clearing an occluder does not pop
        /// the camera backwards. A negative
        /// <paramref name="nearestHitDistance"/> means "no obstruction".
        /// </summary>
        public static float ResolveObstructedDistance(
            float currentDistance,
            float desiredDistance,
            float nearestHitDistance,
            float surfacePadding,
            float minimumDistance,
            float recoverRatePerSecond,
            float deltaTime)
        {
            var ceiling = Mathf.Max(minimumDistance, desiredDistance);
            var target = ceiling;
            if (nearestHitDistance >= 0f)
                target = Mathf.Clamp(nearestHitDistance - surfacePadding, minimumDistance, ceiling);

            var current = Mathf.Clamp(currentDistance, minimumDistance, ceiling);
            if (target < current)
                return target;
            return Mathf.Lerp(current, target, DampingFactor(recoverRatePerSecond, deltaTime));
        }

        private static float SmoothStep(float value)
        {
            return value * value * (3f - 2f * value);
        }

        private static Vector3 FlattenNormalized(Vector3 forward)
        {
            var flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude > 0.000001f ? flat.normalized : Vector3.forward;
        }
    }
}
