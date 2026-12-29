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
        /// <summary>Kind of the most recent real landing (None after a hop).</summary>
        public LandingKind LastLandingKind;
        /// <summary>Peak suspension compression of the last landing, 0..1.</summary>
        public float LandingCompressionPeak;
        /// <summary>Settle duration for the last landing kind, seconds.</summary>
        public float SettleSecondsCurrent;

        public static AirborneState Grounded()
        {
            return new AirborneState
            {
                IsAirborne = false,
                AirSeconds = 0f,
                SecondsSinceLanding = 99f,
                LastLandingKind = LandingKind.None,
                LandingCompressionPeak = 0f,
                SettleSecondsCurrent = AirbornePolicy.LandingSettleSeconds
            };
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
            bool justTookOff = false,
            float landingCompression = 0f,
            float suspensionCompression = 0f)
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
            LandingCompression = landingCompression;
            SuspensionCompression = suspensionCompression;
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
        /// <summary>Peak landing compression 0..1 on touchdown step, else 0.
        /// Presentation hook: body pitch/roll dip, suspension visual, thump.
        /// INTEGRATION: adapter does not consume pitch/roll/compression yet.</summary>
        public float LandingCompression { get; }
        /// <summary>Current suspension compression 0..1, decaying over the
        /// settle window after touchdown (0 airborne / fully settled).</summary>
        public float SuspensionCompression { get; }
    }

    /// <summary>
    /// Airborne handling (NFS brief §3): leaving a crest or ramp should
    /// feel floaty but controllable, and the landing should reward
    /// aligning the car with its velocity. Touchdown reports suspension
    /// compression (peak + decaying current value) and grip returns over
    /// a kind-dependent settle window from a floor, never from zero on a
    /// clean landing. Short hops over kerbs (below the grace time) never
    /// trigger landing penalties or grip loss, so bumpy streets don't
    /// punish the player.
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
        public const float HardLandingSettleSeconds = 0.55f;
        public const float CrashLandingSettleSeconds = 0.85f;
        /// <summary>Grip floor on the touchdown step, by landing kind.</summary>
        public const float SmoothLandingGripFloor = 0.65f;
        public const float HardLandingGripFloor = 0.45f;
        public const float CrashLandingGripFloor = 0.35f;
        /// <summary>Air-control authority ramp after takeoff (floor..full).</summary>
        public const float AirControlAuthorityFloor = 0.35f;
        public const float AirControlRampSeconds = 0.25f;

        public static float SettleSecondsFor(LandingKind landing)
        {
            switch (landing)
            {
                case LandingKind.Hard: return HardLandingSettleSeconds;
                case LandingKind.Crash: return CrashLandingSettleSeconds;
                case LandingKind.Smooth: return LandingSettleSeconds;
                default: return LandingSettleSeconds;
            }
        }

        public static float GripFloorFor(LandingKind landing)
        {
            switch (landing)
            {
                case LandingKind.Hard: return HardLandingGripFloor;
                case LandingKind.Crash: return CrashLandingGripFloor;
                case LandingKind.Smooth: return SmoothLandingGripFloor;
                default: return 1f;
            }
        }

        /// <summary>Peak suspension compression 0..1 for a touchdown.</summary>
        public static float LandingCompressionFor(
            LandingKind landing,
            float verticalSpeedMetersPerSecond,
            float misalignmentDegrees)
        {
            if (landing == LandingKind.None)
                return 0f;
            var fall = Math.Max(-FiniteOrZero(verticalSpeedMetersPerSecond), 0f);
            var misalignment = Math.Abs(
                HandlingMath.WrapAngleDegrees(FiniteOrZero(misalignmentDegrees)));
            var compression = (0.75f * HandlingMath.InverseLerp(2f, CrashLandingVerticalSpeed, fall))
                              + (0.35f * HandlingMath.InverseLerp(
                                     10f, CrashLandingMisalignmentDegrees, misalignment));
            return HandlingMath.Clamp01(compression);
        }

        private static float FiniteOrZero(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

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
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
                return new AirborneStepResult(
                    state, 0f, 0f, 0f, state.IsAirborne ? 0f : 1f,
                    LandingKind.None, 1f, 0f, 0f);
            verticalSpeedMetersPerSecond = FiniteOrZero(verticalSpeedMetersPerSecond);
            misalignmentDegrees = FiniteOrZero(misalignmentDegrees);

            var justTookOff = false;
            var landing = LandingKind.None;
            var retention = 1f;
            var shake = 0f;
            var controlLock = 0f;
            var landingCompression = 0f;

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
                    landingCompression = LandingCompressionFor(
                        landing, verticalSpeedMetersPerSecond, misalignmentDegrees);
                    state.LastLandingKind = landing;
                    state.LandingCompressionPeak = landingCompression;
                    state.SettleSecondsCurrent = SettleSecondsFor(landing);
                }
                else
                {
                    // Kerb hop: fully settled immediately. Previously this
                    // reset the settle clock and killed grip/yaw for
                    // LandingSettleSeconds after every bump.
                    state.LastLandingKind = LandingKind.None;
                    state.LandingCompressionPeak = 0f;
                    state.SettleSecondsCurrent = LandingSettleSeconds;
                    state.SecondsSinceLanding = LandingSettleSeconds;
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
                // brake = nose down (brake dominates if both are held),
                // steering = gentle yaw + counter-roll. Authority ramps
                // in after takeoff so a crest launch does not snap.
                var authority = HandlingMath.Lerp(
                    AirControlAuthorityFloor, 1f,
                    HandlingMath.InverseLerp(0f, AirControlRampSeconds, state.AirSeconds));
                var throttle = HandlingMath.Clamp(FiniteOrZero(throttleInput), -1f, 1f);
                pitchRate = brakeHeld
                    ? -MaxAirPitchRateDegreesPerSecond * 0.9f
                    : throttle * MaxAirPitchRateDegreesPerSecond;
                var steer = HandlingMath.Clamp(FiniteOrZero(steerInput), -1f, 1f);
                yawRate = steer * MaxAirYawRateDegreesPerSecond;
                rollRate = -steer * MaxAirRollRateDegreesPerSecond * 0.5f;
                pitchRate *= authority;
                yawRate *= authority;
                rollRate *= authority;
            }

            // Grip returns from the kind's floor over its settle window;
            // a clean landing never zeroes grip/yaw on touchdown.
            var settleSeconds = state.SettleSecondsCurrent > 0f
                ? state.SettleSecondsCurrent
                : LandingSettleSeconds;
            var settleProgress = HandlingMath.Clamp01(
                state.SecondsSinceLanding / settleSeconds);
            var gripScale = state.IsAirborne
                ? 0f
                : HandlingMath.Lerp(
                    GripFloorFor(state.LastLandingKind), 1f, settleProgress);
            var suspensionCompression = state.IsAirborne
                ? 0f
                : state.LandingCompressionPeak
                  * (float)Math.Exp(
                      -state.SecondsSinceLanding / Math.Max(settleSeconds * 0.45f, 0.01f));

            return new AirborneStepResult(
                state, pitchRate, rollRate, yawRate, gripScale,
                landing, retention, shake, controlLock, justTookOff,
                landingCompression, suspensionCompression);
        }

        public static LandingKind ClassifyLanding(
            float verticalSpeedMetersPerSecond,
            float misalignmentDegrees)
        {
            var fallSpeed = Math.Max(-FiniteOrZero(verticalSpeedMetersPerSecond), 0f);
            var misalignment = Math.Abs(
                HandlingMath.WrapAngleDegrees(FiniteOrZero(misalignmentDegrees)));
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
            var misalignment = Math.Abs(
                HandlingMath.WrapAngleDegrees(FiniteOrZero(misalignmentDegrees)));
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
            return HandlingMath.Clamp(
                (FiniteOrZero(airSeconds) - GraceAirSeconds) * 0.05f, 0f, 0.12f);
        }
    }
}
