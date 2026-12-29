using System;

namespace Afareet.Race.AI
{
    /// <summary>Carried rubber-band state: the current (smoothed) pace
    /// multiplier. Kept by AiDriverBrain between ticks.</summary>
    public readonly struct AiRubberBandState
    {
        public float Multiplier { get; }
        public AiRubberBandState(float multiplier)
        {
            Multiplier = AiMath.Clamp(multiplier, 0.85f, 1.15f);
        }
        public static AiRubberBandState Neutral => new AiRubberBandState(1f);
    }

    /// <summary>
    /// Subtle rubber-banding, designed to be felt as "the pack stays
    /// alive", never seen as speed cheating:
    ///  - a wide deadband (no help at all while the race is close),
    ///  - small caps (a few percent, scaled by difficulty tier),
    ///  - rate limiting (the multiplier can only drift slowly, so pace
    ///    never visibly snaps when the gap crosses a threshold),
    ///  - the RivalPacePolicy hard ceiling still applies afterwards.
    ///
    /// MERGE NOTE: this REPLACES the rubber-band term inside
    /// RivalPacePolicy.EffectivePace for rivals driven by AiDriverBrain.
    /// EffectivePaceBelow uses RivalPacePolicy.ScaledBasePace (base pace x
    /// stage scale) and applies this multiplier instead of
    /// RivalPacePolicy.RubberBandMultiplier — applying both would double
    /// the effect. AiRacer (legacy) keeps using EffectivePace unchanged.
    /// </summary>
    public static class AiRubberBandPolicy
    {
        /// <summary>Gap (m of race progress, + = rival ahead) with no help.</summary>
        public const float DeadbandMeters = 22f;
        /// <summary>Gap at which the band reaches full strength.</summary>
        public const float FullGapMeters = 110f;
        /// <summary>Max slowdown for a rival far ahead, at strength 1.</summary>
        public const float MaxAheadSlowdown = 0.055f;
        /// <summary>Max speed-up for a rival far behind, at strength 1.</summary>
        public const float MaxBehindSpeedup = 0.075f;
        /// <summary>Fastest the multiplier may drift, per second.</summary>
        public const float MaxDriftPerSecond = 0.02f;
        /// <summary>Hard pace clamp, identical to RivalPacePolicy's.</summary>
        public const float MinPace = 0.70f;
        public const float MaxPace = 0.97f;

        /// <summary>Where the band wants to be for this gap (before rate limiting).</summary>
        public static float TargetMultiplier(float gapMeters, AiDifficultyProfile difficulty)
        {
            if (!AiMath.IsFinite(gapMeters)) return 1f;
            var magnitude = Math.Abs(gapMeters);
            if (magnitude <= DeadbandMeters) return 1f;
            var t = AiMath.SmoothStep01(
                (magnitude - DeadbandMeters) / (FullGapMeters - DeadbandMeters));
            var strength = difficulty.RubberBandStrength01;
            return gapMeters > 0f
                ? 1f - MaxAheadSlowdown * strength * t
                : 1f + MaxBehindSpeedup * strength * t;
        }

        /// <summary>Advance the smoothed multiplier one tick toward its target.</summary>
        public static AiRubberBandState Step(
            AiRubberBandState state, float gapMeters, float deltaSeconds,
            AiDifficultyProfile difficulty)
        {
            var dt = AiMath.Clamp(deltaSeconds, 0f, 1f);
            var target = TargetMultiplier(gapMeters, difficulty);
            var next = AiMath.MoveTowards(
                state.Multiplier, target, MaxDriftPerSecond * dt);
            return new AiRubberBandState(next);
        }

        /// <summary>
        /// Full effective pace for a brain-driven rival: stage-scaled base
        /// pace (RivalPacePolicy) + difficulty offset, times the smoothed
        /// rubber-band multiplier, hard-clamped to [0.70, 0.97] so no tier
        /// or gap can make a rival match a full-throttle player.
        /// </summary>
        public static float EffectivePace(
            int rivalIndex, float stagePaceScale,
            AiDifficultyProfile difficulty, AiRubberBandState state)
        {
            var pace = (RivalPacePolicy.ScaledBasePace(rivalIndex, stagePaceScale) +
                        difficulty.PaceOffset) * state.Multiplier;
            return AiMath.Clamp(pace, MinPace, MaxPace);
        }
    }
}
