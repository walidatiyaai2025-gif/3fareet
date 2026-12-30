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

    public static class VehicleHandlingPolicy
    {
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
            // 1.12 at standstill -> 0.40 at top speed (authority parity).
            return 1.12f - 0.72f * t * t;
        }

        /// <summary>Player steering slew rates (input units per second).</summary>
        // Attack slower than release: a binary button must not snap
        // to full lock, and letting go must recentre promptly.
        public const float SteerAttackPerSecond = 5.5f;
        public const float SteerReleasePerSecond = 11f;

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
