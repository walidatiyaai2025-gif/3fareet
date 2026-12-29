using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// URAC-011 authored racing-line source. The tracked control points define the Cairo
    /// vertical slice; Catmull-Rom interpolation densifies that authored line to the
    /// 72 runtime segments expected by the existing race systems.
    ///
    /// Q1-TRACK-001 (Gate Q1, NFS instructions §2): the raw densified line is NOT
    /// drivable at the Q1 common width standard. Measured on the authored document
    /// (72-gon circumradius per joint): tightest centerline radius 5.78 m at the
    /// DOWNTOWN_CHICANE apex (CP05) and 6.89 m at NILE_CUT (CP19), max heading
    /// change 49.2° in one joint. Both radii are smaller than the 9.5 m guardrail
    /// inner-face offset, so the inner guardrail folds across the centerline and
    /// lands inside the opposite drivable width (rail-to-centerline clearance
    /// 4.78 m &lt; 7 m drivable half width): a wall in the road and a hairpin that
    /// forces a near-stop (~33 km/h at 1.5 g). Sample() therefore applies a
    /// bounded, deterministic corner relaxation (see RelaxCornersForQ1) and
    /// ValidateDocument fails closed if the relaxed line still breaks the Q1
    /// geometry policy below, so a future authored edit cannot silently
    /// reintroduce a sub-standard corner. The 72-sample order/count contract,
    /// the start sample, checkpoints and AI waypoints (all derived from these
    /// samples) are unchanged.
    /// </summary>
    public static class CairoVerticalSliceLayout
    {
        public const string ResourcePath = "Art/Tracks/CairoVerticalSlice/cairo_vertical_slice_v1";
        public const string AssetPath = "Assets/Afareet/Resources/Art/Tracks/CairoVerticalSlice/cairo_vertical_slice_v1.json";
        public const string LayoutId = "cairo-night-vertical-slice-v1";
        public const int RequiredControlPoints = 24;
        public const int SamplesPerControlPoint = 3;
        public const int RuntimeSegmentCount = RequiredControlPoints * SamplesPerControlPoint;

        // Q1 common width standard (shared with track builder / boundary /
        // dressing): 14 m drivable asphalt, 2.5 m non-collidable shoulder each
        // side, guardrail inner face at |lateral| = 9.5 m, collidable props
        // behind it. §2 floor: never below 12 m effective width in corners.
        public const float Q1DrivableHalfWidthMeters = 7f;
        public const float Q1DrivableWidthMeters = Q1DrivableHalfWidthMeters * 2f;
        public const float Q1MinimumCornerWidthMeters = 12f;
        public const float Q1ShoulderWidthMeters = 2.5f;
        public const float Q1GuardrailInnerFaceLateralMeters =
            Q1DrivableHalfWidthMeters + Q1ShoulderWidthMeters;

        // Corner policy derived from the width standard: the centerline radius
        // must exceed the guardrail offset by a real inner-rail radius, or the
        // inner guardrail folds across the road. Target 15 m leaves an 8 m
        // inner drivable-edge radius and a 5.5 m inner guardrail radius; the
        // 14.5 m floor is the fail-closed validation bound (float margin under
        // the relaxation target, still 5 m of inner-rail radius).
        public const float Q1TargetMinimumCornerRadiusMeters = 15f;
        public const float Q1MinimumCornerRadiusFloorMeters = 14.5f;
        public const float Q1MaximumHeadingDeltaDegrees = 30f;
        public const float Q1MinimumWaypointSpacingMeters = 4f;

        // Relaxation may only repair a corner, never redesign the authored
        // track: needing to move a sample further than this means the authored
        // document itself must be re-authored, so validation fails closed.
        public const float Q1MaximumRelaxationDeviationMeters = 6f;
        private const int Q1RelaxationMaxIterations = 128;

        [Serializable]
        public sealed class Document
        {
            public int schemaVersion;
            public string layoutId;
            public string authoringState;
            public bool closedLoop;
            public int samplesPerControlPoint;
            public ControlPoint[] points;
        }

        [Serializable]
        public sealed class ControlPoint
        {
            public string id;
            public string sector;
            public Vector3 position;
        }

        public static bool TryLoadSampledPositions(int expectedSegments, out Vector3[] positions, out string reason)
        {
            positions = null;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                reason = $"missing-layout-resource:{ResourcePath}";
                return false;
            }

            Document document;
            try
            {
                document = JsonUtility.FromJson<Document>(asset.text);
            }
            catch (Exception ex)
            {
                reason = $"layout-json-parse:{ex.GetType().Name}";
                return false;
            }

            if (!ValidateDocument(document, expectedSegments, out reason))
                return false;

            positions = Sample(document);
            if (positions.Length != expectedSegments)
            {
                reason = $"sample-count:{positions.Length}!={expectedSegments}";
                positions = null;
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public static bool ValidateDocument(Document document, int expectedSegments, out string reason)
        {
            if (document == null)
            {
                reason = "null-document";
                return false;
            }
            if (document.schemaVersion != 1)
            {
                reason = $"schema:{document.schemaVersion}";
                return false;
            }
            if (!string.Equals(document.layoutId, LayoutId, StringComparison.Ordinal))
            {
                reason = $"layout-id:{document.layoutId ?? "<null>"}";
                return false;
            }
            if (!string.Equals(document.authoringState, "AUTHORED_LAYOUT", StringComparison.Ordinal))
            {
                reason = $"authoring-state:{document.authoringState ?? "<null>"}";
                return false;
            }
            if (!document.closedLoop)
            {
                reason = "layout-not-closed-loop";
                return false;
            }
            if (document.samplesPerControlPoint != SamplesPerControlPoint)
            {
                reason = $"samples-per-control-point:{document.samplesPerControlPoint}";
                return false;
            }
            if (document.points == null || document.points.Length != RequiredControlPoints)
            {
                reason = $"control-point-count:{(document.points == null ? 0 : document.points.Length)}";
                return false;
            }
            if (expectedSegments != RuntimeSegmentCount)
            {
                reason = $"runtime-segment-contract:{expectedSegments}!={RuntimeSegmentCount}";
                return false;
            }

            var sectors = new HashSet<string>(StringComparer.Ordinal);
            var minX = float.PositiveInfinity;
            var maxX = float.NegativeInfinity;
            var minZ = float.PositiveInfinity;
            var maxZ = float.NegativeInfinity;
            var controlLoopLength = 0f;

            for (var i = 0; i < document.points.Length; i++)
            {
                var point = document.points[i];
                if (point == null || string.IsNullOrWhiteSpace(point.id) || string.IsNullOrWhiteSpace(point.sector))
                {
                    reason = $"control-point-metadata:{i}";
                    return false;
                }

                sectors.Add(point.sector);
                minX = Mathf.Min(minX, point.position.x);
                maxX = Mathf.Max(maxX, point.position.x);
                minZ = Mathf.Min(minZ, point.position.z);
                maxZ = Mathf.Max(maxZ, point.position.z);

                var next = document.points[(i + 1) % document.points.Length];
                if (next == null)
                {
                    reason = $"null-control-point:{(i + 1) % document.points.Length}";
                    return false;
                }

                var gap = Vector3.Distance(point.position, next.position);
                if (gap < 8f)
                {
                    reason = $"control-point-gap:{i}:{gap:F2}";
                    return false;
                }
                controlLoopLength += gap;
            }

            if (sectors.Count < 6)
            {
                reason = $"sector-variety:{sectors.Count}";
                return false;
            }
            if (maxX - minX < 160f || maxZ - minZ < 90f)
            {
                reason = $"layout-extents:{maxX - minX:F1}x{maxZ - minZ:F1}";
                return false;
            }
            if (controlLoopLength < 450f)
            {
                reason = $"layout-length:{controlLoopLength:F1}";
                return false;
            }

            // Q1 geometry gate on the exact line the builder/checkpoints/AI
            // will consume (densified + corner-relaxed), not just the authored
            // control polygon: a smooth-looking polygon can still densify into
            // a sub-guardrail-offset hairpin, as CP05/CP19 did.
            var raw = SampleRaw(document);
            var relaxed = RelaxCornersForQ1(raw);
            var deviation = 0f;
            for (var i = 0; i < relaxed.Length; i++)
                deviation = Mathf.Max(deviation, Vector3.Distance(raw[i], relaxed[i]));
            if (!(deviation <= Q1MaximumRelaxationDeviationMeters)) // negated: NaN fails closed
            {
                reason = $"q1-corner-relaxation-deviation:{deviation:F2}>{Q1MaximumRelaxationDeviationMeters:F2}";
                return false;
            }

            MeasureCornerGeometry(relaxed, out var minRadius, out var minRadiusIndex,
                out var maxHeadingDelta, out var minSpacing);
            if (!(minRadius >= Q1MinimumCornerRadiusFloorMeters))
            {
                reason = $"q1-min-corner-radius:{minRadius:F2}<{Q1MinimumCornerRadiusFloorMeters:F2}@sample{minRadiusIndex}";
                return false;
            }
            if (!(maxHeadingDelta <= Q1MaximumHeadingDeltaDegrees))
            {
                reason = $"q1-max-heading-delta:{maxHeadingDelta:F1}>{Q1MaximumHeadingDeltaDegrees:F1}";
                return false;
            }
            if (!(minSpacing >= Q1MinimumWaypointSpacingMeters))
            {
                reason = $"q1-min-waypoint-spacing:{minSpacing:F2}<{Q1MinimumWaypointSpacingMeters:F2}";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// Measures the closed-loop corner geometry of a sampled centerline in
        /// the XZ plane: tightest joint circumradius, largest single-joint
        /// heading change, and tightest waypoint spacing. This is the same
        /// measurement ValidateDocument enforces, exposed so tests and audits
        /// judge the line by one definition.
        /// </summary>
        public static void MeasureCornerGeometry(
            Vector3[] positions,
            out float minCornerRadiusMeters,
            out int minCornerRadiusIndex,
            out float maxHeadingDeltaDegrees,
            out float minWaypointSpacingMeters)
        {
            minCornerRadiusMeters = float.PositiveInfinity;
            minCornerRadiusIndex = -1;
            maxHeadingDeltaDegrees = 0f;
            minWaypointSpacingMeters = float.PositiveInfinity;
            if (positions == null || positions.Length < 3)
                return;

            var count = positions.Length;
            for (var i = 0; i < count; i++)
            {
                var previous = positions[(i - 1 + count) % count];
                var current = positions[i];
                var next = positions[(i + 1) % count];

                var radius = CircumradiusXZ(previous, current, next);
                if (radius < minCornerRadiusMeters)
                {
                    minCornerRadiusMeters = radius;
                    minCornerRadiusIndex = i;
                }

                var incoming = current - previous;
                var outgoing = next - current;
                incoming.y = 0f;
                outgoing.y = 0f;
                if (incoming.sqrMagnitude > .0001f && outgoing.sqrMagnitude > .0001f)
                {
                    var delta = Vector3.Angle(incoming, outgoing);
                    maxHeadingDeltaDegrees = Mathf.Max(maxHeadingDeltaDegrees, delta);
                }

                minWaypointSpacingMeters = Mathf.Min(
                    minWaypointSpacingMeters, Vector3.Distance(current, next));
            }
        }

        /// <summary>
        /// Q1 corner relaxation: iteratively moves only the samples whose joint
        /// circumradius is below Q1TargetMinimumCornerRadiusMeters toward the
        /// midpoint of their neighbours (weight scaled by how far below target
        /// the joint is), until every joint meets the target or the iteration
        /// bound is hit. Samples already at/above target never move, sample 0
        /// (start/finish) is pinned exactly, elevation (Y) is untouched, and
        /// count/order are preserved, so checkpoint and AI waypoint contracts
        /// built on the 72 samples are unaffected. Deterministic: same input,
        /// same output, no randomness or time dependence. Returns a new array;
        /// the input is not modified.
        /// </summary>
        public static Vector3[] RelaxCornersForQ1(Vector3[] positions)
        {
            if (positions == null)
                return null;

            var result = (Vector3[])positions.Clone();
            var count = result.Length;
            if (count < 3)
                return result;

            var radii = new float[count];
            for (var iteration = 0; iteration < Q1RelaxationMaxIterations; iteration++)
            {
                var allMeetTarget = true;
                for (var i = 0; i < count; i++)
                {
                    radii[i] = CircumradiusXZ(
                        result[(i - 1 + count) % count], result[i], result[(i + 1) % count]);
                    if (radii[i] < Q1TargetMinimumCornerRadiusMeters)
                        allMeetTarget = false;
                }
                if (allMeetTarget)
                    break;

                var next = (Vector3[])result.Clone();
                for (var i = 1; i < count; i++) // sample 0 = start/finish, pinned
                {
                    if (radii[i] >= Q1TargetMinimumCornerRadiusMeters)
                        continue;
                    var weight = .5f * Mathf.Min(1f,
                        2f * (Q1TargetMinimumCornerRadiusMeters - radii[i])
                        / Q1TargetMinimumCornerRadiusMeters);
                    var midpoint = (result[i - 1] + result[(i + 1) % count]) * .5f;
                    next[i].x = Mathf.Lerp(result[i].x, midpoint.x, weight);
                    next[i].z = Mathf.Lerp(result[i].z, midpoint.z, weight);
                }
                result = next;
            }

            return result;
        }

        private static float CircumradiusXZ(Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = DistanceXZ(a, b);
            var bc = DistanceXZ(b, c);
            var ca = DistanceXZ(c, a);
            var cross = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
            var area = Mathf.Abs(cross) * .5f;
            if (area <= .000001f)
                return float.PositiveInfinity;
            return ab * bc * ca / (4f * area);
        }

        private static float DistanceXZ(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static Vector3[] Sample(Document document)
        {
            return RelaxCornersForQ1(SampleRaw(document));
        }

        private static Vector3[] SampleRaw(Document document)
        {
            var result = new Vector3[RuntimeSegmentCount];
            var output = 0;
            var points = document.points;

            for (var i = 0; i < points.Length; i++)
            {
                var p0 = points[(i - 1 + points.Length) % points.Length].position;
                var p1 = points[i].position;
                var p2 = points[(i + 1) % points.Length].position;
                var p3 = points[(i + 2) % points.Length].position;

                for (var sample = 0; sample < SamplesPerControlPoint; sample++)
                {
                    var t = sample / (float)SamplesPerControlPoint;
                    result[output++] = CatmullRom(p0, p1, p2, p3, t);
                }
            }

            return result;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return .5f * (
                2f * p1 +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
