using System;

namespace Afareet.Vehicle.Handling
{
    public readonly struct HandbrakeStepResult
    {
        public HandbrakeStepResult(
            float engagement,
            float decelerationMetersPerSecondSquared,
            float rearGripScale,
            float yawKickDegreesPerSecond,
            bool rearLocked)
        {
            Engagement = engagement;
            DecelerationMetersPerSecondSquared = decelerationMetersPerSecondSquared;
            RearGripScale = rearGripScale;
            YawKickDegreesPerSecond = yawKickDegreesPerSecond;
            RearLocked = rearLocked;
        }

        /// <summary>0 released .. 1 fully pulled (ramps, never snaps).</summary>
        public float Engagement { get; }
        public float DecelerationMetersPerSecondSquared { get; }
        /// <summary>Multiplier on rear-axle grip while engaged.</summary>
        public float RearGripScale { get; }
        /// <summary>
        /// Extra yaw while pulling the brake with steering applied: this is
        /// the classic handbrake turn-in flick.
        /// </summary>
        public float YawKickDegreesPerSecond { get; }
        public bool RearLocked { get; }
    }

    /// <summary>
    /// Handbrake: locks the rear axle progressively. Distinct from the foot
    /// brake (which loads the front and keeps grip) and from the drift
    /// button abstraction: pulling it at speed with lock applied rotates
    /// the car; pulling it straight just scrubs speed; at parking speed it
    /// simply holds the car.
    /// </summary>
    public static class HandbrakePolicy
    {
        public const float EngagePerSecond = 7f;
        public const float ReleasePerSecond = 5f;
        /// <summary>Below this speed the handbrake is a parking hold, no yaw.</summary>
        public const float ParkingHoldSpeedMetersPerSecond = 2.5f;
        public const float MaxYawKickDegreesPerSecond = 65f;

        public static float AdvanceEngagement(float engagement, bool held, float deltaTime)
        {
            if (deltaTime <= 0f)
                return HandlingMath.Clamp01(engagement);
            var rate = held ? EngagePerSecond : ReleasePerSecond;
            return HandlingMath.MoveTowards(
                HandlingMath.Clamp01(engagement), held ? 1f : 0f, rate * deltaTime);
        }

        public static HandbrakeStepResult Step(
            CarClassTuningProfile profile,
            float engagement,
            float forwardSpeedMetersPerSecond,
            float steerInput,
            float surfaceGripMultiplier)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var engaged = HandlingMath.Clamp01(engagement);
            var speed = Math.Abs(forwardSpeedMetersPerSecond);
            var steer = HandlingMath.Clamp(steerInput, -1f, 1f);

            var deceleration = profile.HandbrakeDecelerationMetersPerSecondSquared
                               * engaged
                               * HandlingMath.Clamp(surfaceGripMultiplier, 0.3f, 1.2f);
            // Never decelerate through zero into reverse in one step; the
            // caller clamps against speed, this keeps the request sane.
            if (speed < ParkingHoldSpeedMetersPerSecond)
                deceleration = Math.Min(deceleration, speed * 4f + 2f);

            var rearGripScale = HandlingMath.Lerp(1f, profile.HandbrakeRearGripScale, engaged);

            var yawKick = 0f;
            if (speed >= ParkingHoldSpeedMetersPerSecond && engaged > 0.05f)
            {
                // Kick grows with lock and engagement, fades at very high
                // speed so a motorway pull doesn't spin the car instantly.
                var speedFade = 1f - (0.55f * HandlingMath.InverseLerp(30f, 60f, speed));
                var direction = forwardSpeedMetersPerSecond < 0f ? -1f : 1f;
                yawKick = steer * engaged * MaxYawKickDegreesPerSecond * speedFade * direction;
            }

            return new HandbrakeStepResult(
                engaged,
                deceleration,
                rearGripScale,
                yawKick,
                engaged > 0.8f && speed >= ParkingHoldSpeedMetersPerSecond);
        }
    }
}
