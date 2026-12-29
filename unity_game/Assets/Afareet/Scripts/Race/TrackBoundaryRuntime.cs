using System;
using System.Collections.Generic;
using Afareet.World;
using UnityEngine;

namespace Afareet.Race
{
    /// <summary>
    /// Surface monitor, not a collision boundary: IsOffRoad flips at the
    /// drivable asphalt edge (roadHalfWidth, hero 7 m), so the traversable
    /// 2.5 m shoulder already reads off-road for Q2 surface logic even though
    /// the guardrail collider only stops the car at 9.5 m. Sample.IsOnShoulder
    /// distinguishes shoulder from beyond-guardrail.
    /// </summary>
    public sealed class TrackBoundaryMonitor : MonoBehaviour
    {
        private TrackRuntime track;
        private float roadHalfWidth;
        private bool hasSample;

        public TrackBoundarySample LastSample { get; private set; }
        public bool IsOffRoad => hasSample && !LastSample.IsOnRoad;
        public event Action<bool> OffRoadStateChanged;

        public void Configure(TrackRuntime runtimeTrack, float halfWidth)
        {
            if (runtimeTrack == null) throw new ArgumentNullException(nameof(runtimeTrack));
            if (halfWidth <= 0f) throw new ArgumentOutOfRangeException(nameof(halfWidth));

            // Runtime track geometry is immutable after composition. Validate the full path
            // once here so every FixedUpdate sample avoids repeating a waypoint null scan.
            TrackBoundaryPolicy.ValidatePath(runtimeTrack.Waypoints);
            track = runtimeTrack;
            roadHalfWidth = halfWidth;
            hasSample = false;
            Refresh();
        }

        public TrackBoundarySample Refresh()
        {
            if (track == null) throw new InvalidOperationException("TrackBoundaryMonitor must be configured before use.");
            var wasOffRoad = IsOffRoad;
            LastSample = TrackBoundaryPolicy.SamplePrevalidated(track.Waypoints, transform.position, roadHalfWidth);
            hasSample = true;
            var isOffRoad = IsOffRoad;
            if (wasOffRoad != isOffRoad) OffRoadStateChanged?.Invoke(isOffRoad);
            return LastSample;
        }

        private void FixedUpdate()
        {
            if (track != null) Refresh();
        }
    }

    public static class TrackBoundaryRuntimeBuilder
    {
        /// <summary>Collider buried this far below waypoint (road surface) height so slopes/banking never open a gap underneath; the top stays at edgeHeight above the surface.</summary>
        public const float EdgeBurialDepthMeters = .5f;

        /// <summary>Floor for a miter-trimmed edge length on degenerate curvature (see BuildEdges).</summary>
        public const float MinEdgeLengthMeters = .5f;

        // A near-180-degree reversal has no finite miter intersection; treat the
        // join as unextended rather than emitting a runaway box.
        private const float MinMiterDenominator = .05f;

        /// <summary>
        /// Builds the two guardrail boundary colliders per track segment.
        /// <paramref name="roadHalfWidth"/> is the drivable asphalt half width
        /// (hero 7 m, as passed by RaceDirector); the Q1 shoulder offset is
        /// added here so each collider's inner face coincides with the visible
        /// guardrail inner face at |lat| = roadHalfWidth +
        /// <see cref="TrackBoundaryPolicy.ShoulderWidthMeters"/> (hero 9.5 m),
        /// with thickness extending outward only. There is deliberately no
        /// collider at the asphalt edge: the shoulder is traversable.
        ///
        /// Joins are mitered on the inner face: each segment box is extended
        /// (outside of a bend) or trimmed (inside of a bend) along its own
        /// forward so its inner-face end corner lands exactly on the
        /// intersection of the two adjacent inner-face lines. Adjacent inner
        /// corners therefore coincide — no wedge gap to fall through on the
        /// outside of a bend and no protruding end-cap corner to snag a car
        /// sliding along the wall on the inside. (The previous fixed
        /// length + 0.25 m overlap protruded past the miter on every inside
        /// join and still left gaps on sharp outside joins.) Extensions are
        /// clamped only for degenerate geometry (corner radius below the
        /// guardrail offset, where the offset polyline self-intersects and an
        /// exact miter would invert the box); Q1 track radii stay well above
        /// that, so hero joins are exact.
        /// </summary>
        public static IReadOnlyList<BoxCollider> BuildEdges(TrackRuntime track, Transform parent, float roadHalfWidth = 7f, float edgeHeight = .8f, float edgeThickness = .45f)
        {
            if (track == null) throw new ArgumentNullException(nameof(track));
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (track.Waypoints.Count < 2) throw new ArgumentException("Track requires at least two waypoints.", nameof(track));
            if (roadHalfWidth <= 0f || edgeHeight <= 0f || edgeThickness <= 0f) throw new ArgumentOutOfRangeException();

            var count = track.Waypoints.Count;
            var forwards = new Vector3[count];
            var rights = new Vector3[count];
            var lengths = new float[count];
            for (var i = 0; i < count; i++)
            {
                var a = track.Waypoints[i];
                var b = track.Waypoints[(i + 1) % count];
                if (a == null || b == null) throw new ArgumentException("Waypoints cannot be null.", nameof(track));

                var delta = b.position - a.position;
                delta.y = 0f;
                lengths[i] = delta.magnitude;
                if (lengths[i] <= .01f) continue;
                forwards[i] = delta / lengths[i];
                // Cross(up, forward) == (forward.z, 0, -forward.x): the same
                // right vector TrackBoundaryPolicy signs lateral distance with.
                rights[i] = new Vector3(forwards[i].z, 0f, -forwards[i].x);
            }

            var innerFaceOffset = TrackBoundaryPolicy.GuardrailInnerFaceOffset(roadHalfWidth);
            var centerOffset = innerFaceOffset + edgeThickness * .5f;
            var result = new List<BoxCollider>(count * 2);
            for (var i = 0; i < count; i++)
            {
                if (lengths[i] <= .01f) continue;
                var a = track.Waypoints[i];
                var b = track.Waypoints[(i + 1) % count];
                var prev = AdjacentSegment(lengths, i, -1);
                var next = AdjacentSegment(lengths, i, 1);
                var rotation = Quaternion.LookRotation(forwards[i], Vector3.up);
                var midpoint = (a.position + b.position) * .5f;
                midpoint.y = (a.position.y + b.position.y) * .5f +
                             (edgeHeight - EdgeBurialDepthMeters) * .5f;

                for (var sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    var side = sideIndex == 0 ? -1f : 1f;
                    var startExtension = MiterExtension(
                        forwards[i], rights[i], rights[prev],
                        side, innerFaceOffset, isStart: true, lengths[i]);
                    var endExtension = MiterExtension(
                        forwards[i], rights[i], rights[next],
                        side, innerFaceOffset, isStart: false, lengths[i]);
                    var center = midpoint
                                 + forwards[i] * ((endExtension - startExtension) * .5f)
                                 + rights[i] * (side * centerOffset);
                    var length = lengths[i] + startExtension + endExtension;
                    result.Add(CreateEdge(
                        parent,
                        side < 0f ? $"Track Edge L {i:00}" : $"Track Edge R {i:00}",
                        center, rotation, length, edgeHeight, edgeThickness));
                }
            }
            return result;
        }

        // Nearest non-degenerate segment in the given direction around the loop;
        // falls back to the segment itself (zero extension) if it is the only one.
        private static int AdjacentSegment(float[] lengths, int index, int step)
        {
            for (var k = 1; k < lengths.Length; k++)
            {
                var candidate = ((index + step * k) % lengths.Length + lengths.Length) % lengths.Length;
                if (lengths[candidate] > .01f) return candidate;
            }
            return index;
        }

        /// <summary>
        /// Signed longitudinal extension of one box end so the inner-face corner
        /// sits on the miter point (intersection of this segment's and the
        /// adjacent segment's inner-face lines). Positive extends past the
        /// waypoint plane (outside of bend, closes the wedge gap); negative
        /// trims short of it (inside of bend, removes the protruding corner).
        /// Straight joins return 0.
        /// </summary>
        private static float MiterExtension(
            Vector3 forward, Vector3 right,
            Vector3 adjacentRight,
            float side, float innerFaceOffset, bool isStart, float segmentLength)
        {
            var denominator = 1f + Vector3.Dot(right, adjacentRight);
            if (denominator < MinMiterDenominator) return 0f;
            var miter = side * innerFaceOffset * (right + adjacentRight) / denominator;
            var extension = isStart ? -Vector3.Dot(miter, forward) : Vector3.Dot(miter, forward);
            var minExtension = -Mathf.Max(0f, (segmentLength - MinEdgeLengthMeters) * .5f);
            return Mathf.Clamp(extension, minExtension, segmentLength);
        }

        public static TrackBoundaryMonitor EnsureMonitor(GameObject racer, TrackRuntime track, float roadHalfWidth = 7f)
        {
            if (racer == null) throw new ArgumentNullException(nameof(racer));
            var monitor = racer.GetComponent<TrackBoundaryMonitor>();
            if (monitor == null) monitor = racer.AddComponent<TrackBoundaryMonitor>();
            monitor.Configure(track, roadHalfWidth);
            return monitor;
        }

        private static BoxCollider CreateEdge(Transform parent, string name, Vector3 position, Quaternion rotation, float length, float height, float thickness)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.SetPositionAndRotation(position, rotation);
            var collider = obj.AddComponent<BoxCollider>();
            collider.size = new Vector3(thickness, height + EdgeBurialDepthMeters, length);
            collider.isTrigger = false;
            return collider;
        }
    }
}
