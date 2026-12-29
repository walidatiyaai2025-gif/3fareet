using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001: authored track dressing must obey the corridor standard —
    /// drivable half-width 7m, shoulder to the guardrail inner face at 9.5m,
    /// decoration behind the guardrail, overhead only with clear clearance, and
    /// road markings flat at the edge. Authored extents are measured from the
    /// tracked OBJ sources under docs/assets/02_tracks_environments/.
    /// </summary>
    public sealed class Q1TrackDressingContractTests
    {
        [Test]
        public void ContractIsInternallyValid()
        {
            Assert.DoesNotThrow(CairoAuthoredTrackDressing.ValidateContract);
        }

        [Test]
        public void CorridorConstantsMatchCommonStandard()
        {
            Assert.That(CairoAuthoredTrackDressing.DrivableHalfWidth, Is.EqualTo(7f));
            Assert.That(CairoAuthoredTrackDressing.GuardrailInnerFaceOffset, Is.EqualTo(9.5f));
            Assert.That(CairoRoadsideClutterRuntimePass.GuardrailInnerFaceOffset,
                Is.EqualTo(CairoAuthoredTrackDressing.GuardrailInnerFaceOffset));
        }

        [Test]
        public void SectorBeaconSitsBehindGuardrail()
        {
            Assert.That(CairoAuthoredTrackDressing.SectorBeaconLateralOffset, Is.EqualTo(15f));
            var innerFace = CairoAuthoredTrackDressing.SectorBeaconLateralOffset
                - CairoAuthoredTrackDressing.SectorBeaconAuthoredHalfWidth;
            Assert.That(innerFace,
                Is.GreaterThan(CairoAuthoredTrackDressing.GuardrailInnerFaceOffset));
        }

        [Test]
        public void FinishGatePylonsClearGuardrailAfterLateralStretch()
        {
            // As authored the pylon inner faces (±5.88m) are inside the drivable
            // half-width; the runtime lateral stretch must move them behind 9.5m.
            Assert.That(CairoAuthoredTrackDressing.FinishGateAuthoredPylonInnerHalfWidth,
                Is.LessThan(CairoAuthoredTrackDressing.DrivableHalfWidth));
            var placedInnerFace = CairoAuthoredTrackDressing.FinishGateAuthoredPylonInnerHalfWidth
                * CairoAuthoredTrackDressing.FinishGateLateralScale;
            Assert.That(placedInnerFace,
                Is.GreaterThanOrEqualTo(CairoAuthoredTrackDressing.GuardrailInnerFaceOffset));
            Assert.That(placedInnerFace, Is.EqualTo(
                CairoAuthoredTrackDressing.FinishGatePylonInnerTargetOffset).Within(.001f));
        }

        [Test]
        public void FinishGateArchKeepsOverheadClearance()
        {
            Assert.That(CairoAuthoredTrackDressing.FinishGateAuthoredArchMinClearance,
                Is.GreaterThanOrEqualTo(CairoAuthoredTrackDressing.MinOverheadClearance));
            Assert.That(CairoAuthoredTrackDressing.MinOverheadClearance, Is.GreaterThanOrEqualTo(4.5f));
        }

        [Test]
        public void RoadRuneIsFlatEdgeMarkingInsideRoadEdge()
        {
            var outerEdge = CairoAuthoredTrackDressing.RoadRuneEdgeLateralOffset
                + CairoAuthoredTrackDressing.RoadRuneAuthoredHalfWidth;
            Assert.That(outerEdge,
                Is.LessThanOrEqualTo(CairoAuthoredTrackDressing.DrivableHalfWidth));
            Assert.That(CairoAuthoredTrackDressing.RoadRuneEdgeLateralOffset, Is.GreaterThan(0f),
                "Rune must sit at the edge, not on the racing line.");
            Assert.That(CairoAuthoredTrackDressing.RoadRuneBaseY,
                Is.GreaterThanOrEqualTo(CairoAuthoredTrackDressing.RoadSurfaceY));
            Assert.That(CairoAuthoredTrackDressing.RoadRuneBaseY
                    + CairoAuthoredTrackDressing.RoadRuneAuthoredThickness,
                Is.LessThan(CairoAuthoredTrackDressing.RoadSurfaceY + .1f),
                "Rune must read as a flat marking, not a raised plate.");
        }

        [Test]
        public void AuthoredGroundStaysBelowRoadSurface()
        {
            Assert.That(CairoAuthoredTrackDressing.GroundYOffset, Is.LessThan(0f));
        }

        [Test]
        public void ClutterGuardRejectsBoundsInsideCorridor()
        {
            var centerline = new[]
            {
                new Vector3(-50f, 0f, 0f), new Vector3(50f, 0f, 0f),
                new Vector3(50f, 0f, 40f), new Vector3(-50f, 0f, 40f)
            };

            // Crate-stack-sized bounds on the shoulder (center 8.5m from centerline).
            var shoulder = new Bounds(new Vector3(0f, .8f, 8.5f), new Vector3(1f, 1.6f, .8f));
            Assert.That(CairoRoadsideClutterRuntimePass.IsBehindGuardrail(shoulder, centerline),
                Is.False);

            // Same bounds attached to a building behind the guardrail.
            var behindRail = new Bounds(new Vector3(0f, .8f, 16f), new Vector3(1f, 1.6f, .8f));
            Assert.That(CairoRoadsideClutterRuntimePass.IsBehindGuardrail(behindRail, centerline),
                Is.True);

            // Center behind 9.5m but bounds radius reaching back inside it.
            var reachingIn = new Bounds(new Vector3(0f, .5f, 10f), new Vector3(2.2f, 1f, 1.2f));
            Assert.That(CairoRoadsideClutterRuntimePass.IsBehindGuardrail(reachingIn, centerline),
                Is.False);
        }

        [Test]
        public void CenterlineDistanceUsesSegmentsNotJustWaypoints()
        {
            var centerline = new[]
            {
                new Vector3(-50f, 0f, 0f), new Vector3(50f, 0f, 0f),
                new Vector3(50f, 0f, 40f), new Vector3(-50f, 0f, 40f)
            };

            // Midpoint between two waypoints: segment distance is the lateral 12m,
            // not the much larger distance to either waypoint point.
            var distance = CairoRoadsideClutterRuntimePass.MinDistanceToCenterlineXZ(
                new Vector3(0f, 0f, 12f), centerline);
            Assert.That(distance, Is.EqualTo(12f).Within(.001f));
        }

        [Test]
        public void StripCollidersDisablesDecorationColliders()
        {
            var root = new GameObject("Q1 dressing probe");
            try
            {
                var child = new GameObject("child");
                child.transform.SetParent(root.transform, false);
                var collider = child.AddComponent<BoxCollider>();
                CairoAuthoredTrackDressing.StripColliders(root);
                Assert.That(collider == null || !collider.enabled, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
