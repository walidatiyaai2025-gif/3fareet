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
            bool rearLocked,
            float driftInitiationStrength = 0f,
            bool isParkingHold = false)
        {
            Engagement = engagement;
            DecelerationMetersPerSecondSquared = decelerationMetersPerSecondSquared;
            RearGripScale = rearGripScale;
            YawKickDegreesPerSecond = yawKickDegreesPerSecond;
            RearLocked = rearLocked;
            DriftInitiationStrength = driftInitiationStrength;
            IsParkingHold = isParkingHold;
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
        /// <summary>0..1 how strongly this pull should start a drift
        /// (engagement x steering x speed envelope); HUD/AI hook.</summary>
        public float DriftInitiationStrength { get; }
        /// <summary>Engaged below parking speed: hold only, no yaw/drift.</summary>
        public bool IsParkingHold { get; }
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
        /// <summary>Speed where the yaw kick reaches full strength; below
        /// it the kick ramps in so slow pulls do not snap the nose.</summary>
        public const float KickFullSpeedMetersPerSecond = 12f;
        /// <summary>Steer expo for the kick: fine control near centre,
        /// full kick only near full lock.</summary>
        public const float KickSteerExpo = 1.3f;
        /// <summary>Deceleration taper floor at parking speed (hold).</summary>
        public const float ParkingDecelerationScale = 0.35f;
        public const float DecelerationTaperFullSpeedMetersPerSecond = 8f;

        public static float AdvanceEngagement(float engagement, bool held, float deltaTime)
        {
            if (float.IsNaN(engagement) || float.IsInfinity(engagement))
                engagement = 0f;
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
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
            var engaged = HandlingMath.Clamp01(
                float.IsNaN(engagement) ? 0f : engagement);
            var speed = Math.Abs(
                float.IsNaN(forwardSpeedMetersPerSecond)
                || float.IsInfinity(forwardSpeedMetersPerSecond)
                    ? 0f
                    : forwardSpeedMetersPerSecond);
            var steer = HandlingMath.Clamp(
                float.IsNaN(steerInput) ? 0f : steerInput, -1f, 1f);

            // Taper toward parking speed so the pull settles into a hold
            // instead of jerking through zero against reverse drive.
            var decelerationScale = HandlingMath.Lerp(
                ParkingDecelerationScale, 1f,
                HandlingMath.InverseLerp(
                    ParkingHoldSpeedMetersPerSecond,
                    DecelerationTaperFullSpeedMetersPerSecond, speed));
            var deceleration = profile.HandbrakeDecelerationMetersPerSecondSquared
                               * engaged
                               * decelerationScale
                               * HandlingMath.Clamp(surfaceGripMultiplier, 0.3f, 1.2f);
            // Never decelerate through zero into reverse in one step; the
            // caller clamps against speed, this keeps the request sane.
            if (speed < ParkingHoldSpeedMetersPerSecond)
                deceleration = Math.Min(deceleration, speed * 4f + 2f);

            var rearGripScale = HandlingMath.Lerp(1f, profile.HandbrakeRearGripScale, engaged);

            var yawKick = 0f;
            var initiationStrength = 0f;
            if (speed >= ParkingHoldSpeedMetersPerSecond && engaged > 0.05f)
            {
                // Kick ramps in with speed, grows with lock (expo) and
                // engagement, fades at very high speed so a motorway pull
                // doesn't spin the car instantly.
                var speedRamp = HandlingMath.InverseLerp(
                    ParkingHoldSpeedMetersPerSecond,
                    KickFullSpeedMetersPerSecond, speed);
                var speedFade = 1f - (0.55f * HandlingMath.InverseLerp(30f, 60f, speed));
                var direction = forwardSpeedMetersPerSecond < 0f ? -1f : 1f;
                yawKick = HandlingMath.SignedPow(steer, KickSteerExpo)
                          * engaged * MaxYawKickDegreesPerSecond
                          * speedRamp * speedFade * direction;
                initiationStrength = HandlingMath.Clamp01(
                    engaged * Math.Abs(steer) * speedRamp * speedFade);
            }

            return new HandbrakeStepResult(
                engaged,
                deceleration,
                rearGripScale,
                yawKick,
                engaged > 0.8f && speed >= ParkingHoldSpeedMetersPerSecond,
                initiationStrength,
                engaged > 0.05f && speed < ParkingHoldSpeedMetersPerSecond);
        }
    }
}
