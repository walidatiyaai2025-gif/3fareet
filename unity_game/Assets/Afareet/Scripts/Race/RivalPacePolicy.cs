using System;

namespace Afareet.Race
{
    /// <summary>
    /// Rival pace + rubber-banding. Pure/deterministic so the balance numbers
    /// are unit-testable.
    ///
    /// Why this exists: rivals previously drove at throttle 0.80-0.98 with the
    /// same 48 m/s top-speed clamp as the player, full 1.0 steering authority
    /// and a 125 km/h straight-line corner-plan target, while the player's
    /// mobile cruise throttle was 0.58 and touch/tilt steering capped at 0.60.
    /// The player started on pole and still finished 4/4 every race. Rivals
    /// now have a real pace cap below the player's ceiling, spread by rival,
    /// and rubber-band toward the player so a race stays contestable without
    /// becoming trivial: a rival far ahead eases off, a rival far behind
    /// pushes, and inside the deadband nobody is helped.
    /// </summary>
    public static class RivalPacePolicy
    {
        /// <summary>Gap (metres of race progress) inside which no rubber-banding applies.</summary>
        public const float RubberBandDeadbandMeters = 18f;

        /// <summary>Gap at which rubber-banding reaches full strength.</summary>
        public const float RubberBandFullGapMeters = 90f;

        /// <summary>Pace multiplier for a rival far AHEAD of the player (eases off).</summary>
        public const float AheadPaceMultiplier = 0.90f;

        /// <summary>Pace multiplier for a rival far BEHIND the player (pushes).</summary>
        public const float BehindPaceMultiplier = 1.07f;

        /// <summary>
        /// Base pace per rival slot (0 = slowest). Applied to throttle cap and
        /// to the corner-plan target speeds, so it caps real pace, not just
        /// acceleration. The fastest rival is still below a full-throttle
        /// player (1.0) and below the player's 0.92 cruise on straights.
        /// </summary>
        public static float BasePace(int rivalIndex)
        {
            switch (rivalIndex)
            {
                case 0: return 0.80f;
                case 1: return 0.85f;
                case 2: return 0.89f;
                default:
                    return rivalIndex < 0 ? 0.80f : 0.89f;
            }
        }

        /// <summary>
        /// Rubber-band multiplier from the rival's progress gap to the player
        /// in metres (positive = rival ahead). Smoothstepped so pace never
        /// visibly snaps.
        /// </summary>
        public static float RubberBandMultiplier(float gapMeters)
        {
            if (float.IsNaN(gapMeters) || float.IsInfinity(gapMeters))
                return 1f;

            var magnitude = Math.Abs(gapMeters);
            if (magnitude <= RubberBandDeadbandMeters)
                return 1f;

            var t = Clamp01((magnitude - RubberBandDeadbandMeters) /
                            (RubberBandFullGapMeters - RubberBandDeadbandMeters));
            var smooth = t * t * (3f - 2f * t);
            var target = gapMeters > 0f ? AheadPaceMultiplier : BehindPaceMultiplier;
            return 1f + (target - 1f) * smooth;
        }

        /// <summary>Effective pace = base pace x rubber band, hard-clamped.</summary>
        public static float EffectivePace(int rivalIndex, float gapMeters) =>
            EffectivePace(rivalIndex, gapMeters, 1f);

        /// <summary>
        /// Stage difficulty scaling: the stage's RivalPaceScale multiplies
        /// base pace before rubber-banding. The same hard clamp applies, so
        /// even the hardest stage's fastest rival stays below a full-
        /// throttle player; scaling mainly lifts the slower rivals and
        /// compresses the field. Invalid scales fall back to 1.
        /// </summary>
        public static float EffectivePace(int rivalIndex, float gapMeters, float paceScale)
        {
            var pace = ScaledBasePace(rivalIndex, paceScale) *
                       RubberBandMultiplier(gapMeters);
            if (pace < 0.70f) return 0.70f;
            if (pace > 0.97f) return 0.97f;
            return pace;
        }

        /// <summary>Base pace with stage scaling applied (pre-rubber-band).</summary>
        public static float ScaledBasePace(int rivalIndex, float paceScale)
        {
            var scale = paceScale;
            if (float.IsNaN(scale) || float.IsInfinity(scale))
                scale = 1f;
            if (scale < 0.85f) scale = 0.85f;
            if (scale > 1.15f) scale = 1.15f;
            return BasePace(rivalIndex) * scale;
        }

        /// <summary>
        /// Cap a requested throttle at the pace ceiling. Braking/reverse
        /// requests (negative) pass through untouched.
        /// </summary>
        public static float CapThrottle(float requestedThrottle, float pace)
        {
            var throttle = requestedThrottle;
            if (throttle < -1f) throttle = -1f;
            if (throttle > 1f) throttle = 1f;
            if (throttle <= 0f)
                return throttle;
            var cap = pace < 0f ? 0f : pace > 1f ? 1f : pace;
            return throttle < cap ? throttle : cap;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
