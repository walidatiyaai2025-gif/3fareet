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
    /// Player-facing per-device steer sensitivity (NFS doc section 3:
    /// tilt/touch/gamepad sensitivity sliders). 1.0 is the tuned default;
    /// values are clamped to a safe slider range and NaN falls back to
    /// default so a corrupt persisted setting can never break steering.
    /// Persistence/UI live outside this policy; callers pass the loaded
    /// value in each frame.
    /// </summary>
    public readonly struct DriveInputSensitivity
    {
        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 1.5f;
        public const float DefaultSensitivity = 1f;

        public DriveInputSensitivity(float touch, float tilt, float gamepad, float keyboard)
        {
            Touch = SanitizeSensitivity(touch);
            Tilt = SanitizeSensitivity(tilt);
            Gamepad = SanitizeSensitivity(gamepad);
            Keyboard = SanitizeSensitivity(keyboard);
        }

        public float Touch { get; }
        public float Tilt { get; }
        public float Gamepad { get; }
        public float Keyboard { get; }

        public static DriveInputSensitivity Default =>
            new DriveInputSensitivity(
                DefaultSensitivity, DefaultSensitivity,
                DefaultSensitivity, DefaultSensitivity);

        public float For(DriveInputDevice device)
        {
            switch (device)
            {
                case DriveInputDevice.TouchButtons: return Touch;
                case DriveInputDevice.TiltSteer: return Tilt;
                case DriveInputDevice.Gamepad: return Gamepad;
                case DriveInputDevice.Keyboard: return Keyboard;
                default:
                    throw new ArgumentOutOfRangeException(nameof(device), device, null);
            }
        }

        public static float SanitizeSensitivity(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return DefaultSensitivity;
            return HandlingMath.Clamp(value, MinSensitivity, MaxSensitivity);
        }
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
        public const float TouchSteerAttackPerSecond = 7f;
        public const float TouchSteerReleasePerSecond = 10f;

        // Tilt: degrees of device roll for steering-wheel style control.
        public const float TiltDeadZoneDegrees = 2.5f;
        public const float TiltFullLockDegrees = 24f;
        public const float TiltExpo = 1.35f;
        public const float TiltSmoothingPerSecond = 9f;
        // Fast return-to-centre (section 3): unwinding/counter-steering
        // settles much faster than winding lock on, so the car centres
        // promptly when the device is levelled instead of lagging behind.
        public const float TiltReleaseSmoothingPerSecond = 16f;

        // Gamepad stick.
        public const float GamepadDeadZone = 0.12f;
        public const float GamepadExpo = 1.5f;
        public const float GamepadTriggerDeadZone = 0.05f;
        public const float GamepadTriggerExpo = 1.25f;

        // Keyboard: digital, slightly slower attack than touch so taps
        // can meter steering.
        public const float KeyboardSteerAttackPerSecond = 5.5f;
        public const float KeyboardSteerReleasePerSecond = 9f;

        // Digital devices (touch/keyboard) are binary, so at top speed a
        // held button is calmed to this fraction of its low-speed lock
        // by ApplySpeedSensitiveSteer; analogue devices use the scales
        // in SpeedSensitiveSteerScale.
        public const float DigitalHighSpeedSteerFactor = 0.85f;

        /// <summary>Binary touch steer (-1/0/+1 buttons) with slew limiting.</summary>
        public static float TouchSteer(float current, float buttonDirection, float deltaTime)
        {
            return TouchSteer(current, buttonDirection, deltaTime, DriveInputSensitivity.DefaultSensitivity);
        }

        /// <summary>
        /// Touch steer with player sensitivity: sensitivity scales how
        /// fast lock winds on (attack), never the capped magnitude or
        /// the fast release, so return-to-centre stays prompt at any
        /// slider setting. First frame always moves toward the target:
        /// no dead frame beyond the slew itself (section 3 lag budget).
        /// </summary>
        public static float TouchSteer(
            float current, float buttonDirection, float deltaTime, float sensitivity)
        {
            var target = SanitizeAxis(buttonDirection) * TouchSteerMagnitude;
            var attack = TouchSteerAttackPerSecond
                         * DriveInputSensitivity.SanitizeSensitivity(sensitivity);
            return Slew(SanitizeAxis(current), target, attack, TouchSteerReleasePerSecond, deltaTime);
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
            return TiltSteer(
                current, rollDegrees, calibrationOffsetDegrees, deltaTime,
                DriveInputSensitivity.DefaultSensitivity);
        }

        /// <summary>
        /// Tilt steer with player sensitivity: sensitivity scales the
        /// roll angle before the expo curve, so higher sensitivity needs
        /// less physical roll for the same lock. Unwinding toward centre
        /// (or counter-steering across it) uses the faster release rate.
        /// </summary>
        public static float TiltSteer(
            float current,
            float rollDegrees,
            float calibrationOffsetDegrees,
            float deltaTime,
            float sensitivity)
        {
            var relative = (SanitizeFinite(rollDegrees) - SanitizeFinite(calibrationOffsetDegrees))
                           * DriveInputSensitivity.SanitizeSensitivity(sensitivity);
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
            var clampedCurrent = SanitizeAxis(current);
            var unwinding = clampedCurrent != 0f
                            && (Math.Abs(target) < Math.Abs(clampedCurrent)
                                || HandlingMath.Sign(target) == -HandlingMath.Sign(clampedCurrent));
            var rate = unwinding ? TiltReleaseSmoothingPerSecond : TiltSmoothingPerSecond;
            return HandlingMath.ExpDamp(clampedCurrent, target, rate, deltaTime);
        }

        /// <summary>Analogue stick steer with dead zone + expo. No slew: the stick is the truth.</summary>
        public static float GamepadSteer(float stickX)
        {
            return GamepadSteer(stickX, DriveInputSensitivity.DefaultSensitivity);
        }

        /// <summary>
        /// Stick steer with player sensitivity applied after the expo
        /// curve: above 1.0 full lock is reached before full deflection,
        /// below 1.0 the whole range is calmer. Output stays in -1..1.
        /// </summary>
        public static float GamepadSteer(float stickX, float sensitivity)
        {
            var zoned = HandlingMath.ApplyDeadZone(SanitizeAxis(stickX), GamepadDeadZone);
            var curved = HandlingMath.SignedPow(zoned, GamepadExpo);
            return HandlingMath.Clamp(
                curved * DriveInputSensitivity.SanitizeSensitivity(sensitivity), -1f, 1f);
        }

        /// <summary>Analogue trigger (throttle/brake) with dead zone + expo.</summary>
        public static float GamepadTrigger(float trigger)
        {
            var zoned = HandlingMath.ApplyDeadZone(
                HandlingMath.Clamp01(SanitizeFinite(trigger)), GamepadTriggerDeadZone);
            return HandlingMath.SignedPow(zoned, GamepadTriggerExpo);
        }

        public static float KeyboardSteer(float current, float keyDirection, float deltaTime)
        {
            return KeyboardSteer(
                current, keyDirection, deltaTime, DriveInputSensitivity.DefaultSensitivity);
        }

        /// <summary>Keyboard steer; sensitivity scales attack rate like touch.</summary>
        public static float KeyboardSteer(
            float current, float keyDirection, float deltaTime, float sensitivity)
        {
            var target = SanitizeAxis(keyDirection);
            var attack = KeyboardSteerAttackPerSecond
                         * DriveInputSensitivity.SanitizeSensitivity(sensitivity);
            return Slew(
                SanitizeAxis(current), target, attack, KeyboardSteerReleasePerSecond, deltaTime);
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
        /// Full section-3 speed-sensitive steering for every device:
        /// analogue devices use SpeedSensitiveSteerScale, digital
        /// touch/keyboard lock is calmed toward
        /// DigitalHighSpeedSteerFactor at top speed so a held button
        /// cannot demand full low-speed lock at 200+ km/h. Low-speed
        /// authority is untouched (scale 1 at speedRatio 0), and the
        /// result never exceeds the input magnitude or flips its sign.
        /// This is the single seam the HUD/controller integration should
        /// call after per-device conditioning.
        /// </summary>
        public static float ApplySpeedSensitiveSteer(
            DriveInputDevice device, float steer, float speedRatio)
        {
            var ratio = HandlingMath.Clamp01(SanitizeFinite(speedRatio));
            float scale;
            switch (device)
            {
                case DriveInputDevice.Gamepad:
                case DriveInputDevice.TiltSteer:
                    scale = SpeedSensitiveSteerScale(device, ratio);
                    break;
                case DriveInputDevice.TouchButtons:
                case DriveInputDevice.Keyboard:
                    scale = HandlingMath.Lerp(
                        1f, DigitalHighSpeedSteerFactor, HandlingMath.SmoothStep01(ratio));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(device), device, null);
            }
            return SanitizeAxis(steer) * scale;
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

        // HandlingMath.Clamp maps NaN to its minimum, which for a steer
        // axis would mean sudden full-left lock. Raw device input must
        // fail safe to centre instead, so every entry point sanitises.
        private static float SanitizeFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static float SanitizeAxis(float value)
        {
            return HandlingMath.Clamp(SanitizeFinite(value), -1f, 1f);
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
