using System;

namespace Afareet.Race.AI
{
    /// <summary>One start-grid slot, relative to the start line.</summary>
    public readonly struct AiGridSlot
    {
        public int GridIndex { get; }
        public int Row { get; }
        public int Column { get; }
        /// <summary>Metres right of centreline (negative = left column).</summary>
        public float LateralMeters { get; }
        /// <summary>Metres behind the start line.</summary>
        public float LongitudinalMeters { get; }

        public AiGridSlot(int gridIndex, int row, int column,
            float lateralMeters, float longitudinalMeters)
        {
            GridIndex = gridIndex;
            Row = row;
            Column = column;
            LateralMeters = lateralMeters;
            LongitudinalMeters = longitudinalMeters;
        }
    }

    /// <summary>
    /// Start-grid behaviour: staggered two-column slots, per-driver launch
    /// reaction and throttle ramp, and first-corner caution (hold your
    /// side of the road, blend to the racing line progressively, lift if
    /// the pack ahead is bunched). Placement itself stays with
    /// TrackRuntime.GridPosition / stage builders; this policy only
    /// describes the slot geometry and how a rival leaves it.
    /// </summary>
    public static class AiStartGridPolicy
    {
        public const float RowSpacingMeters = 6f;
        public const float ColumnStaggerMeters = 2.5f;
        public const float ColumnLateralMeters = 2.2f;

        /// <summary>
        /// Slot geometry for a grid index (0 = pole). Mirrors the existing
        /// TrackRuntime.GridPosition convention (even slots left, odd
        /// right, 2.2 m lateral) and adds a column stagger so paired cars
        /// are not perfectly door-to-door at lights-out. Integrators may
        /// keep GridPosition for placement and use only the launch /
        /// first-corner behaviour below.
        /// </summary>
        public static AiGridSlot SlotFor(int gridIndex, float usableHalfWidthMeters)
        {
            var index = Math.Max(0, gridIndex);
            var row = index / 2;
            var column = index % 2;
            var lateral = Math.Min(ColumnLateralMeters,
                Math.Max(0.8f, usableHalfWidthMeters - 0.6f));
            return new AiGridSlot(
                index, row, column,
                lateralMeters: column == 0 ? -lateral : lateral,
                longitudinalMeters: row * RowSpacingMeters + column * ColumnStaggerMeters);
        }

        /// <summary>
        /// Deterministic launch reaction delay in seconds after green.
        /// Sharper personalities and higher tiers react sooner; the seeded
        /// jitter stops the whole grid launching as one car.
        /// </summary>
        public static float ReactionDelaySeconds(
            int seed, int gridIndex,
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty)
        {
            var jitter = (AiMath.Hash01(seed, 7000 + Math.Max(0, gridIndex) * 37) - 0.5f) * 0.14f;
            var delay = personality.ReactionSeconds * difficulty.ReactionScale + jitter;
            return AiMath.Clamp(delay, 0.10f, 0.70f);
        }

        /// <summary>
        /// Launch throttle 0..1. Zero until the reaction delay has passed
        /// (no false starts, no creeping), then a smooth ramp; aggressive
        /// drivers ramp faster, erratic drivers get a small wheelspin dip
        /// part-way through the ramp.
        /// </summary>
        public static float LaunchThrottle01(
            float secondsSinceGreen, float reactionDelaySeconds,
            AiPersonalityProfile personality)
        {
            if (!AiMath.IsFinite(secondsSinceGreen) || secondsSinceGreen <= reactionDelaySeconds)
                return 0f;
            var rampSeconds = AiMath.Lerp(1.25f, 0.70f, personality.Aggression01);
            var t = (secondsSinceGreen - reactionDelaySeconds) / rampSeconds;
            var throttle = AiMath.SmoothStep01(t);
            if (personality.Archetype == AiArchetype.Erratic && t > 0.35f && t < 0.65f)
                throttle *= 0.82f; // wheelspin, then it hooks up again
            return AiMath.Clamp01(throttle);
        }

        /// <summary>
        /// 0..1 blend from grid lateral to racing-line lateral as the car
        /// covers the run to the first corner: hold your side early (no
        /// diagonal dive across the pack), merge onto the line late.
        /// </summary>
        public static float BlendToLine01(
            float distanceFromStartMeters, float firstCornerDistanceMeters)
        {
            var corner = Math.Max(20f, AiMath.Sanitize(firstCornerDistanceMeters, 120f));
            var distance = Math.Max(0f, AiMath.Sanitize(distanceFromStartMeters, 0f));
            var t = (distance / corner - 0.35f) / 0.55f;
            return AiMath.SmoothStep01(t);
        }

        /// <summary>
        /// Throttle ceiling for the first-corner pack: if cars ahead are
        /// bunched close, lift instead of arriving at the apex three-wide
        /// at full speed. Returns 1 when the road ahead is clear.
        /// </summary>
        public static float FirstCornerThrottleCap01(
            float gapAheadMeters, float cornerSeverity01,
            AiPersonalityProfile personality)
        {
            if (!AiMath.IsFinite(gapAheadMeters) || gapAheadMeters > 16f)
                return 1f;
            var closeness = AiMath.Clamp01(1f - gapAheadMeters / 16f);
            var caution = AiMath.Lerp(1f, 0.55f,
                closeness * AiMath.Clamp01(cornerSeverity01) *
                (1.15f - personality.Aggression01 * 0.5f));
            return AiMath.Clamp01(caution);
        }
    }
}
