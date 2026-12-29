using System;

namespace Afareet.Race.AI
{
    /// <summary>Original mistake flavours. A mistake is a brief, bounded
    /// driving error the rival then recovers from — never a teleport,
    /// spin-out script or rubber-band cheat.</summary>
    public enum AiMistakeKind
    {
        None = 0,
        /// <summary>Brakes later/less for the next corner, runs wide.</summary>
        LateBrake = 1,
        /// <summary>Drifts off the racing line toward the outside.</summary>
        WideLine = 2,
        /// <summary>Gets on the throttle early, small rear-end wobble.</summary>
        EarlyThrottle = 3,
        /// <summary>Steering correction oscillation on a straight.</summary>
        SteeringWobble = 4
    }

    public readonly struct AiMistakeEvent
    {
        public AiMistakeKind Kind { get; }
        public float StartSeconds { get; }
        public float DurationSeconds { get; }
        /// <summary>0..1 size of the error.</summary>
        public float Magnitude01 { get; }
        /// <summary>Direction of the error: -1 left, +1 right.</summary>
        public float Side { get; }

        public AiMistakeEvent(AiMistakeKind kind, float startSeconds,
            float durationSeconds, float magnitude01, float side)
        {
            Kind = kind;
            StartSeconds = Math.Max(0f, AiMath.Sanitize(startSeconds, 0f));
            DurationSeconds = AiMath.Clamp(durationSeconds, 0.1f, 4f);
            Magnitude01 = AiMath.Clamp01(magnitude01);
            Side = side < 0f ? -1f : 1f;
        }

        public bool IsActiveAt(float elapsedSeconds) =>
            Kind != AiMistakeKind.None &&
            elapsedSeconds >= StartSeconds &&
            elapsedSeconds < StartSeconds + DurationSeconds;
    }

    /// <summary>How an active mistake perturbs this tick's command.</summary>
    public readonly struct AiMistakeEffect
    {
        public float LateralOffsetMeters { get; }
        /// <summary>Multiplier on brake demand (LateBrake &lt; 1).</summary>
        public float BrakeScale01 { get; }
        /// <summary>Multiplier on throttle demand.</summary>
        public float ThrottleScale01 { get; }
        /// <summary>Additive steering noise -1..1 (wobble).</summary>
        public float SteerNoise { get; }

        public AiMistakeEffect(float lateralOffsetMeters, float brakeScale01,
            float throttleScale01, float steerNoise)
        {
            LateralOffsetMeters = AiMath.Sanitize(lateralOffsetMeters, 0f);
            BrakeScale01 = AiMath.Clamp01(brakeScale01);
            ThrottleScale01 = AiMath.Clamp01(throttleScale01);
            SteerNoise = AiMath.Clamp(steerNoise, -1f, 1f);
        }

        public static AiMistakeEffect None => new AiMistakeEffect(0f, 1f, 1f, 0f);
    }

    /// <summary>
    /// Deterministic mistake scheduler. Mistakes are a pure function of
    /// (seed, event index, personality, difficulty, stage): the same rival
    /// makes the same mistakes at the same race times on every run, which
    /// keeps replays/tests stable while still feeling human in a race.
    /// Mean interval shrinks for erratic/aggressive rivals, low difficulty
    /// and hazardous stages; magnitude shrinks with consistency/difficulty.
    /// </summary>
    public static class AiMistakeScheduler
    {
        /// <summary>Mean seconds between mistakes for an average rival.</summary>
        public const float BaseMeanIntervalSeconds = 55f;
        /// <summary>No mistakes in the opening seconds (grid chaos is enough).</summary>
        public const float FirstMistakeEarliestSeconds = 18f;

        public static float MeanIntervalSeconds(
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty,
            StageAiProfile stage)
        {
            var rate = personality.MistakeRateScale *
                       difficulty.MistakeRateScale *
                       stage.MistakeEnvironmentScale;
            return AiMath.Clamp(BaseMeanIntervalSeconds / Math.Max(0.05f, rate), 9f, 240f);
        }

        /// <summary>The index-th mistake (0-based) for this rival.</summary>
        public static AiMistakeEvent EventForIndex(
            int seed, int index,
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty,
            StageAiProfile stage)
        {
            if (index < 0) index = 0;
            var mean = MeanIntervalSeconds(personality, difficulty, stage);
            var jitter = AiMath.Hash01(seed, 5000 + index * 131);
            var start = FirstMistakeEarliestSeconds +
                        index * mean + jitter * mean * 0.6f;
            var kindRoll = AiMath.Hash01(seed, 5100 + index * 131);
            var kind = PickKind(personality.Archetype, kindRoll);
            var magnitude = AiMath.Clamp01(
                (1f - personality.Consistency01) * 0.75f +
                AiMath.Hash01(seed, 5200 + index * 131) * 0.35f) *
                AiMath.Lerp(1.15f, 0.55f, difficulty.DecisionQuality01);
            var duration = AiMath.Lerp(0.9f, 2.2f,
                AiMath.Hash01(seed, 5300 + index * 131));
            var side = AiMath.Hash01(seed, 5400 + index * 131) < 0.5f ? -1f : 1f;
            return new AiMistakeEvent(kind, start, duration,
                AiMath.Clamp01(magnitude), side);
        }

        /// <summary>The mistake active at elapsedSeconds, or a None event.
        /// Checks the neighbouring indices around the expected slot, so it
        /// is O(1) and safe to call every tick.</summary>
        public static AiMistakeEvent ActiveAt(
            int seed, float elapsedSeconds,
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty,
            StageAiProfile stage)
        {
            if (elapsedSeconds < FirstMistakeEarliestSeconds)
                return new AiMistakeEvent(AiMistakeKind.None, 0f, 0.1f, 0f, 1f);
            var mean = MeanIntervalSeconds(personality, difficulty, stage);
            var approx = (int)((elapsedSeconds - FirstMistakeEarliestSeconds) / mean);
            for (var index = Math.Max(0, approx - 1); index <= approx + 1; index++)
            {
                var candidate = EventForIndex(seed, index, personality, difficulty, stage);
                if (candidate.IsActiveAt(elapsedSeconds))
                    return candidate;
            }
            return new AiMistakeEvent(AiMistakeKind.None, 0f, 0.1f, 0f, 1f);
        }

        /// <summary>Perturbation for an event at a race time. The envelope
        /// is a sine bump: the error grows, peaks mid-event, and is
        /// recovered by the end — no step changes in steering.</summary>
        public static AiMistakeEffect EffectAt(AiMistakeEvent mistake, float elapsedSeconds)
        {
            if (!mistake.IsActiveAt(elapsedSeconds)) return AiMistakeEffect.None;
            var phase = (elapsedSeconds - mistake.StartSeconds) / mistake.DurationSeconds;
            var envelope = (float)Math.Sin(Math.PI * AiMath.Clamp01(phase));
            var m = mistake.Magnitude01 * envelope;
            switch (mistake.Kind)
            {
                case AiMistakeKind.LateBrake:
                    return new AiMistakeEffect(
                        lateralOffsetMeters: mistake.Side * 1.8f * m,
                        brakeScale01: 1f - 0.55f * m,
                        throttleScale01: 1f,
                        steerNoise: 0f);
                case AiMistakeKind.WideLine:
                    return new AiMistakeEffect(
                        lateralOffsetMeters: mistake.Side * 2.6f * m,
                        brakeScale01: 1f,
                        throttleScale01: 1f - 0.15f * m,
                        steerNoise: mistake.Side * 0.08f * m);
                case AiMistakeKind.EarlyThrottle:
                    return new AiMistakeEffect(
                        lateralOffsetMeters: mistake.Side * 0.9f * m,
                        brakeScale01: 1f,
                        throttleScale01: 1f,
                        steerNoise: mistake.Side * 0.22f * m);
                case AiMistakeKind.SteeringWobble:
                    var oscillation = (float)Math.Sin(phase * Math.PI * 4f);
                    return new AiMistakeEffect(
                        lateralOffsetMeters: mistake.Side * 0.7f * m * oscillation,
                        brakeScale01: 1f,
                        throttleScale01: 1f - 0.08f * m,
                        steerNoise: 0.28f * m * oscillation);
                default:
                    return AiMistakeEffect.None;
            }
        }

        private static AiMistakeKind PickKind(AiArchetype archetype, float roll)
        {
            // Archetype-flavoured weights (rows sum to 1):
            //            LateBrake WideLine EarlyThrottle Wobble
            float late, wide, early;
            switch (archetype)
            {
                case AiArchetype.Aggressive: late = 0.35f; wide = 0.60f; early = 0.90f; break;
                case AiArchetype.Erratic: late = 0.20f; wide = 0.55f; early = 0.70f; break;
                case AiArchetype.Defensive: late = 0.15f; wide = 0.55f; early = 0.70f; break;
                case AiArchetype.LateBraker: late = 0.60f; wide = 0.85f; early = 0.95f; break;
                case AiArchetype.Clean:
                default: late = 0.25f; wide = 0.60f; early = 0.80f; break;
            }
            if (roll < late) return AiMistakeKind.LateBrake;
            if (roll < wide) return AiMistakeKind.WideLine;
            if (roll < early) return AiMistakeKind.EarlyThrottle;
            return AiMistakeKind.SteeringWobble;
        }
    }

    public readonly struct AiRecoveryInput
    {
        /// <summary>Own lateral minus racing-line lateral, metres.</summary>
        public float LateralErrorMeters { get; }
        /// <summary>Heading vs track direction, degrees (0 = aligned).</summary>
        public float HeadingErrorDegrees { get; }
        public float SpeedKph { get; }
        /// <summary>Seconds spent near-stationary while racing.</summary>
        public float StuckSeconds { get; }
        public float UsableHalfWidthMeters { get; }

        public AiRecoveryInput(float lateralErrorMeters, float headingErrorDegrees,
            float speedKph, float stuckSeconds, float usableHalfWidthMeters)
        {
            LateralErrorMeters = AiMath.Sanitize(lateralErrorMeters, 0f);
            HeadingErrorDegrees = Math.Abs(AiMath.Sanitize(headingErrorDegrees, 0f));
            SpeedKph = Math.Max(0f, AiMath.Sanitize(speedKph, 0f));
            StuckSeconds = Math.Max(0f, AiMath.Sanitize(stuckSeconds, 0f));
            UsableHalfWidthMeters = AiMath.Clamp(usableHalfWidthMeters, 0.5f, 14f);
        }
    }

    public readonly struct AiRecoveryPlan
    {
        public bool IsRecovering { get; }
        /// <summary>Throttle ceiling while recovering (1 = unrestricted).</summary>
        public float ThrottleCap01 { get; }
        public float Brake01 { get; }
        /// <summary>Steering authority scale; reduced at speed so the car
        /// does not snap across the road while rejoining.</summary>
        public float SteerGainScale01 { get; }
        /// <summary>True when driving recovery is hopeless (facing wrong
        /// way / stuck / far off road): integrator should hand over to the
        /// existing RivalResetController instead of letting the rival
        /// flail. This policy never teleports the car itself.</summary>
        public bool RecommendReset { get; }

        public AiRecoveryPlan(bool isRecovering, float throttleCap01, float brake01,
            float steerGainScale01, bool recommendReset)
        {
            IsRecovering = isRecovering;
            ThrottleCap01 = AiMath.Clamp01(throttleCap01);
            Brake01 = AiMath.Clamp01(brake01);
            SteerGainScale01 = AiMath.Clamp01(steerGainScale01);
            RecommendReset = recommendReset;
        }

        public static AiRecoveryPlan None => new AiRecoveryPlan(false, 1f, 0f, 1f, false);
    }

    /// <summary>Recovery from mistakes, contact or running wide: ease off,
    /// rejoin the line progressively, and only ask for a reset when the
    /// car is genuinely stranded.</summary>
    public static class AiRecoveryPolicy
    {
        public const float ResetHeadingDegrees = 75f;
        public const float ResetStuckSeconds = 2.5f;

        public static AiRecoveryPlan Plan(AiRecoveryInput input)
        {
            var offRoadBy = Math.Abs(input.LateralErrorMeters) - input.UsableHalfWidthMeters;
            var recommendReset =
                input.HeadingErrorDegrees > ResetHeadingDegrees ||
                input.StuckSeconds > ResetStuckSeconds ||
                offRoadBy > 3.5f;

            var recovering =
                recommendReset ||
                Math.Abs(input.LateralErrorMeters) > 2.2f ||
                input.HeadingErrorDegrees > 28f;
            if (!recovering) return AiRecoveryPlan.None;

            // The worse the error, the gentler the rejoin: throttle is
            // capped and steering authority reduced until the car is
            // roughly aligned with the line again.
            var severity = AiMath.Clamp01(
                Math.Max(Math.Abs(input.LateralErrorMeters) / Math.Max(1f, input.UsableHalfWidthMeters),
                         input.HeadingErrorDegrees / 90f));
            var throttleCap = AiMath.Lerp(0.75f, 0.30f, severity);
            var brake = input.HeadingErrorDegrees > 55f && input.SpeedKph > 40f ? 0.45f : 0f;
            var steerGain = AiMath.Lerp(0.9f, 0.45f, severity);
            return new AiRecoveryPlan(true, throttleCap, brake, steerGain, recommendReset);
        }
    }
}
