using System;
using UnityEngine;

namespace Afareet.Race
{
    public readonly struct CornerSpeedPlan
    {
        public CornerSpeedPlan(float severity, float targetSpeed, float brake)
        {
            Severity01 = severity;
            TargetSpeedKph = targetSpeed;
            Brake01 = brake;
        }
        public float Severity01 { get; }
        public float TargetSpeedKph { get; }
        public float Brake01 { get; }
    }

    /// <summary>
    /// Corner target speeds shared by the legacy lookahead planner and the
    /// baked racing line (Afareet.Race.AI.RacingLineBuilder references the
    /// constants below, so both paths assume the SAME physics the player
    /// car is tuned around: one lateral-acceleration budget and one
    /// braking deceleration, never a hidden AI grip advantage).
    /// Q2 note: the player controller models grip as a lateral-velocity
    /// decay, not a lateral-acceleration cap, so 11 m/s^2 (~1.12 g) is a
    /// conservative planning budget to re-validate on device against the
    /// Q2 handling tune, not a measured player limit.
    /// </summary>
    public static class CornerSpeedPolicy
    {
        /// <summary>Sustained lateral acceleration budget, m/s^2.</summary>
        public const float LateralAccelMetersPerSecond2 = 11f;
        /// <summary>Braking deceleration assumed when planning, m/s^2.</summary>
        public const float BrakingDecelMetersPerSecond2 = 7.5f;
        /// <summary>Slowest corner target ever planned, km/h.</summary>
        public const float MinTargetSpeedKph = 32f;
        /// <summary>Severity normaliser: turn angle / 110 degrees.</summary>
        public const float SeverityFullAngleDegrees = 110f;

        public static float Severity(Vector3 previous, Vector3 current, Vector3 next)
        {
            previous.y = current.y = next.y = 0f;
            var incoming = current - previous;
            var outgoing = next - current;
            if (incoming.sqrMagnitude <= .0001f || outgoing.sqrMagnitude <= .0001f) return 1f;
            return Mathf.Clamp01(Vector3.Angle(incoming.normalized, outgoing.normalized) / SeverityFullAngleDegrees);
        }

        /// <summary>
        /// Circumradius of the three points in the XZ plane, metres.
        /// PositiveInfinity for (near-)collinear points. Unlike severity
        /// (a bare turn angle), radius is spacing-aware: a 90-degree
        /// sweeper sampled over 100 m and a 90-degree hairpin sampled
        /// over 10 m have very different radii and must not share a
        /// target speed.
        /// </summary>
        public static float CircumradiusMeters(Vector3 previous, Vector3 current, Vector3 next)
        {
            var a = HorizontalDistance(current, next);
            var b = HorizontalDistance(previous, next);
            var c = HorizontalDistance(previous, current);
            // Twice the signed area magnitude in XZ.
            var cross = (current.x - previous.x) * (next.z - previous.z) -
                        (current.z - previous.z) * (next.x - previous.x);
            var twiceArea = Mathf.Abs(cross);
            if (twiceArea <= .0001f || a <= .0001f || b <= .0001f || c <= .0001f)
                return float.PositiveInfinity;
            return a * b * c / (2f * twiceArea);
        }

        /// <summary>Physics corner speed for a radius: v = sqrt(a_lat * R),
        /// clamped to [MinTargetSpeedKph, straightKph].</summary>
        public static float TargetSpeedKphForRadius(float radiusMeters, float straightKph)
        {
            var cap = Mathf.Max(MinTargetSpeedKph, Sanitize(straightKph, MinTargetSpeedKph));
            if (float.IsNaN(radiusMeters) || radiusMeters <= 0f) return MinTargetSpeedKph;
            if (float.IsPositiveInfinity(radiusMeters)) return cap;
            var speedKph = Mathf.Sqrt(LateralAccelMetersPerSecond2 * radiusMeters) * 3.6f;
            return Mathf.Clamp(speedKph, MinTargetSpeedKph, cap);
        }

        /// <summary>
        /// Speed allowed now so braking at BrakingDecelMetersPerSecond2
        /// reaches cornerSpeedKph after distanceMeters. This is what
        /// turns a corner target into a braking zone instead of a
        /// last-sample panic brake.
        /// </summary>
        public static float BrakingAllowanceKph(float cornerSpeedKph, float distanceMeters)
        {
            var cornerMs = Mathf.Max(0f, Sanitize(cornerSpeedKph, 0f)) / 3.6f;
            var distance = Mathf.Max(0f, Sanitize(distanceMeters, 0f));
            return Mathf.Sqrt(cornerMs * cornerMs +
                2f * BrakingDecelMetersPerSecond2 * distance) * 3.6f;
        }

        /// <summary>Brake demand 0..1 for travelling at speedKph toward a
        /// targetSpeedKph corner. Runtime inputs are sanitised/clamped:
        /// a NaN speed from a physics hiccup must never throw or
        /// propagate into throttle/brake on the hot path.</summary>
        public static float BrakeFor(float speedKph, float targetSpeedKph)
        {
            var target = Mathf.Max(1f, Sanitize(targetSpeedKph, MinTargetSpeedKph));
            var overspeed = Mathf.Max(0f, Sanitize(speedKph, 0f) - target);
            return Mathf.Clamp01(overspeed / Mathf.Max(15f, target * .45f));
        }

        public static CornerSpeedPlan Plan(float severity01, float speedKph, float straightKph = 125f, float cornerKph = 50f)
        {
            // straight/corner are configuration: fail loudly if invalid.
            // severity/speed are per-frame runtime values: clamp them.
            if (!IsFinite(straightKph) || !IsFinite(cornerKph) ||
                straightKph <= 0f || cornerKph <= 0f || cornerKph > straightKph)
                throw new ArgumentOutOfRangeException();
            var severity = Mathf.Clamp01(Sanitize(severity01, 1f));
            var target = Mathf.Lerp(straightKph, cornerKph, severity);
            return new CornerSpeedPlan(severity, target, BrakeFor(speedKph, target));
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static float Sanitize(float value, float fallback) =>
            IsFinite(value) ? value : fallback;
    }
}
