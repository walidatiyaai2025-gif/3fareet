using System;

namespace Afareet.Race.AI
{
    /// <summary>Everything the brain needs for one tick. Track-relative
    /// values (laterals, gaps) come from the adapter; race-clock values
    /// (elapsed, green light, pace gap) come from RaceDirector wiring.</summary>
    public readonly struct AiBrainInput
    {
        public float ElapsedSeconds { get; }
        /// <summary>Seconds since green; negative while on the grid.</summary>
        public float SecondsSinceGreen { get; }
        public float DistanceFromStartMeters { get; }
        public float FirstCornerDistanceMeters { get; }
        /// <summary>Race-progress gap to the player (+ = rival ahead).</summary>
        public float PaceGapMeters { get; }
        public float LineTargetSpeedKph { get; }
        public float HeadingErrorDegrees { get; }
        public float StuckSeconds { get; }
        public float NitroEnergy01 { get; }
        public AiPerception Perception { get; }

        public AiBrainInput(
            float elapsedSeconds, float secondsSinceGreen,
            float distanceFromStartMeters, float firstCornerDistanceMeters,
            float paceGapMeters, float lineTargetSpeedKph,
            float headingErrorDegrees, float stuckSeconds,
            float nitroEnergy01, AiPerception perception)
        {
            ElapsedSeconds = Math.Max(0f, AiMath.Sanitize(elapsedSeconds, 0f));
            SecondsSinceGreen = AiMath.Sanitize(secondsSinceGreen, -1f);
            DistanceFromStartMeters = Math.Max(0f, AiMath.Sanitize(distanceFromStartMeters, 0f));
            FirstCornerDistanceMeters = Math.Max(20f, AiMath.Sanitize(firstCornerDistanceMeters, 120f));
            PaceGapMeters = AiMath.Sanitize(paceGapMeters, 0f);
            LineTargetSpeedKph = Math.Max(0f, AiMath.Sanitize(lineTargetSpeedKph, 60f));
            HeadingErrorDegrees = AiMath.Sanitize(headingErrorDegrees, 0f);
            StuckSeconds = Math.Max(0f, AiMath.Sanitize(stuckSeconds, 0f));
            NitroEnergy01 = AiMath.Clamp01(nitroEnergy01);
            Perception = perception;
        }
    }

    /// <summary>One tick of driving intent. The adapter turns
    /// TargetLateralMeters into a world aim point + steering, and passes
    /// Throttle/Brake/Drift/Nitro to ArcadeCarController.SetAiInput.</summary>
    public readonly struct AiDriveCommand
    {
        public AiManoeuvre Manoeuvre { get; }
        public float TargetLateralMeters { get; }
        public float TargetSpeedKph { get; }
        public float Throttle01 { get; }
        public float Brake01 { get; }
        /// <summary>Additive steering bias -1..1 (mistake wobble, recovery damping).</summary>
        public float SteerBias { get; }
        public bool Nitro { get; }
        public bool DriftSuggested { get; }
        /// <summary>Effective pace ceiling applied this tick (0.70..0.97).</summary>
        public float PaceCeiling { get; }
        public AiMistakeKind ActiveMistake { get; }
        /// <summary>Integrator should hand this rival to RivalResetController.</summary>
        public bool RecommendReset { get; }

        public AiDriveCommand(
            AiManoeuvre manoeuvre, float targetLateralMeters, float targetSpeedKph,
            float throttle01, float brake01, float steerBias, bool nitro,
            bool driftSuggested, float paceCeiling, AiMistakeKind activeMistake,
            bool recommendReset)
        {
            Manoeuvre = manoeuvre;
            TargetLateralMeters = AiMath.Sanitize(targetLateralMeters, 0f);
            TargetSpeedKph = Math.Max(0f, AiMath.Sanitize(targetSpeedKph, 0f));
            Throttle01 = AiMath.Clamp01(throttle01);
            Brake01 = AiMath.Clamp01(brake01);
            SteerBias = AiMath.Clamp(steerBias, -1f, 1f);
            Nitro = nitro;
            DriftSuggested = driftSuggested;
            PaceCeiling = AiMath.Clamp(paceCeiling, 0f, 1f);
            ActiveMistake = activeMistake;
            RecommendReset = recommendReset;
        }
    }

    /// <summary>
    /// Stateful per-rival brain: composes the pure policies (racing line
    /// target speed, decisions, mistakes, recovery, rubber band, start
    /// grid) into one command per tick, and owns the hysteresis the pure
    /// policies deliberately lack:
    ///  - lateral target is rate-limited (no teleport swerves),
    ///  - one defensive block at a time, then a cooldown (no weaving),
    ///  - rubber-band multiplier drifts slowly (see AiRubberBandPolicy).
    /// Deterministic for a given seed and input sequence.
    /// </summary>
    public sealed class AiDriverBrain
    {
        /// <summary>Longest a single defensive cover may last, seconds.</summary>
        public const float MaxBlockSeconds = 2.5f;
        /// <summary>Cooldown before another block is allowed, seconds.</summary>
        public const float BlockCooldownSeconds = 4f;

        private readonly int seed;
        private readonly int rivalIndex;
        private readonly int gridIndex;
        private AiRubberBandState rubberBand = AiRubberBandState.Neutral;
        private float smoothedLateral;
        private bool lateralInitialized;
        private float blockSeconds;
        private float blockCooldownSeconds;

        public AiPersonalityProfile Personality { get; }
        public AiDifficultyProfile Difficulty { get; }
        public StageAiProfile Stage { get; }
        /// <summary>Pace ceiling from the most recent Step.</summary>
        public float CurrentPaceCeiling { get; private set; } = 0.85f;
        public float RubberBandMultiplier => rubberBand.Multiplier;

        public AiDriverBrain(
            int seed, int rivalIndex, int gridIndex,
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty,
            StageAiProfile stage)
        {
            this.seed = seed;
            this.rivalIndex = Math.Max(0, rivalIndex);
            this.gridIndex = Math.Max(0, gridIndex);
            Personality = personality;
            Difficulty = difficulty;
            Stage = stage;
        }

        /// <summary>Standard field construction: archetype by rival slot,
        /// tier as given, stage profile by id.</summary>
        public static AiDriverBrain ForRival(
            int rivalIndex, int gridIndex, string stageId,
            AiDifficultyTier tier, int seed = 17011)
        {
            return new AiDriverBrain(
                seed + rivalIndex * 7919, rivalIndex, gridIndex,
                AiPersonality.ForRivalSlot(rivalIndex, seed),
                AiDifficulty.For(tier),
                StageAiProfile.ForStageId(stageId));
        }

        /// <summary>Clear carried state for a restart: a stale
        /// rubber-band multiplier / lateral target / block cooldown
        /// from the aborted run must not pace the new grid. The
        /// mistake schedule stays on monotonic elapsed time.</summary>
        public void ResetForRestart()
        {
            rubberBand = AiRubberBandState.Neutral;
            smoothedLateral = 0f;
            lateralInitialized = false;
            blockSeconds = 0f;
            blockCooldownSeconds = 0f;
            CurrentPaceCeiling = 0.85f;
        }

        public AiDriveCommand Step(AiBrainInput input, float deltaSeconds)
        {
            var dt = AiMath.Clamp(deltaSeconds, 0f, 0.25f);
            var perception = input.Perception;
            var usable = perception.UsableHalfWidthMeters;

            rubberBand = AiRubberBandPolicy.Step(
                rubberBand, input.PaceGapMeters, dt, Difficulty);
            var pace = AiRubberBandPolicy.EffectivePace(
                rivalIndex, Stage.RivalPaceScale, Difficulty, rubberBand);
            CurrentPaceCeiling = pace;

            var mistake = AiMistakeScheduler.ActiveAt(
                seed, input.ElapsedSeconds, Personality, Difficulty, Stage);
            var mistakeEffect = AiMistakeScheduler.EffectAt(mistake, input.ElapsedSeconds);

            var decision = AiDecisionPolicy.Decide(perception, Personality, Difficulty);

            // One-move defence: cap block duration, then cool down.
            if (blockCooldownSeconds > 0f) blockCooldownSeconds -= dt;
            if (decision.Manoeuvre == AiManoeuvre.Block)
            {
                blockSeconds += dt;
                if (blockSeconds > MaxBlockSeconds || blockCooldownSeconds > 0f)
                {
                    decision = new AiDecision(AiManoeuvre.Cruise,
                        AiMath.Clamp(perception.LineLateralMeters, -usable, usable),
                        1f, 0f, decision.NitroAllowed, 0.3f);
                    if (blockSeconds > MaxBlockSeconds)
                    {
                        blockSeconds = 0f;
                        blockCooldownSeconds = BlockCooldownSeconds;
                    }
                }
            }
            else
            {
                blockSeconds = 0f;
            }

            var recovery = AiRecoveryPolicy.Plan(new AiRecoveryInput(
                perception.OwnLateralMeters - perception.LineLateralMeters,
                input.HeadingErrorDegrees,
                perception.OwnSpeedKph,
                input.StuckSeconds,
                usable));

            // ---- target lateral -----------------------------------------
            float desiredLateral;
            var manoeuvre = decision.Manoeuvre;
            if (recovery.IsRecovering)
            {
                manoeuvre = AiManoeuvre.Recover;
                desiredLateral = AiMath.Clamp(perception.LineLateralMeters, -usable, usable);
            }
            else
            {
                desiredLateral = decision.TargetLateralMeters + mistakeEffect.LateralOffsetMeters;
            }

            // Start phase: hold grid side, blend to the line (decisions
            // other than traffic avoidance are suppressed by blending
            // toward the grid lateral, not by ignoring safety).
            var launchThrottleCap = 1f;
            if (input.SecondsSinceGreen < 6f &&
                input.DistanceFromStartMeters < input.FirstCornerDistanceMeters)
            {
                var slot = AiStartGridPolicy.SlotFor(gridIndex, usable);
                var blend = AiStartGridPolicy.BlendToLine01(
                    input.DistanceFromStartMeters, input.FirstCornerDistanceMeters);
                if (manoeuvre != AiManoeuvre.AvoidTraffic &&
                    manoeuvre != AiManoeuvre.Recover)
                {
                    desiredLateral = AiMath.Lerp(slot.LateralMeters, desiredLateral, blend);
                }
                var reaction = AiStartGridPolicy.ReactionDelaySeconds(
                    seed, gridIndex, Personality, Difficulty);
                launchThrottleCap = Math.Min(
                    AiStartGridPolicy.LaunchThrottle01(
                        input.SecondsSinceGreen, reaction, Personality),
                    AiStartGridPolicy.FirstCornerThrottleCap01(
                        perception.RivalAheadGapMeters,
                        perception.CornerSeverity01, Personality));
                if (input.SecondsSinceGreen < 0f) launchThrottleCap = 0f;
            }

            desiredLateral = AiMath.Clamp(desiredLateral, -usable, usable);
            if (!lateralInitialized)
            {
                smoothedLateral = perception.OwnLateralMeters;
                lateralInitialized = true;
            }
            // Lateral rate limit: committed moves cross the road faster,
            // but even a full swerve takes a human-plausible time.
            var lateralSpeed = AiMath.Lerp(1.6f, 4.2f,
                Math.Max(decision.Commitment01, Personality.Aggression01 * 0.7f));
            smoothedLateral = AiMath.MoveTowards(
                smoothedLateral, desiredLateral, lateralSpeed * Math.Max(dt, 0.001f));
            smoothedLateral = AiMath.Clamp(smoothedLateral, -usable, usable);

            // ---- speed / throttle / brake --------------------------------
            // Line target speed scaled by pace; braking bravery lets the
            // rival carry a little more speed into the braking zone.
            var targetSpeed = input.LineTargetSpeedKph *
                AiMath.Lerp(0.92f, 1.05f, Personality.BrakingBravery01) *
                AiMath.Lerp(0.94f, 1.03f, pace);
            var overspeed = perception.OwnSpeedKph - targetSpeed;
            var brake = AiMath.Clamp01(overspeed / 45f);
            brake = Math.Max(brake, decision.Brake01);
            brake = Math.Max(brake, recovery.Brake01);
            brake *= mistakeEffect.BrakeScale01;
            if (mistake.Kind == AiMistakeKind.LateBrake)
                brake = Math.Min(brake, 0.85f); // never fully brake-less

            var throttle = AiMath.Clamp01(0.55f + (targetSpeed - perception.OwnSpeedKph) / 60f);
            throttle *= decision.ThrottleScale01;
            throttle *= mistakeEffect.ThrottleScale01;
            throttle = Math.Min(throttle, launchThrottleCap);
            if (recovery.IsRecovering)
                throttle = Math.Min(throttle, recovery.ThrottleCap01);
            if (brake > 0.25f) throttle = Math.Min(throttle, 0.25f);
            throttle = RivalPacePolicy.CapThrottle(throttle, pace);

            var nitro = decision.NitroAllowed &&
                        !recovery.IsRecovering &&
                        mistake.Kind == AiMistakeKind.None &&
                        input.SecondsSinceGreen > 3f &&
                        input.PaceGapMeters < 45f &&
                        perception.CornerSeverity01 < 0.18f &&
                        brake < 0.05f &&
                        input.NitroEnergy01 > 0.35f &&
                        perception.TrafficAheadGapMeters > 14f &&
                        perception.RivalAheadGapMeters > 5f;

            var drift = !recovery.IsRecovering &&
                        perception.CornerSeverity01 > 0.48f &&
                        perception.OwnSpeedKph > 65f &&
                        Personality.DriftAffinity01 > 0.45f;

            var steerBias = mistakeEffect.SteerNoise;
            if (recovery.IsRecovering)
                steerBias *= recovery.SteerGainScale01;

            return new AiDriveCommand(
                manoeuvre, smoothedLateral, targetSpeed,
                throttle, brake, steerBias, nitro, drift,
                pace, mistake.Kind, recovery.RecommendReset);
        }
    }
}
