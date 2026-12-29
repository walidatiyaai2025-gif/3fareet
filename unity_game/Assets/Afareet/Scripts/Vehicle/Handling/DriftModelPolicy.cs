using System;

namespace Afareet.Vehicle.Handling
{
    public enum DriftPhase
    {
        Grip = 0,
        /// <summary>Rear has broken loose, slip angle still building.</summary>
        Entry = 1,
        /// <summary>Holding a controlled slide around the target angle.</summary>
        Sustain = 2,
        /// <summary>Driver is straightening out; grip is coming back.</summary>
        Exit = 3
    }

    /// <summary>Persistent drift state carried between physics steps.</summary>
    public struct DriftState
    {
        public DriftPhase Phase;
        /// <summary>0 = full grip, 1 = full drift grip reduction.</summary>
        public float Blend;
        public float SecondsInDrift;
        /// <summary>Sign of the slide: +1 sliding with nose right of travel, -1 left.</summary>
        public float Direction;
        /// <summary>Accumulated style score for this single drift.</summary>
        public float Score;

        public static DriftState Neutral()
        {
            return new DriftState { Phase = DriftPhase.Grip, Blend = 0f, Direction = 0f };
        }
    }

    public readonly struct DriftStepResult
    {
        public DriftStepResult(
            DriftState state,
            float yawRateDegreesPerSecond,
            float gripPerSecond,
            float speedScrubMetersPerSecondSquared,
            float scoreRatePerSecond,
            bool justEntered,
            bool justExited,
            bool exitBoostEligible)
        {
            State = state;
            YawRateDegreesPerSecond = yawRateDegreesPerSecond;
            GripPerSecond = gripPerSecond;
            SpeedScrubMetersPerSecondSquared = speedScrubMetersPerSecondSquared;
            ScoreRatePerSecond = scoreRatePerSecond;
            JustEntered = justEntered;
            JustExited = justExited;
            ExitBoostEligible = exitBoostEligible;
        }

        public DriftState State { get; }
        /// <summary>Yaw the drift model asks for this step (additive to steering yaw).</summary>
        public float YawRateDegreesPerSecond { get; }
        /// <summary>Effective lateral-slip decay after drift blending.</summary>
        public float GripPerSecond { get; }
        /// <summary>Longitudinal speed bled by tyre scrub while sliding.</summary>
        public float SpeedScrubMetersPerSecondSquared { get; }
        public float ScoreRatePerSecond { get; }
        public bool JustEntered { get; }
        public bool JustExited { get; }
        /// <summary>Clean, long enough exit: caller may grant a small boost/nitro.</summary>
        public bool ExitBoostEligible { get; }
        public bool IsDrifting => State.Phase == DriftPhase.Entry || State.Phase == DriftPhase.Sustain;
    }

    /// <summary>
    /// Arcade-sim drift model. Entry needs speed + steering + a trigger
    /// (handbrake, sharp steer flick, or low-grip surface); once sliding,
    /// the model servos slip angle toward the profile target. Steering
    /// INTO the slide (counter-steer) widens the angle and holds it;
    /// steering with the slide or lifting off tightens/exits. A spin guard
    /// caps slip angle so a held drift never becomes an unrecoverable spin
    /// unless the driver keeps winding lock on past the guard.
    /// </summary>
    public static class DriftModelPolicy
    {
        public const float MinimumEntrySpeedMetersPerSecond = 11f;
        public const float MinimumSustainSpeedMetersPerSecond = 7f;
        public const float EntrySteerThreshold = 0.45f;
        /// <summary>Slip angle (deg) that counts as "the rear is out".</summary>
        public const float EntrySlipAngleDegrees = 9f;
        /// <summary>Slip angle below which a drift is considered finished.</summary>
        public const float ExitSlipAngleDegrees = 5f;
        /// <summary>Hard cap the spin guard defends, degrees.</summary>
        public const float SpinGuardSlipAngleDegrees = 62f;
        public const float BlendInPerSecond = 5.5f;
        public const float BlendOutPerSecond = 3.2f;
        public const float MinimumExitBoostSeconds = 1.1f;
        public const float MinimumExitBoostScore = 120f;

        /// <param name="slipAngleDegrees">
        /// Signed angle between car nose and velocity, + nose right of travel.
        /// </param>
        /// <param name="steerInput">-1 left .. +1 right, after input curves.</param>
        /// <param name="surfaceDriftEase">0..1 from SurfaceGripPolicy.</param>
        public static DriftStepResult Step(
            DriftState state,
            CarClassTuningProfile profile,
            float forwardSpeedMetersPerSecond,
            float slipAngleDegrees,
            float steerInput,
            float throttleInput,
            bool handbrakeHeld,
            float surfaceGripMultiplier,
            float surfaceDriftEase,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (deltaTime <= 0f)
                return Idle(state, profile, surfaceGripMultiplier);

            var speed = Math.Abs(forwardSpeedMetersPerSecond);
            var slip = HandlingMath.WrapAngleDegrees(slipAngleDegrees);
            var slipMagnitude = Math.Abs(slip);
            var steer = HandlingMath.Clamp(steerInput, -1f, 1f);
            var ease = HandlingMath.Clamp01(surfaceDriftEase);

            var justEntered = false;
            var justExited = false;
            var exitBoost = false;

            // ---- Phase transitions -------------------------------------
            if (state.Phase == DriftPhase.Grip || state.Phase == DriftPhase.Exit)
            {
                var trigger = handbrakeHeld
                              || Math.Abs(steer) >= EntrySteerThreshold + (0.25f * (1f - ease))
                              || slipMagnitude >= EntrySlipAngleDegrees * 1.6f;
                if (speed >= MinimumEntrySpeedMetersPerSecond
                    && slipMagnitude >= EntrySlipAngleDegrees * (1f - (0.35f * ease))
                    && trigger
                    && Math.Abs(steer) >= 0.15f)
                {
                    state.Phase = DriftPhase.Entry;
                    state.Direction = HandlingMath.Sign(slip);
                    state.SecondsInDrift = 0f;
                    state.Score = 0f;
                    justEntered = true;
                }
                else if (state.Phase == DriftPhase.Exit && state.Blend <= 0.02f)
                {
                    state.Phase = DriftPhase.Grip;
                    state.Direction = 0f;
                }
            }

            if (state.Phase == DriftPhase.Entry || state.Phase == DriftPhase.Sustain)
            {
                state.SecondsInDrift += deltaTime;
                if (state.Direction == 0f)
                    state.Direction = HandlingMath.Sign(slip);
                if (slipMagnitude >= profile.DriftTargetSlipAngleDegrees * 0.7f)
                    state.Phase = DriftPhase.Sustain;

                var straightening = slipMagnitude <= ExitSlipAngleDegrees && !handbrakeHeld;
                var tooSlow = speed < MinimumSustainSpeedMetersPerSecond;
                // Steering hard with the slide (same sign as slip) while off
                // the throttle tucks the nose back in: a deliberate exit.
                var deliberateExit = !handbrakeHeld
                                     && throttleInput < 0.15f
                                     && HandlingMath.Sign(steer) == state.Direction
                                     && Math.Abs(steer) > 0.5f;
                if (straightening || tooSlow || deliberateExit)
                {
                    exitBoost = state.SecondsInDrift >= MinimumExitBoostSeconds
                                && state.Score >= MinimumExitBoostScore
                                && !tooSlow;
                    state.Phase = DriftPhase.Exit;
                    justExited = true;
                }
            }

            // ---- Blend --------------------------------------------------
            var blendTarget = (state.Phase == DriftPhase.Entry || state.Phase == DriftPhase.Sustain)
                ? 1f
                : 0f;
            var blendRate = blendTarget > state.Blend ? BlendInPerSecond : BlendOutPerSecond;
            state.Blend = HandlingMath.MoveTowards(state.Blend, blendTarget, blendRate * deltaTime);

            // ---- Yaw servo ----------------------------------------------
            var yawRate = 0f;
            var scoreRate = 0f;
            var scrub = 0f;
            if (state.Blend > 0.01f && state.Direction != 0f)
            {
                // Counter-steer = steering opposite the slide direction.
                // It is the main angle control: full counter-steer holds /
                // widens, steering with the slide closes the angle.
                var counterSteer = HandlingMath.Clamp(-steer * state.Direction, -1f, 1f);
                var angleError = profile.DriftTargetSlipAngleDegrees - slipMagnitude;
                var servo = HandlingMath.Clamp(angleError / 25f, -1f, 1f);
                var authority = 0.45f + (0.55f * profile.CounterSteerAuthority);
                // Positive yaw (nose rotating right) grows a rightward slide.
                var desired = state.Direction
                              * ((servo * 55f) + (counterSteer * 38f * authority));
                // Spin guard: past the cap, yaw reverses regardless of input
                // unless the driver is still winding on full lock into it.
                if (slipMagnitude > SpinGuardSlipAngleDegrees && Math.Abs(steer) < 0.95f)
                    desired = -state.Direction * 70f;
                yawRate = desired * state.Blend;

                // Throttle keeps the slide alive; lifting scrubs speed and
                // lets grip return faster (handled by blend-out on exit).
                var throttleHold = HandlingMath.Clamp01(throttleInput);
                scrub = state.Blend
                        * (2.2f + (slipMagnitude * 0.09f))
                        * (1f - (0.45f * throttleHold));
                if (handbrakeHeld)
                    scrub += 3.5f * state.Blend;

                if (state.Phase == DriftPhase.Entry || state.Phase == DriftPhase.Sustain)
                {
                    // Score rewards angle * speed; chaining is the caller's job.
                    scoreRate = slipMagnitude * speed * 0.55f;
                    state.Score += scoreRate * deltaTime;
                }
            }

            var grip = HandlingMath.Lerp(
                           profile.GripPerSecond,
                           profile.DriftGripPerSecond,
                           state.Blend)
                       * Math.Max(surfaceGripMultiplier, 0.05f);

            return new DriftStepResult(
                state, yawRate, grip, scrub, scoreRate, justEntered, justExited, exitBoost);
        }

        private static DriftStepResult Idle(
            DriftState state,
            CarClassTuningProfile profile,
            float surfaceGripMultiplier)
        {
            var grip = HandlingMath.Lerp(profile.GripPerSecond, profile.DriftGripPerSecond, state.Blend)
                       * Math.Max(surfaceGripMultiplier, 0.05f);
            return new DriftStepResult(state, 0f, grip, 0f, 0f, false, false, false);
        }

        /// <summary>
        /// Signed slip angle from local velocity. + means the nose points
        /// right of the direction of travel (velocity then has a negative
        /// local-X component, hence the negated lateral speed).
        /// </summary>
        public static float SlipAngleDegrees(float localLateralSpeed, float localForwardSpeed)
        {
            if (Math.Abs(localForwardSpeed) < 0.5f && Math.Abs(localLateralSpeed) < 0.5f)
                return 0f;
            return HandlingMath.RadiansToDegrees(
                (float)Math.Atan2(-localLateralSpeed, Math.Abs(localForwardSpeed)));
        }
    }
}
