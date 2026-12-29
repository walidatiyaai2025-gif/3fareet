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

    /// <summary>What dedicated input started a drift (HUD/audio/score hook).</summary>
    public enum DriftInitiation
    {
        None = 0,
        Handbrake = 1,
        BrakeTap = 2,
        SharpSteer = 3,
        /// <summary>Rear stepped out on its own (low-grip surface / big slip).</summary>
        Slip = 4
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
        /// <summary>Drifts linked inside the chain window (0 = no chain).</summary>
        public int ChainCount;
        /// <summary>Seconds left to start the next drift and extend the chain.</summary>
        public float ChainWindowRemainingSeconds;
        /// <summary>Total score banked by finished drifts this run.</summary>
        public float BankedScore;
        /// <summary>Last step's steer/brake, for flick and brake-tap edges.</summary>
        public float PreviousSteer;
        public float PreviousBrake;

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
            bool exitBoostEligible,
            DriftInitiation initiation = DriftInitiation.None,
            float chainMultiplier = 1f,
            float bankedScoreThisStep = 0f)
        {
            State = state;
            YawRateDegreesPerSecond = yawRateDegreesPerSecond;
            GripPerSecond = gripPerSecond;
            SpeedScrubMetersPerSecondSquared = speedScrubMetersPerSecondSquared;
            ScoreRatePerSecond = scoreRatePerSecond;
            JustEntered = justEntered;
            JustExited = justExited;
            ExitBoostEligible = exitBoostEligible;
            Initiation = initiation;
            ChainMultiplier = chainMultiplier;
            BankedScoreThisStep = bankedScoreThisStep;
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
        /// <summary>Initiation kind on the entry step, else None.</summary>
        public DriftInitiation Initiation { get; }
        /// <summary>Score multiplier from the current chain (1 = unchained).</summary>
        public float ChainMultiplier { get; }
        /// <summary>Score banked on the exit step, else 0 (score-chain hook).</summary>
        public float BankedScoreThisStep { get; }
        public bool IsDrifting => State.Phase == DriftPhase.Entry || State.Phase == DriftPhase.Sustain;
    }

    /// <summary>
    /// Arcade-sim drift model (NFS brief §3). Dedicated initiation at
    /// speed: handbrake pull, brake-tap edge (Step overload taking brake),
    /// or a sharp steer FLICK (steer rate, so gradual grip cornering at
    /// the same lock does not drift) — none of them needs pre-existing
    /// slip, which previously made initiation chicken-and-egg and the
    /// old steer threshold unreachable under reduced touch steering. Once sliding, the model
    /// servos slip angle toward the profile target: counter-steer holds
    /// the angle near target and recovers it when past target, steering
    /// with the slide or lifting off tightens/exits. Holding the target
    /// angle on throttle scrubs least (sweet spot), so a clean drift
    /// carries more speed through a tight corner than over-sliding or
    /// braking to grip speed. Finished drifts bank score and open a
    /// chain window; re-entering inside it multiplies the next score.
    /// A spin guard caps slip angle so a held drift never becomes an
    /// unrecoverable spin unless the driver keeps winding lock on.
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
        /// <summary>Steer needed for a flick initiation on dry asphalt.
        /// Must stay below reduced touch-steer caps; low-grip surfaces
        /// lower it further via surfaceDriftEase.</summary>
        public const float SharpSteerInitiationSteer = 0.52f;
        public const float SharpSteerEaseReduction = 0.16f;
        /// <summary>|dSteer/dt| that counts as a flick, input units/s.
        /// Gradual cornering (slew-limited, ~2/s) stays in grip.</summary>
        public const float SharpSteerFlickRatePerSecond = 3.2f;
        /// <summary>Steer needed alongside a handbrake pull to initiate;
        /// a straight pull only scrubs speed (HandbrakePolicy).</summary>
        public const float HandbrakeInitiationSteer = 0.25f;
        /// <summary>Brake-tap: rising edge past this, with steering on.</summary>
        public const float BrakeTapThreshold = 0.45f;
        public const float BrakeTapInitiationSteer = 0.30f;
        /// <summary>Seconds after banking to link the next drift.</summary>
        public const float ChainWindowSeconds = 2.5f;
        public const float ChainMultiplierPerLink = 0.25f;
        public const float MaxChainMultiplier = 2.5f;
        /// <summary>Scrub scale at the target angle vs far from it.</summary>
        public const float SweetSpotScrubScale = 0.45f;
        public const float OffTargetScrubScale = 1.15f;
        /// <summary>After initiation from grip, slip needs this long to
        /// build before straightening/deliberate-exit can end the drift.</summary>
        public const float EntryGraceSeconds = 0.25f;

        public static float ChainMultiplierFor(int chainCount)
        {
            if (chainCount <= 1)
                return 1f;
            return Math.Min(
                1f + (ChainMultiplierPerLink * (chainCount - 1)),
                MaxChainMultiplier);
        }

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
            return Step(state, profile, forwardSpeedMetersPerSecond,
                slipAngleDegrees, steerInput, throttleInput, handbrakeHeld,
                0f, surfaceGripMultiplier, surfaceDriftEase, deltaTime);
        }

        /// <summary>
        /// Full step with foot-brake input, enabling brake-tap initiation.
        /// INTEGRATION: HandlingStepPolicy currently calls the overload
        /// above; pass input.Brake here to enable brake-tap in game.
        /// </summary>
        /// <param name="brakeInput">0..1 foot brake, after input curves.</param>
        public static DriftStepResult Step(
            DriftState state,
            CarClassTuningProfile profile,
            float forwardSpeedMetersPerSecond,
            float slipAngleDegrees,
            float steerInput,
            float throttleInput,
            bool handbrakeHeld,
            float brakeInput,
            float surfaceGripMultiplier,
            float surfaceDriftEase,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var steer = HandlingMath.Clamp(FiniteOrZero(steerInput), -1f, 1f);
            var brake = HandlingMath.Clamp01(FiniteOrZero(brakeInput));
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
                return Idle(state, profile, surfaceGripMultiplier, steer, brake);

            var speed = Math.Abs(FiniteOrZero(forwardSpeedMetersPerSecond));
            var slip = HandlingMath.WrapAngleDegrees(FiniteOrZero(slipAngleDegrees));
            var slipMagnitude = Math.Abs(slip);
            var throttle = HandlingMath.Clamp(FiniteOrZero(throttleInput), -1f, 1f);
            var ease = HandlingMath.Clamp01(FiniteOrZero(surfaceDriftEase));

            var justEntered = false;
            var justExited = false;
            var exitBoost = false;
            var initiation = DriftInitiation.None;
            var bankedThisStep = 0f;

            // ---- Phase transitions -------------------------------------
            if (state.Phase == DriftPhase.Grip || state.Phase == DriftPhase.Exit)
            {
                var steerMagnitude = Math.Abs(steer);
                var steerRate = Math.Abs(steer - state.PreviousSteer) / deltaTime;
                var sharpSteer = steerMagnitude
                                 >= SharpSteerInitiationSteer - (SharpSteerEaseReduction * ease)
                                 && steerRate >= SharpSteerFlickRatePerSecond;
                var brakeTap = brake >= BrakeTapThreshold
                               && state.PreviousBrake < BrakeTapThreshold
                               && steerMagnitude >= BrakeTapInitiationSteer;
                var handbrakeFlick = handbrakeHeld
                                     && steerMagnitude >= HandbrakeInitiationSteer;
                var slipEntry = slipMagnitude
                                >= EntrySlipAngleDegrees * (1f - (0.35f * ease))
                                && steerMagnitude >= 0.15f
                                && (handbrakeHeld || brakeTap || sharpSteer
                                    || steerMagnitude >= EntrySteerThreshold
                                    || slipMagnitude >= EntrySlipAngleDegrees * 1.6f);
                // Dedicated inputs initiate from grip (no pre-slip needed);
                // the servo then builds the angle. Slip entry covers the
                // rear stepping out on low-grip surfaces.
                if (speed >= MinimumEntrySpeedMetersPerSecond
                    && (handbrakeFlick || brakeTap || sharpSteer || slipEntry))
                {
                    initiation = handbrakeFlick ? DriftInitiation.Handbrake
                        : brakeTap ? DriftInitiation.BrakeTap
                        : sharpSteer ? DriftInitiation.SharpSteer
                        : DriftInitiation.Slip;
                    state.Phase = DriftPhase.Entry;
                    // Direction follows the driver's intent when slip is
                    // still small or opposed; a developed slide wins.
                    state.Direction = slipMagnitude >= EntrySlipAngleDegrees
                                      || HandlingMath.Sign(slip) == HandlingMath.Sign(steer)
                        ? HandlingMath.Sign(slip)
                        : HandlingMath.Sign(steer);
                    if (state.Direction == 0f)
                        state.Direction = HandlingMath.Sign(steer);
                    state.SecondsInDrift = 0f;
                    state.Score = 0f;
                    state.ChainCount = state.ChainWindowRemainingSeconds > 0f
                        ? state.ChainCount + 1
                        : 1;
                    state.ChainWindowRemainingSeconds = 0f;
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
                // Tank-slapper / transition: slip crossed to the other
                // side. Flip direction and keep score+chain instead of
                // servoing against a stale direction.
                if (state.SecondsInDrift >= EntryGraceSeconds
                    && slipMagnitude > ExitSlipAngleDegrees
                    && HandlingMath.Sign(slip) == -state.Direction)
                {
                    state.Direction = HandlingMath.Sign(slip);
                    state.Phase = DriftPhase.Entry;
                }
                if (slipMagnitude >= profile.DriftTargetSlipAngleDegrees * 0.7f)
                    state.Phase = DriftPhase.Sustain;

                var pastGrace = state.SecondsInDrift >= EntryGraceSeconds;
                var straightening = pastGrace
                                    && slipMagnitude <= ExitSlipAngleDegrees
                                    && !handbrakeHeld;
                var tooSlow = speed < MinimumSustainSpeedMetersPerSecond;
                // Steering hard with the slide (same sign as slip) while off
                // the throttle tucks the nose back in: a deliberate exit.
                var deliberateExit = pastGrace
                                     && !handbrakeHeld
                                     && throttle < 0.15f
                                     && HandlingMath.Sign(steer) == state.Direction
                                     && Math.Abs(steer) > 0.5f;
                if (straightening || tooSlow || deliberateExit)
                {
                    exitBoost = state.SecondsInDrift >= MinimumExitBoostSeconds
                                && state.Score >= MinimumExitBoostScore
                                && !tooSlow;
                    bankedThisStep = Math.Max(state.Score, 0f);
                    state.BankedScore += bankedThisStep;
                    state.ChainWindowRemainingSeconds = ChainWindowSeconds;
                    state.Phase = DriftPhase.Exit;
                    justExited = true;
                }
            }

            // Chain window decays only while not drifting; expiry breaks it.
            if (state.Phase == DriftPhase.Grip || state.Phase == DriftPhase.Exit)
            {
                if (state.ChainWindowRemainingSeconds > 0f && !justExited)
                {
                    state.ChainWindowRemainingSeconds =
                        Math.Max(state.ChainWindowRemainingSeconds - deltaTime, 0f);
                    if (state.ChainWindowRemainingSeconds <= 0f)
                        state.ChainCount = 0;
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
                // Asymmetric servo: past target, recovery gain is steeper
                // so counter-steer catches the slide before the spin guard.
                var servo = HandlingMath.Clamp(
                    angleError / (angleError >= 0f ? 25f : 15f), -1f, 1f);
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
                // Sweet spot: holding the profile target angle scrubs
                // least, so a clean drift outruns over-sliding and the
                // brake-to-grip line through tight corners (§3).
                var throttleHold = HandlingMath.Clamp01(throttle);
                var sweetSpot = HandlingMath.Clamp01(
                    1f - (Math.Abs(angleError)
                          / Math.Max(profile.DriftTargetSlipAngleDegrees, 1f)));
                var scrubScale = HandlingMath.Lerp(
                    OffTargetScrubScale, SweetSpotScrubScale, sweetSpot);
                scrub = state.Blend
                        * (2.2f + (slipMagnitude * 0.09f))
                        * scrubScale
                        * (1f - (0.45f * throttleHold));
                if (handbrakeHeld)
                    scrub += 3.5f * state.Blend;
                if (brake > 0f)
                    scrub += 2f * brake * state.Blend;

                if (state.Phase == DriftPhase.Entry || state.Phase == DriftPhase.Sustain)
                {
                    // Score rewards angle * speed, multiplied by chain.
                    scoreRate = slipMagnitude * speed * 0.55f
                                * ChainMultiplierFor(state.ChainCount);
                    state.Score += scoreRate * deltaTime;
                }
            }

            var grip = HandlingMath.Lerp(
                           profile.GripPerSecond,
                           profile.DriftGripPerSecond,
                           state.Blend)
                       * Math.Max(FiniteOrZero(surfaceGripMultiplier), 0.05f);

            state.PreviousSteer = steer;
            state.PreviousBrake = brake;
            return new DriftStepResult(
                state, yawRate, grip, scrub, scoreRate, justEntered, justExited,
                exitBoost, initiation, ChainMultiplierFor(state.ChainCount),
                bankedThisStep);
        }

        private static float FiniteOrZero(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static DriftStepResult Idle(
            DriftState state,
            CarClassTuningProfile profile,
            float surfaceGripMultiplier,
            float steer,
            float brake)
        {
            // Track inputs while airborne/paused so landing does not read
            // a stale steer jump as a flick or a held brake as a tap.
            state.PreviousSteer = steer;
            state.PreviousBrake = brake;
            var grip = HandlingMath.Lerp(profile.GripPerSecond, profile.DriftGripPerSecond, state.Blend)
                       * Math.Max(FiniteOrZero(surfaceGripMultiplier), 0.05f);
            return new DriftStepResult(
                state, 0f, grip, 0f, 0f, false, false, false,
                DriftInitiation.None, ChainMultiplierFor(state.ChainCount), 0f);
        }

        /// <summary>
        /// Signed slip angle from local velocity. + means the nose points
        /// right of the direction of travel (velocity then has a negative
        /// local-X component, hence the negated lateral speed).
        /// </summary>
        public static float SlipAngleDegrees(float localLateralSpeed, float localForwardSpeed)
        {
            localLateralSpeed = FiniteOrZero(localLateralSpeed);
            localForwardSpeed = FiniteOrZero(localForwardSpeed);
            if (Math.Abs(localForwardSpeed) < 0.5f && Math.Abs(localLateralSpeed) < 0.5f)
                return 0f;
            return HandlingMath.RadiansToDegrees(
                (float)Math.Atan2(-localLateralSpeed, Math.Abs(localForwardSpeed)));
        }
    }
}
