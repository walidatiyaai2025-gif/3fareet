using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Keeps touch and motion-device driving predictable without changing desktop,
    /// AI, or controller input ranges. Motion helpers are deterministic/pure so the
    /// runtime HUD can smooth sensor input without embedding tuning literals.
    /// </summary>
    public static class MobileDriveInputPolicy
    {
        // Was 0.60 while rivals steer at up to 1.0: the player physically
        // could not turn as sharply as the AI and kept hitting walls.
        public const float TouchSteerMagnitude = 0.92f;
        public const float ReverseThrottle = -0.62f;
        public const float BrakeToReverseThresholdKph = 3f;

        // Wide dead zone + expo: the baseline is captured the instant
        // START is tapped, so a phone held a few degrees off neutral
        // used to become a constant one-sided pull (playtest defect).
        // 4.5 degrees of slack plus a soft centre makes small offsets
        // read as straight-ahead; full lock still arrives by 28.
        public const float SteeringWheelDeadZoneDegrees = 4.5f;
        public const float SteeringWheelFullLockDegrees = 28f;
        public const float SteeringWheelExpo = 1.35f;
        // Below this offset the baseline slowly recentres (see
        // RecentreBaseline) so gyro drift / a crooked grip washes out
        // instead of steering forever; a deliberate sustained tilt
        // beyond it is never fought.
        public const float SteeringWheelRecentreWindowDegrees = 9f;
        public const float SteeringWheelRecentrePerSecond = 0.25f;
        public const float TiltSteerSmoothingPerSecond = 10f;

        // Opt-in auto-accelerate pace ONLY (ControlSettings.
        // AutoAccelerate, default OFF). It used to be applied
        // unconditionally whenever a gyro existed, so the car drove
        // itself with no button pressed (playtest defect). Never feed
        // this to the car except through ResolveCruiseThrottle.
        public const float TiltCruiseThrottle = 0.92f;

        /// <summary>Zero unless the player explicitly enabled
        /// auto-accelerate in settings. No input = no throttle.</summary>
        public static float ResolveCruiseThrottle(bool autoAccelerateEnabled)
        {
            return autoAccelerateEnabled ? TiltCruiseThrottle : 0f;
        }

        /// <summary>
        /// Slowly walk the tilt baseline toward the current attitude
        /// while the offset is small, cancelling constant pull from a
        /// crooked calibration or gyro drift. Returns the baseline
        /// unchanged for deliberate large tilts.
        /// </summary>
        public static Quaternion RecentreBaseline(
            Quaternion baselineAttitude,
            Quaternion currentAttitude,
            float steeringWheelDegrees,
            float deltaTime)
        {
            if (deltaTime <= 0f ||
                Mathf.Abs(steeringWheelDegrees) >
                    SteeringWheelRecentreWindowDegrees)
                return baselineAttitude;
            var blend = 1f - Mathf.Exp(
                -SteeringWheelRecentrePerSecond * deltaTime);
            return Quaternion.Slerp(
                baselineAttitude, currentAttitude, blend);
        }
        public const float TiltThrottleSmoothingPerSecond = 6f;

        public static float ResolveTouchSteer(float direction)
        {
            return Mathf.Clamp(direction, -1f, 1f) * TouchSteerMagnitude;
        }

        /// <summary>
        /// Unity's gyroscope is right-handed while Unity transforms are left-handed.
        /// Convert the device attitude before doing relative-rotation math.
        /// </summary>
        public static Quaternion GyroToUnity(Quaternion attitude)
        {
            return new Quaternion(attitude.x, attitude.y, -attitude.z, -attitude.w);
        }

        /// <summary>
        /// Extracts only the twist around the device screen normal (Z axis) from the
        /// calibrated relative attitude. Pitch and yaw components are intentionally
        /// discarded so moving/tilting the phone forward or backward cannot steer.
        ///
        /// Positive result means a driver's right steering-wheel turn; negative means left.
        /// </summary>
        public static float ResolveSteeringWheelDeltaDegrees(
            Quaternion baselineAttitude,
            Quaternion currentAttitude)
        {
            var relative = Quaternion.Inverse(baselineAttitude) * currentAttitude;

            // Swing-twist decomposition around Vector3.forward. For a Z-axis twist only
            // relative.z and relative.w participate; X/Y rotations cannot leak into steer.
            var twistMagnitude = Mathf.Sqrt(
                relative.z * relative.z +
                relative.w * relative.w);

            if (twistMagnitude <= 0.000001f)
                return 0f;

            var twistZ = relative.z / twistMagnitude;
            var twistW = relative.w / twistMagnitude;
            var signedDeviceAngle =
                2f * Mathf.Atan2(twistZ, twistW) * Mathf.Rad2Deg;

            // Clockwise rotation as viewed by the driver is a right turn.
            return -Mathf.DeltaAngle(0f, signedDeviceAngle);
        }

        public static float ResolveSteeringWheelInput(float steeringWheelDegrees)
        {
            var magnitude = Mathf.Abs(steeringWheelDegrees);
            if (magnitude <= SteeringWheelDeadZoneDegrees)
                return 0f;

            var normalized = Mathf.InverseLerp(
                SteeringWheelDeadZoneDegrees,
                SteeringWheelFullLockDegrees,
                magnitude);

            return Mathf.Sign(steeringWheelDegrees) *
                   Mathf.Pow(normalized, SteeringWheelExpo) *
                   TouchSteerMagnitude;
        }

        public static float SmoothTiltSteer(float current, float target, float deltaTime)
        {
            return SmoothToward(current, target, deltaTime, TiltSteerSmoothingPerSecond);
        }

        public static float SmoothTiltThrottle(float current, float target, float deltaTime)
        {
            return SmoothToward(current, target, deltaTime, TiltThrottleSmoothingPerSecond);
        }

        public static void ResolveBrakeReverse(float speedKph, out float throttle, out bool brake)
        {
            if (speedKph > BrakeToReverseThresholdKph)
            {
                throttle = 0f;
                brake = true;
                return;
            }

            throttle = ReverseThrottle;
            brake = false;
        }


        private static float SmoothToward(float current, float target, float deltaTime, float responsePerSecond)
        {
            if (deltaTime <= 0f)
                return current;

            var blend = 1f - Mathf.Exp(-responsePerSecond * deltaTime);
            return Mathf.Lerp(current, target, blend);
        }
    }
}
