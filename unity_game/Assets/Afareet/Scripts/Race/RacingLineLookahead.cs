using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Race
{
    public readonly struct RacingLinePlan
    {
        public RacingLinePlan(int aimIndex, CornerSpeedPlan speedPlan, bool useNitro)
        {
            AimWaypointIndex = aimIndex;
            SpeedPlan = speedPlan;
            UseNitro = useNitro;
        }
        public int AimWaypointIndex { get; }
        public CornerSpeedPlan SpeedPlan { get; }
        public bool UseNitro { get; }
    }

    /// <summary>
    /// Legacy centreline planner (AiRacer fallback path; production
    /// rivals use the baked apex line in Afareet.Race.AI). Q2 fixes here
    /// keep the fallback honest on the Q1 track: the inspection window
    /// is distance-based (a fixed 3-waypoint window shrinks to ~12 m at
    /// the Q1 minimum 4 m waypoint spacing and stretches past 60 m on
    /// sparse straights), and the target speed is the minimum of the
    /// severity plan and a radius/braking-distance plan, so a tight
    /// corner starts its braking zone at braking distance instead of
    /// at the corner sample. Hot path: no allocations, no LINQ, path
    /// validation stays in Configure via ValidatePath.
    /// </summary>
    public static class RacingLineLookahead
    {
        /// <summary>Straight-line target before pace scaling, km/h. Well
        /// under the player car's 172.8 km/h top speed (48 m/s): the
        /// fallback rival never out-runs the player on physics.</summary>
        public const float StraightTargetKph = 125f;
        public const float CornerTargetKph = 50f;
        /// <summary>Pace (catch-up) scaling is capped both ways; the
        /// hard pace ceiling itself lives in RivalPacePolicy.</summary>
        public const float MinPaceScale = .5f;
        public const float MaxPaceScale = 1.1f;

        public static RacingLinePlan Plan(
            IReadOnlyList<Transform> waypoints,
            int targetIndex,
            float speedKph,
            int lookAhead = 3)
        {
            ValidatePath(waypoints);
            return PlanPrevalidated(waypoints, targetIndex, speedKph, lookAhead);
        }

        internal static RacingLinePlan PlanPrevalidated(
            IReadOnlyList<Transform> waypoints,
            int targetIndex,
            float speedKph,
            int lookAhead = 3,
            float pace = 1f)
        {
            if (waypoints == null) throw new ArgumentNullException(nameof(waypoints));
            if (waypoints.Count < 3) throw new ArgumentException("At least three waypoints are required.", nameof(waypoints));
            if (targetIndex < 0 || targetIndex >= waypoints.Count) throw new ArgumentOutOfRangeException(nameof(targetIndex));
            if (lookAhead < 1) throw new ArgumentOutOfRangeException(nameof(lookAhead));

            var speed = float.IsNaN(speedKph) || float.IsInfinity(speedKph)
                ? 0f : Mathf.Max(0f, speedKph);
            // Inspect at least lookAhead samples AND at least a braking
            // distance ahead, whichever reaches further.
            var lookaheadMeters = Mathf.Clamp(35f + speed * .6f, 40f, 120f);
            var severity = 0f;
            var radiusTargetKph = float.PositiveInfinity;
            var distanceMeters = 0f;
            var previousPosition = waypoints[targetIndex].position;
            for (var offset = 0; offset < waypoints.Count; offset++)
            {
                var index = Wrap(targetIndex + offset, waypoints.Count);
                var previous = waypoints[Wrap(index - 1, waypoints.Count)].position;
                var current = waypoints[index].position;
                var next = waypoints[Wrap(index + 1, waypoints.Count)].position;
                if (offset > 0)
                {
                    var dx = current.x - previousPosition.x;
                    var dz = current.z - previousPosition.z;
                    distanceMeters += Mathf.Sqrt(dx * dx + dz * dz);
                }
                previousPosition = current;
                if (offset >= lookAhead && distanceMeters > lookaheadMeters) break;

                // Distance-weighted severity: a corner 60 m away must
                // not brake like a corner 10 m away, whatever the
                // waypoint spacing happens to be.
                var weighted = CornerSpeedPolicy.Severity(previous, current, next) /
                               (1f + distanceMeters / 35f);
                severity = Mathf.Max(severity, weighted);

                var radius = CornerSpeedPolicy.CircumradiusMeters(previous, current, next);
                var cornerKph = CornerSpeedPolicy.TargetSpeedKphForRadius(
                    radius, StraightTargetKph);
                var allowedKph = CornerSpeedPolicy.BrakingAllowanceKph(
                    cornerKph, distanceMeters);
                radiusTargetKph = Mathf.Min(radiusTargetKph, allowedKph);
            }

            // Pace scales the target speeds themselves, so a slower rival is
            // genuinely slower on straights and in corners (throttle caps
            // alone were defeated by the shared top-speed clamp).
            var paceScale = Mathf.Clamp(
                float.IsNaN(pace) || float.IsInfinity(pace) ? 1f : pace,
                MinPaceScale, MaxPaceScale);
            var speedPlan = CornerSpeedPolicy.Plan(
                severity, speed, StraightTargetKph * paceScale, CornerTargetKph * paceScale);
            var targetKph = Mathf.Min(speedPlan.TargetSpeedKph, radiusTargetKph * paceScale);
            if (targetKph < speedPlan.TargetSpeedKph)
                speedPlan = new CornerSpeedPlan(
                    speedPlan.Severity01, targetKph,
                    CornerSpeedPolicy.BrakeFor(speed, targetKph));
            var aimOffset = severity < .2f ? 2 : severity < .55f ? 1 : 0;
            var aimIndex = Wrap(targetIndex + aimOffset, waypoints.Count);
            var nitro = severity < .18f && speedPlan.Brake01 < .05f;
            return new RacingLinePlan(aimIndex, speedPlan, nitro);
        }

        internal static void ValidatePath(IReadOnlyList<Transform> waypoints)
        {
            if (waypoints == null) throw new ArgumentNullException(nameof(waypoints));
            if (waypoints.Count < 3) throw new ArgumentException("At least three waypoints are required.", nameof(waypoints));
            for (var i = 0; i < waypoints.Count; i++)
                if (waypoints[i] == null) throw new ArgumentException($"Waypoint {i} is null.", nameof(waypoints));
        }

        private static int Wrap(int index, int count)
        {
            var value = index % count;
            return value < 0 ? value + count : value;
        }
    }
}
