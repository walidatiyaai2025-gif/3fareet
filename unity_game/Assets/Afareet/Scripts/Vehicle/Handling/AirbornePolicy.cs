using System;

namespace Afareet.Vehicle.Handling
{
    public enum LandingKind
    {
        None = 0,
        /// <summary>Aligned, gentle touchdown: keep almost all speed.</summary>
        Smooth = 1,
        /// <summary>Noticeable thump: some speed and composure lost.</summary>
        Hard = 2,
        /// <summary>Bad angle or huge drop: big scrub, brief control loss.</summary>
        Crash = 3
    }

    public struct AirborneState
    {
        public bool IsAirborne;
        public float AirSeconds;
        /// <summary>Airtime of the most recent jump, kept after touchdown.</summary>
        public float LastAirSeconds;
        /// <summary>Time since touchdown, for landing-recovery blending.</summary>
        public float SecondsSinceLanding;

        public static AirborneState Grounded()
        {
            return new AirborneState { IsAirborne = false, AirSeconds = 0f, SecondsSinceLanding = 99f };
        }
    }

    public readonly struct AirborneStepResult
    {
        public AirborneStepResult(
            AirborneState state,
            float pitchRateDegreesPerSecond,
            float rollRateDegreesPerSecond,
            float yawRateDegreesPerSecond,
            float gripScale,
            LandingKind landing,
            float landingSpeedRetention,
            float landingShake,
            float controlLockSeconds,
            bool justTookOff = false)
        {
            State = state;
            PitchRateDegreesPerSecond = pitchRateDegreesPerSecond;
            RollRateDegreesPerSecond = rollRateDegreesPerSecond;
            YawRateDegreesPerSecond = yawRateDegreesPerSecond;
            GripScale = gripScale;
            Landing = landing;
            LandingSpeedRetention = landingSpeedRetention;
            LandingShake = landingShake;
            ControlLockSeconds = controlLockSeconds;
            JustTookOff = justTookOff;
        }

        public AirborneState State { get; }
        /// <summary>Air control: throttle pitches nose up, brake pitches down.</summary>
        public float PitchRateDegreesPerSecond { get; }
        public float RollRateDegreesPerSecond { get; }
        /// <summary>Steering yaws slowly in the air (no tyre forces).</summary>
        public float YawRateDegreesPerSecond { get; }
        /// <summary>0 airborne .. 1 fully settled after landing.</summary>
        public float GripScale { get; }
        public LandingKind Landing { get; }
        /// <summary>Fraction of planar speed kept on touchdown (1 if no landing).</summary>
        public float LandingSpeedRetention { get; }
        /// <summary>Presentation hook 0..1.</summary>
        public float LandingShake { get; }
        public float ControlLockSeconds { get; }
        public bool JustLanded => Landing != LandingKind.None;
        public bool JustTookOff { get; }
    }

    /// <summary>
    /// Airborne handling: leaving a crest or ramp should feel floaty but
    /// controllable, and the landing should reward aligning the car with
    /// its velocity. Short hops over kerbs (below the grace time) never
    /// trigger landing penalties, so bumpy streets don't punish the player.
    /// </summary>
    public static class AirbornePolicy
    {
        /// <summary>Airtime below this is a bump, not a jump.</summary>
        public const float GraceAirSeconds = 0.18f;
        /// <summary>Downward speed (m/s) thresholds for landing severity.</summary>
        public const float HardLandingVerticalSpeed = 6.5f;
        public const float CrashLandingVerticalSpeed = 11f;
        /// <summary>Misalignment (deg between nose and velocity) thresholds.</summary>
        public const float HardLandingMisalignmentDegrees = 28f;
        public const float CrashLandingMisalignmentDegrees = 52f;
        public const float MaxAirPitchRateDegreesPerSecond = 42f;
        public const float MaxAirRollRateDegreesPerSecond = 30f;
        public const float MaxAirYawRateDegreesPerSecond = 26f;
        /// <summary>Seconds for grip to fully return after a smooth landing.</summary>
        public const float LandingSettleSeconds = 0.35f;

        public static AirborneStepResult Step(
            AirborneState state,
            bool grounded,
            float verticalSpeedMetersPerSecond,
            float misalignmentDegrees,
            float steerInput,
            float throttleInput,
            bool brakeHeld,
            float deltaTime)
        {
            if (deltaTime <= 0f)
                return new AirborneStepResult(
                    state, 0f, 0f, 0f, state.IsAirborne ? 0f : 1f,
                    LandingKind.None, 1f, 0f, 0f);

            var justTookOff = false;
            var landing = LandingKind.None;
            var retention = 1f;
            var shake = 0f;
            var controlLock = 0f;

            if (!grounded && !state.IsAirborne)
            {
                state.IsAirborne = true;
                state.AirSeconds = 0f;
                justTookOff = true;
            }

            if (state.IsAirborne && !grounded)
            {
                state.AirSeconds += deltaTime;
            }
            else if (state.IsAirborne && grounded)
            {
                // Touchdown this step.
                var airSeconds = state.AirSeconds;
                state.LastAirSeconds = airSeconds;
                state.IsAirborne = false;
                state.AirSeconds = 0f;
                state.SecondsSinceLanding = 0f;
                if (airSeconds >= GraceAirSeconds)
                {
                    landing = ClassifyLanding(verticalSpeedMetersPerSecond, misalignmentDegrees);
                    retention = SpeedRetentionFor(landing, misalignmentDegrees);
                    shake = landing == LandingKind.Smooth ? 0.12f
                        : landing == LandingKind.Hard ? 0.45f
                        : 0.85f;
                    controlLock = landing == LandingKind.Crash ? 0.45f
                        : landing == LandingKind.Hard ? 0.12f
                        : 0f;
                }
            }
            else
            {
                state.SecondsSinceLanding += deltaTime;
            }

            float pitchRate = 0f, rollRate = 0f, yawRate = 0f;
            if (state.IsAirborne)
            {
                // Arcade air control: throttle = nose up (wheel torque),
                // brake = nose down, steering = gentle yaw + counter-roll.
                var throttle = HandlingMath.Clamp(throttleInput, -1f, 1f);
                pitchRate = (throttle * MaxAirPitchRateDegreesPerSecond)
                            - (brakeHeld ? MaxAirPitchRateDegreesPerSecond * 0.9f : 0f);
                var steer = HandlingMath.Clamp(steerInput, -1f, 1f);
                yawRate = steer * MaxAirYawRateDegreesPerSecond;
                rollRate = -steer * MaxAirRollRateDegreesPerSecond * 0.5f;
            }

            var gripScale = state.IsAirborne
                ? 0f
                : HandlingMath.Clamp01(state.SecondsSinceLanding / LandingSettleSeconds);
            // A crash landing keeps grip reduced a little longer.
            if (landing == LandingKind.Crash)
                gripScale = Math.Min(gripScale, 0.35f);

            return new AirborneStepResult(
                state, pitchRate, rollRate, yawRate, gripScale,
                landing, retention, shake, controlLock, justTookOff);
        }

        public static LandingKind ClassifyLanding(
            float verticalSpeedMetersPerSecond,
            float misalignmentDegrees)
        {
            var fallSpeed = Math.Max(-verticalSpeedMetersPerSecond, 0f);
            var misalignment = Math.Abs(HandlingMath.WrapAngleDegrees(misalignmentDegrees));
            if (fallSpeed >= CrashLandingVerticalSpeed
                || misalignment >= CrashLandingMisalignmentDegrees)
                return LandingKind.Crash;
            if (fallSpeed >= HardLandingVerticalSpeed
                || misalignment >= HardLandingMisalignmentDegrees)
                return LandingKind.Hard;
            return LandingKind.Smooth;
        }

        public static float SpeedRetentionFor(LandingKind landing, float misalignmentDegrees)
        {
            var misalignment = Math.Abs(HandlingMath.WrapAngleDegrees(misalignmentDegrees));
            switch (landing)
            {
                case LandingKind.Smooth:
                    return 0.985f;
                case LandingKind.Hard:
                    return HandlingMath.Clamp(0.92f - (misalignment * 0.0015f), 0.82f, 0.92f);
                case LandingKind.Crash:
                    return HandlingMath.Clamp(0.72f - (misalignment * 0.002f), 0.5f, 0.72f);
                default:
                    return 1f;
            }
        }

        /// <summary>Nitro/style bonus earned by clean airtime, energy 0..1.</summary>
        public static float AirtimeRefill(float airSeconds, LandingKind landing)
        {
            if (landing != LandingKind.Smooth && landing != LandingKind.Hard)
                return 0f;
            return HandlingMath.Clamp((airSeconds - GraceAirSeconds) * 0.05f, 0f, 0.12f);
        }
    }
}
