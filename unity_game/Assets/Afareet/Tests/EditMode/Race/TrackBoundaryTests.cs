using System.Collections.Generic;
using Afareet.Race;
using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Race
{
    public sealed class TrackBoundaryTests
    {
        private readonly List<GameObject> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in created)
                if (obj != null) Object.DestroyImmediate(obj);
            created.Clear();
        }

        [Test]
        public void Sample_ClassifiesCenterLineAsOnRoad()
        {
            var track = CreateSquareTrack();
            var sample = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(0f, 0f, 5f), 3f);

            Assert.That(sample.SegmentIndex, Is.EqualTo(0));
            Assert.That(sample.SegmentProgress01, Is.EqualTo(.5f).Within(.001f));
            Assert.That(sample.LateralDistance, Is.EqualTo(0f).Within(.001f));
            Assert.That(sample.IsOnRoad, Is.True);
        }

        [Test]
        public void Sample_ClassifiesPositionOutsideRoadWidthAsOffRoad()
        {
            var track = CreateSquareTrack();
            var sample = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(5f, 0f, 5f), 3f);

            Assert.That(sample.SegmentIndex, Is.EqualTo(0));
            Assert.That(sample.LateralDistance, Is.EqualTo(5f).Within(.001f));
            Assert.That(sample.IsOnRoad, Is.False);
        }

        [Test]
        public void Sample_PreservesSignedLateralOrientationOnHorizontalSegment()
        {
            var track = new TrackRuntime();
            AddWaypoint(track, "W0", new Vector3(0f, 0f, 0f));
            AddWaypoint(track, "W1", new Vector3(10f, 0f, 0f));
            AddWaypoint(track, "W2", new Vector3(10f, 0f, 20f));

            var rightOfForward = TrackBoundaryPolicy.Sample(
                track.Waypoints,
                new Vector3(5f, 0f, -2f),
                3f);
            var leftOfForward = TrackBoundaryPolicy.Sample(
                track.Waypoints,
                new Vector3(5f, 0f, 2f),
                3f);

            Assert.That(rightOfForward.SegmentIndex, Is.EqualTo(0));
            Assert.That(rightOfForward.SignedLateralDistance, Is.EqualTo(2f).Within(.001f));
            Assert.That(leftOfForward.SegmentIndex, Is.EqualTo(0));
            Assert.That(leftOfForward.SignedLateralDistance, Is.EqualTo(-2f).Within(.001f));
        }

        [Test]
        public void BuildEdges_CreatesTwoSolidCollidersPerSegment()
        {
            var track = CreateSquareTrack();
            var root = NewObject("Track Edge Root");

            var edges = TrackBoundaryRuntimeBuilder.BuildEdges(track, root.transform, 3f, 1.2f, .4f);

            Assert.That(edges, Has.Count.EqualTo(8));
            foreach (var edge in edges)
            {
                Assert.That(edge, Is.Not.Null);
                Assert.That(edge.isTrigger, Is.False);
                Assert.That(edge.size.x, Is.EqualTo(.4f).Within(.001f));
                Assert.That(edge.size.y, Is.EqualTo(1.2f + TrackBoundaryRuntimeBuilder.EdgeBurialDepthMeters).Within(.001f));
            }
        }

        [Test]
        public void Monitor_EmitsWhenRacerLeavesAndReentersRoadCorridor()
        {
            var track = CreateSquareTrack();
            var racer = NewObject("Racer");
            racer.transform.position = new Vector3(0f, 0f, 5f);
            var monitor = TrackBoundaryRuntimeBuilder.EnsureMonitor(racer, track, 3f);
            var states = new List<bool>();
            monitor.OffRoadStateChanged += states.Add;

            Assert.That(monitor.IsOffRoad, Is.False);
            racer.transform.position = new Vector3(5f, 0f, 5f);
            monitor.Refresh();
            racer.transform.position = new Vector3(0f, 0f, 5f);
            monitor.Refresh();

            Assert.That(states, Is.EqualTo(new[] { true, false }));
            Assert.That(monitor.IsOffRoad, Is.False);
        }

        [Test]
        public void Sample_RejectsTrackWithoutUsableSegments()
        {
            var track = new TrackRuntime();
            track.Waypoints.Add(NewObject("Only Waypoint").transform);

            Assert.That(
                () => TrackBoundaryPolicy.Sample(track.Waypoints, Vector3.zero, 3f),
                Throws.ArgumentException);
        }

        [Test]
        public void Q1Constants_PlaceGuardrailFaceBeyondShoulder()
        {
            Assert.That(TrackBoundaryPolicy.ShoulderWidthMeters, Is.EqualTo(2.5f).Within(.001f));
            // Hero standard: drivable half 7 + 2.5 shoulder = guardrail face 9.5.
            Assert.That(TrackBoundaryPolicy.GuardrailInnerFaceOffset(7f), Is.EqualTo(9.5f).Within(.001f));
        }

        [Test]
        public void BuildEdges_InnerFaceAtGuardrailNotAtRoadEdge()
        {
            var track = CreateRectangleTrack(40f, 40f);
            var root = NewObject("Track Edge Root");

            var edges = TrackBoundaryRuntimeBuilder.BuildEdges(track, root.transform, 7f);

            // Segment 0 runs +Z from origin; its L/R edges are first.
            var left = edges[0];
            var right = edges[1];
            foreach (var edge in new[] { left, right })
            {
                var innerFace = Mathf.Abs(edge.transform.position.x) - edge.size.x * .5f;
                Assert.That(innerFace, Is.EqualTo(9.5f).Within(.001f),
                    "inner face must coincide with visible guardrail face, not the 7 m road edge");
                // Thickness extends outward only.
                Assert.That(Mathf.Abs(edge.transform.position.x) + edge.size.x * .5f,
                    Is.EqualTo(9.5f + edge.size.x).Within(.001f));
                // Top at edgeHeight above surface, base buried below it.
                Assert.That(edge.transform.position.y + edge.size.y * .5f, Is.EqualTo(.8f).Within(.001f));
                Assert.That(edge.transform.position.y - edge.size.y * .5f,
                    Is.EqualTo(-TrackBoundaryRuntimeBuilder.EdgeBurialDepthMeters).Within(.001f));
            }
            Assert.That(left.transform.position.x, Is.LessThan(0f));
            Assert.That(right.transform.position.x, Is.GreaterThan(0f));
        }

        [Test]
        public void BuildEdges_MiteredJoinsShareInnerCornersWithoutGapOrProtrusion()
        {
            var track = CreateRectangleTrack(40f, 40f);
            var root = NewObject("Track Edge Root");

            var edges = TrackBoundaryRuntimeBuilder.BuildEdges(track, root.transform, 7f);

            // Edges are L,R per segment. Each segment's inner end corner must
            // coincide with the next segment's inner start corner on the same
            // side: no wedge gap (outside of bend) and no protruding corner
            // past the miter (inside of bend) to snag a sliding car.
            for (var segment = 0; segment < 4; segment++)
            {
                for (var sideIndex = 0; sideIndex < 2; sideIndex++)
                {
                    var side = sideIndex == 0 ? -1f : 1f;
                    var current = edges[segment * 2 + sideIndex];
                    var next = edges[((segment + 1) % 4) * 2 + sideIndex];
                    var endCorner = InnerCorner(current, side, atEnd: true);
                    var startCorner = InnerCorner(next, side, atEnd: false);
                    Assert.That(Vector3.Distance(endCorner, startCorner), Is.LessThan(.001f),
                        $"segment {segment} side {side} join corners must coincide");
                }
            }
        }

        [Test]
        public void BuildEdges_StraightJoinHasNoOverlapExtension()
        {
            var track = new TrackRuntime();
            AddWaypoint(track, "W0", new Vector3(0f, 0f, 0f));
            AddWaypoint(track, "W1", new Vector3(0f, 0f, 20f));
            AddWaypoint(track, "W2", new Vector3(0f, 0f, 40f));
            AddWaypoint(track, "W3", new Vector3(40f, 0f, 40f));
            AddWaypoint(track, "W4", new Vector3(40f, 0f, 0f));
            var root = NewObject("Track Edge Root");

            var edges = TrackBoundaryRuntimeBuilder.BuildEdges(track, root.transform, 7f);

            // Collinear segments 0 and 1: exact segment length, no +0.25 overlap.
            Assert.That(edges[1].size.z, Is.EqualTo(20f).Within(.001f));
            Assert.That(edges[3].size.z, Is.EqualTo(20f).Within(.001f));
            Assert.That(Vector3.Distance(
                InnerCorner(edges[1], 1f, atEnd: true),
                InnerCorner(edges[3], 1f, atEnd: false)), Is.LessThan(.001f));
        }

        [Test]
        public void BuildEdges_DegenerateTightTrackNeverInvertsBox()
        {
            // 10 m square with guardrail offset 9.5 m: exact inside miter would
            // invert the box; clamped trim must keep a positive minimum length.
            var track = CreateSquareTrack();
            var root = NewObject("Track Edge Root");

            var edges = TrackBoundaryRuntimeBuilder.BuildEdges(track, root.transform, 7f);

            foreach (var edge in edges)
                Assert.That(edge.size.z,
                    Is.GreaterThanOrEqualTo(TrackBoundaryRuntimeBuilder.MinEdgeLengthMeters - .001f));
        }

        [Test]
        public void Sample_ShoulderIsOffRoadButInsideGuardrail()
        {
            var track = CreateRectangleTrack(40f, 40f);

            var asphalt = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(7f, 0f, 20f), 7f);
            var shoulder = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(8.5f, 0f, 20f), 7f);
            var guardrailFace = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(9.5f, 0f, 20f), 7f);
            var beyond = TrackBoundaryPolicy.Sample(track.Waypoints, new Vector3(9.6f, 0f, 20f), 7f);

            Assert.That(asphalt.IsOnRoad, Is.True);
            Assert.That(asphalt.IsOnShoulder, Is.False);
            // Monitor/surface semantics stay at the asphalt edge even though the
            // collider moved out to the guardrail (Q2 surface logic unchanged).
            Assert.That(shoulder.IsOnRoad, Is.False);
            Assert.That(shoulder.IsOnShoulder, Is.True);
            Assert.That(guardrailFace.IsOnShoulder, Is.True);
            Assert.That(beyond.IsOnRoad, Is.False);
            Assert.That(beyond.IsOnShoulder, Is.False);
        }

        private static Vector3 InnerCorner(BoxCollider edge, float side, bool atEnd)
        {
            var transform = edge.transform;
            return transform.position
                   + transform.forward * ((atEnd ? .5f : -.5f) * edge.size.z)
                   - transform.right * (side * edge.size.x * .5f);
        }

        private TrackRuntime CreateRectangleTrack(float width, float length)
        {
            var track = new TrackRuntime();
            AddWaypoint(track, "W0", new Vector3(0f, 0f, 0f));
            AddWaypoint(track, "W1", new Vector3(0f, 0f, length));
            AddWaypoint(track, "W2", new Vector3(width, 0f, length));
            AddWaypoint(track, "W3", new Vector3(width, 0f, 0f));
            return track;
        }

        private TrackRuntime CreateSquareTrack()
        {
            var track = new TrackRuntime();
            AddWaypoint(track, "W0", new Vector3(0f, 0f, 0f));
            AddWaypoint(track, "W1", new Vector3(0f, 0f, 10f));
            AddWaypoint(track, "W2", new Vector3(10f, 0f, 10f));
            AddWaypoint(track, "W3", new Vector3(10f, 0f, 0f));
            return track;
        }

        private void AddWaypoint(TrackRuntime track, string name, Vector3 position)
        {
            var obj = NewObject(name);
            obj.transform.position = position;
            track.Waypoints.Add(obj.transform);
        }

        private GameObject NewObject(string name)
        {
            var obj = new GameObject(name);
            created.Add(obj);
            return obj;
        }
    }
}
