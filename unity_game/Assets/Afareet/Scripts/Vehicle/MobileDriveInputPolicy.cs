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

        public const float SteeringWheelDeadZoneDegrees = 2.5f;
        public const float SteeringWheelFullLockDegrees = 24f;
        // Expo softens the centre for fine high-speed corrections while
        // full roll still reaches the cap (matches
        // DriveInputCurvePolicy.TiltExpo so both paths feel the same).
        public const float SteeringWheelExpo = 1.35f;
        public const float TiltSteerSmoothingPerSecond = 10f;
        // Fast return-to-centre (NFS doc section 3): levelling the
        // device centres the steering much faster than winding lock on.
        public const float TiltSteerReleaseSmoothingPerSecond = 18f;
        // Player sensitivity slider range (section 3); 1.0 is default.
        public const float MinSteerSensitivity = 0.5f;
        public const float MaxSteerSensitivity = 1.5f;

        // Was 0.58 while rivals drive at 0.80-0.98 throttle: hands-free cruise
        // must be near-full pace; holding GO (1.0) remains the override.
        public const float TiltCruiseThrottle = 0.92f;
        public const float TiltThrottleSmoothingPerSecond = 6f;

        public static float ResolveTouchSteer(float direction)
        {
            return ResolveTouchSteer(direction, 1f);
        }

        /// <summary>
        /// Touch steer with player sensitivity: scales the capped
        /// magnitude (above 1.0 approaches full lock, below 1.0 is
        /// calmer), never exceeding +-1. Non-finite input fails safe
        /// to centre instead of propagating NaN into the controller.
        /// </summary>
        public static float ResolveTouchSteer(float direction, float sensitivity)
        {
            var magnitude = Mathf.Clamp(
                TouchSteerMagnitude * SanitizeSensitivity(sensitivity), 0f, 1f);
            return SanitizeAxis(direction) * magnitude;
        }

        public static float SanitizeSensitivity(float sensitivity)
        {
            if (float.IsNaN(sensitivity) || float.IsInfinity(sensitivity))
                return 1f;
            return Mathf.Clamp(sensitivity, MinSteerSensitivity, MaxSteerSensitivity);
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
            return ResolveSteeringWheelInput(steeringWheelDegrees, 1f);
        }

        /// <summary>
        /// Tilt steer with expo curve and player sensitivity.
        /// Sensitivity scales the roll angle, so higher sensitivity
        /// needs less physical roll for the same lock; the dead zone
        /// and the TouchSteerMagnitude cap are unchanged at 1.0.
        /// </summary>
        public static float ResolveSteeringWheelInput(
            float steeringWheelDegrees, float sensitivity)
        {
            var scaled = SanitizeFinite(steeringWheelDegrees)
                         * SanitizeSensitivity(sensitivity);
            var magnitude = Mathf.Abs(scaled);
            if (magnitude <= SteeringWheelDeadZoneDegrees)
                return 0f;

            var normalized = Mathf.InverseLerp(
                SteeringWheelDeadZoneDegrees,
                SteeringWheelFullLockDegrees,
                magnitude);

            return Mathf.Sign(scaled) *
                   Mathf.Pow(normalized, SteeringWheelExpo) *
                   TouchSteerMagnitude;
        }

        public static float SmoothTiltSteer(float current, float target, float deltaTime)
        {
            var safeCurrent = SanitizeAxis(current);
            var safeTarget = SanitizeAxis(target);
            // Unwinding toward centre or counter-steering across it
            // settles at the faster release rate (fast return-to-centre).
            var unwinding = safeCurrent != 0f &&
                            (Mathf.Abs(safeTarget) < Mathf.Abs(safeCurrent) ||
                             (safeTarget != 0f &&
                              Mathf.Sign(safeTarget) != Mathf.Sign(safeCurrent)));
            var rate = unwinding
                ? TiltSteerReleaseSmoothingPerSecond
                : TiltSteerSmoothingPerSecond;
            return SmoothToward(safeCurrent, safeTarget, deltaTime, rate);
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


        private static float SanitizeFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static float SanitizeAxis(float value)
        {
            return Mathf.Clamp(SanitizeFinite(value), -1f, 1f);
        }

        private static float SmoothToward(float current, float target, float deltaTime, float responsePerSecond)
        {
            if (!(deltaTime > 0f))
                return current;

            var blend = 1f - Mathf.Exp(-responsePerSecond * deltaTime);
            return Mathf.Lerp(current, target, blend);
        }
    }
}
