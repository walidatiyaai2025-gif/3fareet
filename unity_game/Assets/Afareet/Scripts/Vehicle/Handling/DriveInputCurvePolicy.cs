using System;

namespace Afareet.Vehicle.Handling
{
    public enum DriveInputDevice
    {
        TouchButtons = 0,
        TiltSteer = 1,
        Gamepad = 2,
        Keyboard = 3
    }

    /// <summary>Conditioned driver input, ready for the handling step.</summary>
    public readonly struct ConditionedDriveInput
    {
        public ConditionedDriveInput(
            float steer,
            float throttle,
            float brake,
            bool handbrake,
            bool nitro)
        {
            Steer = steer;
            Throttle = throttle;
            Brake = brake;
            Handbrake = handbrake;
            Nitro = nitro;
        }

        /// <summary>-1 left .. +1 right.</summary>
        public float Steer { get; }
        /// <summary>0..1.</summary>
        public float Throttle { get; }
        /// <summary>0..1.</summary>
        public float Brake { get; }
        public bool Handbrake { get; }
        public bool Nitro { get; }
    }

    /// <summary>
    /// Per-device input conditioning: dead zones, expo curves and slew
    /// rates. Touch buttons are binary, so they get fast-but-finite slew;
    /// tilt is noisy, so it gets a dead zone plus smoothing; a gamepad
    /// stick is precise, so it gets a small dead zone and a gentle expo
    /// for fine high-speed corrections. All devices end up producing the
    /// same -1..1 steer so tuning is shared.
    /// </summary>
    public static class DriveInputCurvePolicy
    {
        // Touch: binary buttons, magnitude cap keeps some stability margin
        // (matches MobileDriveInputPolicy.TouchSteerMagnitude = 0.92).
        public const float TouchSteerMagnitude = 0.92f;
        public const float TouchSteerAttackPerSecond = 5.5f;
        public const float TouchSteerReleasePerSecond = 11f;

        // Tilt: degrees of device roll for steering-wheel style control.
        // Matches MobileDriveInputPolicy: wide dead zone so a crooked
        // calibration cannot become a constant one-sided pull.
        public const float TiltDeadZoneDegrees = 4.5f;
        public const float TiltFullLockDegrees = 28f;
        public const float TiltExpo = 1.35f;
        public const float TiltSmoothingPerSecond = 9f;

        // Gamepad stick.
        public const float GamepadDeadZone = 0.12f;
        public const float GamepadExpo = 1.5f;
        public const float GamepadTriggerDeadZone = 0.05f;
        public const float GamepadTriggerExpo = 1.25f;

        // Keyboard: digital, slightly slower attack than touch so taps
        // can meter steering.
        public const float KeyboardSteerAttackPerSecond = 5.5f;
        public const float KeyboardSteerReleasePerSecond = 9f;

        /// <summary>Binary touch steer (-1/0/+1 buttons) with slew limiting.</summary>
        public static float TouchSteer(float current, float buttonDirection, float deltaTime)
        {
            var target = HandlingMath.Clamp(buttonDirection, -1f, 1f) * TouchSteerMagnitude;
            return Slew(current, target, TouchSteerAttackPerSecond, TouchSteerReleasePerSecond, deltaTime);
        }

        /// <summary>
        /// Tilt steer from calibrated roll degrees. Positive roll = steer
        /// right. <paramref name="calibrationOffsetDegrees"/> is the roll
        /// captured when the player centred the device.
        /// </summary>
        public static float TiltSteer(
            float current,
            float rollDegrees,
            float calibrationOffsetDegrees,
            float deltaTime)
        {
            var relative = rollDegrees - calibrationOffsetDegrees;
            var magnitude = Math.Abs(relative);
            float target;
            if (magnitude <= TiltDeadZoneDegrees)
            {
                target = 0f;
            }
            else
            {
                var normalised = HandlingMath.Clamp01(
                    (magnitude - TiltDeadZoneDegrees) / (TiltFullLockDegrees - TiltDeadZoneDegrees));
                target = HandlingMath.SignedPow(normalised, TiltExpo)
                         * (relative < 0f ? -1f : 1f);
            }
            return HandlingMath.ExpDamp(
                HandlingMath.Clamp(current, -1f, 1f), target, TiltSmoothingPerSecond, deltaTime);
        }

        /// <summary>Analogue stick steer with dead zone + expo. No slew: the stick is the truth.</summary>
        public static float GamepadSteer(float stickX)
        {
            var zoned = HandlingMath.ApplyDeadZone(HandlingMath.Clamp(stickX, -1f, 1f), GamepadDeadZone);
            return HandlingMath.SignedPow(zoned, GamepadExpo);
        }

        /// <summary>Analogue trigger (throttle/brake) with dead zone + expo.</summary>
        public static float GamepadTrigger(float trigger)
        {
            var zoned = HandlingMath.ApplyDeadZone(HandlingMath.Clamp01(trigger), GamepadTriggerDeadZone);
            return HandlingMath.SignedPow(zoned, GamepadTriggerExpo);
        }

        public static float KeyboardSteer(float current, float keyDirection, float deltaTime)
        {
            var target = HandlingMath.Clamp(keyDirection, -1f, 1f);
            return Slew(current, target, KeyboardSteerAttackPerSecond, KeyboardSteerReleasePerSecond, deltaTime);
        }

        /// <summary>
        /// Speed-sensitive steering scale: full authority in town, calmer
        /// at top speed so small inputs stay precise. Applied on top of
        /// the profile yaw-rate curve for analogue devices; touch already
        /// has its magnitude cap.
        /// </summary>
        public static float SpeedSensitiveSteerScale(DriveInputDevice device, float speedRatio)
        {
            var ratio = HandlingMath.Clamp01(speedRatio);
            switch (device)
            {
                case DriveInputDevice.Gamepad:
                    return HandlingMath.Lerp(1f, 0.72f, HandlingMath.SmoothStep01(ratio));
                case DriveInputDevice.TiltSteer:
                    return HandlingMath.Lerp(1f, 0.80f, HandlingMath.SmoothStep01(ratio));
                case DriveInputDevice.TouchButtons:
                case DriveInputDevice.Keyboard:
                    return 1f;
                default:
                    throw new ArgumentOutOfRangeException(nameof(device), device, null);
            }
        }

        /// <summary>
        /// Combined pedal logic for one-button brake/reverse (touch):
        /// holding brake while moving forward brakes; once nearly stopped
        /// it becomes reverse throttle. Returns (throttle, brake) with
        /// throttle negative meaning reverse drive.
        /// </summary>
        public static void ResolveBrakeReverse(
            bool brakeHeld,
            float forwardSpeedMetersPerSecond,
            out float throttle,
            out float brake)
        {
            throttle = 0f;
            brake = 0f;
            if (!brakeHeld)
                return;
            if (forwardSpeedMetersPerSecond > 1.2f)
            {
                brake = 1f;
            }
            else
            {
                throttle = -0.62f;
            }
        }

        /// <summary>
        /// Launch control feel: throttle is softened for the first moment
        /// from standstill so full-throttle starts don't just spin wheels,
        /// then ramps to full. <paramref name="secondsSinceLaunch"/> is
        /// time since throttle was first applied from near-stop.
        /// </summary>
        public static float LaunchThrottleScale(float secondsSinceLaunch, float speedMetersPerSecond)
        {
            if (speedMetersPerSecond > 8f)
                return 1f;
            var t = HandlingMath.InverseLerp(0f, 0.55f, secondsSinceLaunch);
            return HandlingMath.Lerp(0.72f, 1f, HandlingMath.SmoothStep01(t));
        }

        private static float Slew(
            float current,
            float target,
            float attackPerSecond,
            float releasePerSecond,
            float deltaTime)
        {
            if (deltaTime <= 0f)
                return HandlingMath.Clamp(current, -1f, 1f);
            var clampedCurrent = HandlingMath.Clamp(current, -1f, 1f);
            // Attack when winding lock on or crossing centre toward the
            // other side; release when unwinding toward centre.
            var winding = Math.Abs(target) > Math.Abs(clampedCurrent)
                          || HandlingMath.Sign(target) != HandlingMath.Sign(clampedCurrent);
            var rate = winding ? attackPerSecond : releasePerSecond;
            return HandlingMath.MoveTowards(clampedCurrent, target, rate * deltaTime);
        }
    }
}
