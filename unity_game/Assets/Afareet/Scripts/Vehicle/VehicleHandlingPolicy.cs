using System;

namespace Afareet.Vehicle
{
    public enum ArcadeSurfaceKind
    {
        Asphalt,
        OffRoad,
        Boost,
        Slippery
    }

    public readonly struct ArcadeSurfaceResponse
    {
        public ArcadeSurfaceResponse(float gripMultiplier, float accelerationMultiplier, float maxSpeedMultiplier)
        {
            GripMultiplier = gripMultiplier;
            AccelerationMultiplier = accelerationMultiplier;
            MaxSpeedMultiplier = maxSpeedMultiplier;
        }

        public float GripMultiplier { get; }
        public float AccelerationMultiplier { get; }
        public float MaxSpeedMultiplier { get; }
    }

    /// <summary>Traction-control assist level (Q2, NFS §3). Off disables
    /// drive limiting entirely; higher levels cut more drive as lateral
    /// slip grows past the config threshold.</summary>
    public enum TractionControlLevel
    {
        Off = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    /// <summary>Player-facing driver-assist preferences. Persisted by
    /// HandlingActivation; consumed as pure values so input/UI code never
    /// reads PlayerPrefs in the physics step. Always pass through
    /// <see cref="VehicleHandlingPolicy.NormalizeAssists"/> before use if
    /// the values came from storage or a slider.</summary>
    public readonly struct DriverAssistsSettings
    {
        public DriverAssistsSettings(
            bool steeringAssistEnabled,
            bool brakeAssistEnabled,
            TractionControlLevel tractionControl,
            bool autoAccelerateEnabled,
            float steeringSensitivity,
            float pedalSensitivity)
        {
            SteeringAssistEnabled = steeringAssistEnabled;
            BrakeAssistEnabled = brakeAssistEnabled;
            TractionControl = tractionControl;
            AutoAccelerateEnabled = autoAccelerateEnabled;
            SteeringSensitivity = steeringSensitivity;
            PedalSensitivity = pedalSensitivity;
        }

        public bool SteeringAssistEnabled { get; }
        public bool BrakeAssistEnabled { get; }
        public TractionControlLevel TractionControl { get; }
        public bool AutoAccelerateEnabled { get; }
        public float SteeringSensitivity { get; }
        public float PedalSensitivity { get; }

        /// <summary>Assists on, medium traction, auto-accelerate off
        /// (opt-in: it changes what releasing the throttle means),
        /// neutral sensitivities.</summary>
        public static DriverAssistsSettings Default => new(
            true,
            true,
            TractionControlLevel.Medium,
            false,
            VehicleHandlingPolicy.DefaultSensitivity,
            VehicleHandlingPolicy.DefaultSensitivity);
    }

    /// <summary>Data-driven assist tuning, normally built from
    /// ArcadeCarConfig so no assist magic numbers live in input code.</summary>
    public readonly struct DriverAssistsTuning
    {
        public DriverAssistsTuning(
            float steeringAssistStrength,
            float steeringAssistFullSlipMetersPerSecond,
            float brakeAssistBoost,
            float brakeAssistFullSlipMetersPerSecond,
            float tractionStrengthLow,
            float tractionStrengthMedium,
            float tractionStrengthHigh,
            float autoAccelerateThrottle)
        {
            SteeringAssistStrength = steeringAssistStrength;
            SteeringAssistFullSlipMetersPerSecond = steeringAssistFullSlipMetersPerSecond;
            BrakeAssistBoost = brakeAssistBoost;
            BrakeAssistFullSlipMetersPerSecond = brakeAssistFullSlipMetersPerSecond;
            TractionStrengthLow = tractionStrengthLow;
            TractionStrengthMedium = tractionStrengthMedium;
            TractionStrengthHigh = tractionStrengthHigh;
            AutoAccelerateThrottle = autoAccelerateThrottle;
        }

        public float SteeringAssistStrength { get; }
        public float SteeringAssistFullSlipMetersPerSecond { get; }
        public float BrakeAssistBoost { get; }
        public float BrakeAssistFullSlipMetersPerSecond { get; }
        public float TractionStrengthLow { get; }
        public float TractionStrengthMedium { get; }
        public float TractionStrengthHigh { get; }
        public float AutoAccelerateThrottle { get; }
    }

    public static class VehicleHandlingPolicy
    {
        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 1.5f;
        public const float DefaultSensitivity = 1f;

        /// <summary>Sanitizes stored/slider values: unknown traction
        /// levels fall back to Medium, non-finite sensitivities to
        /// neutral, finite ones clamp to the slider range.</summary>
        public static DriverAssistsSettings NormalizeAssists(DriverAssistsSettings settings)
        {
            var traction = settings.TractionControl;
            if (traction < TractionControlLevel.Off || traction > TractionControlLevel.High)
                traction = TractionControlLevel.Medium;
            return new DriverAssistsSettings(
                settings.SteeringAssistEnabled,
                settings.BrakeAssistEnabled,
                traction,
                settings.AutoAccelerateEnabled,
                NormalizeSensitivity(settings.SteeringSensitivity),
                NormalizeSensitivity(settings.PedalSensitivity));
        }

        public static float NormalizeSensitivity(float sensitivity)
        {
            if (float.IsNaN(sensitivity) || float.IsInfinity(sensitivity))
                return DefaultSensitivity;
            return Clamp(sensitivity, MinSensitivity, MaxSensitivity);
        }

        /// <summary>Drive-limit strength for a traction level. Off is
        /// exactly zero so LimitDriveForTraction becomes a pass-through;
        /// tuning values clamp to [0, 1] (config validation also enforces
        /// low &lt;= medium &lt;= high ordering).</summary>
        public static float TractionStrengthForLevel(
            TractionControlLevel level, DriverAssistsTuning tuning)
        {
            switch (level)
            {
                case TractionControlLevel.Off:
                    return 0f;
                case TractionControlLevel.Low:
                    return Clamp(FiniteOr(tuning.TractionStrengthLow, 0f), 0f, 1f);
                case TractionControlLevel.High:
                    return Clamp(FiniteOr(tuning.TractionStrengthHigh, 0f), 0f, 1f);
                case TractionControlLevel.Medium:
                default:
                    return Clamp(FiniteOr(tuning.TractionStrengthMedium, 0f), 0f, 1f);
            }
        }

        /// <summary>Scales an analog input axis by a sensitivity slider.
        /// Binary touch steering saturates either way, so touch callers
        /// should additionally scale their steer slew rate by the same
        /// sensitivity (see SmoothSteer rates).</summary>
        public static float ApplySensitivity(float input, float sensitivity)
        {
            return Clamp(
                FiniteOr(input, 0f) * NormalizeSensitivity(sensitivity), -1f, 1f);
        }

        /// <summary>Steering assist: as lateral slip grows toward the
        /// full-slip point, steer authority is damped by up to
        /// SteeringAssistStrength so a panicked full-lock input cannot
        /// keep winding the car around. Direction is never reversed and
        /// zero slip leaves the (sensitivity-scaled) input untouched.</summary>
        public static float ConditionSteerInput(
            float rawSteer,
            float lateralSlipMetersPerSecond,
            DriverAssistsSettings settings,
            DriverAssistsTuning tuning)
        {
            var steer = ApplySensitivity(rawSteer, settings.SteeringSensitivity);
            if (!settings.SteeringAssistEnabled)
                return steer;
            var fullSlip = tuning.SteeringAssistFullSlipMetersPerSecond;
            if (!(fullSlip > 0f) || float.IsInfinity(fullSlip))
                return steer;
            var slipProgress = Clamp(
                Math.Abs(FiniteOr(lateralSlipMetersPerSecond, 0f)) / fullSlip, 0f, 1f);
            var damping = Clamp(FiniteOr(tuning.SteeringAssistStrength, 0f), 0f, 1f) * slipProgress;
            return steer * (1f - damping);
        }

        /// <summary>Brake assist: boosts braking deceleration by up to
        /// BrakeAssistBoost, fading the boost out as lateral slip grows
        /// (ABS-like) so assisted braking cannot lock the car sideways.
        /// Disabled assist returns the base deceleration unchanged.</summary>
        public static float EffectiveBrakeDeceleration(
            float baseDecelerationMetersPerSecondSquared,
            float lateralSlipMetersPerSecond,
            DriverAssistsSettings settings,
            DriverAssistsTuning tuning)
        {
            var baseDeceleration = Math.Max(0f, FiniteOr(baseDecelerationMetersPerSecondSquared, 0f));
            if (!settings.BrakeAssistEnabled)
                return baseDeceleration;
            var fullSlip = tuning.BrakeAssistFullSlipMetersPerSecond;
            var slipProgress = fullSlip > 0f && !float.IsInfinity(fullSlip)
                ? Clamp(Math.Abs(FiniteOr(lateralSlipMetersPerSecond, 0f)) / fullSlip, 0f, 1f)
                : 0f;
            var boost = Clamp(FiniteOr(tuning.BrakeAssistBoost, 0f), 0f, 1f) * (1f - slipProgress);
            return baseDeceleration * (1f + boost);
        }

        /// <summary>Resolves throttle with pedal sensitivity and the
        /// auto-accelerate option. Explicit reverse input always wins;
        /// holding brake suppresses auto-accelerate (and any positive
        /// throttle) so the car can always be stopped; otherwise
        /// auto-accelerate holds at least the tuned throttle.</summary>
        public static float ResolveThrottleInput(
            float rawThrottle,
            bool brakeHeld,
            DriverAssistsSettings settings,
            DriverAssistsTuning tuning)
        {
            var throttle = ApplySensitivity(rawThrottle, settings.PedalSensitivity);
            if (throttle < 0f)
                return throttle;
            if (brakeHeld)
                return 0f;
            if (settings.AutoAccelerateEnabled)
            {
                var autoThrottle = Clamp(FiniteOr(tuning.AutoAccelerateThrottle, 0f), 0f, 1f);
                if (autoThrottle > throttle)
                    throttle = autoThrottle;
            }
            return throttle;
        }

        private static float FiniteOr(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }

        public const float LowSpeedSteerFactor = 0.68f;
        public const float FullSteerSpeedMetersPerSecond = 14f;

        public static float LimitDriveForTraction(
            float requestedDrive,
            float lateralSlipMetersPerSecond,
            float slipThresholdMetersPerSecond,
            float tractionStrength)
        {
            if (slipThresholdMetersPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(slipThresholdMetersPerSecond));

            var drive = Clamp(requestedDrive, -1f, 1f);
            var slip = Math.Abs(lateralSlipMetersPerSecond);
            if (slip <= slipThresholdMetersPerSecond)
                return drive;

            var progress = Clamp(
                (slip - slipThresholdMetersPerSecond) / slipThresholdMetersPerSecond,
                0f,
                1f);
            var reduction = Clamp(tractionStrength, 0f, 1f) * progress;
            return drive * (1f - reduction);
        }

        public static float SteeringSpeedFactor(float forwardSpeedMetersPerSecond)
        {
            var speed = Math.Abs(forwardSpeedMetersPerSecond);
            var progress = Clamp(speed / FullSteerSpeedMetersPerSecond, 0f, 1f);
            return LowSpeedSteerFactor + ((1f - LowSpeedSteerFactor) * progress);
        }

        public static float DriftBlend(
            bool driftRequested,
            float steerInput,
            float lateralSlipMetersPerSecond,
            float minimumSteer,
            float fullBlendSlipMetersPerSecond)
        {
            if (!driftRequested)
                return 0f;
            if (minimumSteer < 0f || minimumSteer > 1f)
                throw new ArgumentOutOfRangeException(nameof(minimumSteer));
            if (fullBlendSlipMetersPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(fullBlendSlipMetersPerSecond));

            var steerMagnitude = Math.Abs(steerInput);
            if (steerMagnitude < minimumSteer)
                return 0f;

            var steerBlend = minimumSteer >= 1f
                ? 1f
                : Clamp((steerMagnitude - minimumSteer) / (1f - minimumSteer), 0f, 1f);
            var slipBlend = Clamp(Math.Abs(lateralSlipMetersPerSecond) / fullBlendSlipMetersPerSecond, 0f, 1f);
            return steerBlend * slipBlend;
        }

        public static float EffectiveGrip(
            float normalGrip,
            float driftGrip,
            float driftBlend,
            float surfaceGripMultiplier)
        {
            if (normalGrip <= 0f)
                throw new ArgumentOutOfRangeException(nameof(normalGrip));
            if (driftGrip <= 0f || driftGrip >= normalGrip)
                throw new ArgumentOutOfRangeException(nameof(driftGrip));
            if (surfaceGripMultiplier <= 0f)
                throw new ArgumentOutOfRangeException(nameof(surfaceGripMultiplier));

            var blend = Clamp(driftBlend, 0f, 1f);
            var baseGrip = normalGrip + ((driftGrip - normalGrip) * blend);
            return baseGrip * surfaceGripMultiplier;
        }


        /// <summary>
        /// Acceleration curve: strong launch that tapers toward top speed,
        /// instead of constant force slamming into the speed clamp.
        /// speedRatio = |forward speed| / max speed.
        /// </summary>
        public static float AccelerationScale(float speedRatio)
        {
            var t = Clamp(speedRatio, 0f, 1f);
            // 1.18 at standstill -> ~0.95 mid-range -> 0.38 at top speed.
            return 1.18f - 0.80f * t * t;
        }

        /// <summary>Player steering slew rates (input units per second).</summary>
        public const float SteerAttackPerSecond = 7f;
        public const float SteerReleasePerSecond = 9f;

        /// <summary>
        /// Smooth binary touch steering so full lock arrives fast but not in
        /// a single physics step (which snapped the car into walls).
        /// </summary>
        public static float SmoothSteer(float current, float target, float deltaTime)
        {
            if (deltaTime <= 0f)
                return current;
            var clampedTarget = Clamp(target, -1f, 1f);
            var rate = Math.Abs(clampedTarget) > Math.Abs(current)
                ? SteerAttackPerSecond
                : SteerReleasePerSecond;
            var maxDelta = rate * deltaTime;
            var delta = clampedTarget - current;
            if (delta > maxDelta) delta = maxDelta;
            if (delta < -maxDelta) delta = -maxDelta;
            return Clamp(current + delta, -1f, 1f);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
