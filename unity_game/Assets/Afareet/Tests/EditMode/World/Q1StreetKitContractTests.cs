using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001 street-kit contract: drivable half-width 7m, shoulder
    /// non-collidable to 9.5m, guardrail inner face at 9.5m, decoration
    /// behind the guardrail. Extents are measured from the tracked OBJ
    /// sources (barrier z +/-.28; curb x -.34..49; clutter half-extents
    /// .54/.55/1.08). These tests pin the policy constants and guards the
    /// helpers enforce; placement of the barrier centre itself is the
    /// track builder's side of the contract.
    /// </summary>
    public sealed class Q1StreetKitContractTests
    {
        [Test]
        public void CorridorConstantsMatchQ1Standard()
        {
            Assert.That(CairoAuthoredStreetKit.Q1DrivableHalfWidth, Is.EqualTo(7f));
            Assert.That(CairoAuthoredStreetKit.Q1GuardrailInnerFaceOffset, Is.EqualTo(9.5f));
            Assert.That(CairoAuthoredRoadsideClutter.GuardrailInnerFaceOffset, Is.EqualTo(9.5f));
        }

        [Test]
        public void BarrierCentreMustSitBehindFaceByHalfDepth()
        {
            // Centre at the face line would put the visible face at 9.22m,
            // inside the shoulder: not clear.
            Assert.That(CairoAuthoredStreetKit.BarrierInnerFaceOffset(9.5f),
                Is.EqualTo(9.22f).Within(.0001f));
            Assert.That(CairoAuthoredStreetKit.BarrierClearsGuardrailFace(9.5f), Is.False);
            // The old builder offset (RoadWidth * .56 = 7.84) is far inside.
            Assert.That(CairoAuthoredStreetKit.BarrierClearsGuardrailFace(7.84f), Is.False);

            Assert.That(CairoAuthoredStreetKit.BarrierCenterOffsetForGuardrailFace,
                Is.EqualTo(9.78f).Within(.0001f));
            Assert.That(CairoAuthoredStreetKit.BarrierInnerFaceOffset(
                    CairoAuthoredStreetKit.BarrierCenterOffsetForGuardrailFace),
                Is.EqualTo(9.5f).Within(.0001f));
            Assert.That(CairoAuthoredStreetKit.BarrierClearsGuardrailFace(
                CairoAuthoredStreetKit.BarrierCenterOffsetForGuardrailFace), Is.True);
        }

        [Test]
        public void CurbInnerGeometryStopsExactlyOnDrivableEdge()
        {
            var centre = CairoAuthoredStreetKit.CurbCenterOffset(14f);
            Assert.That(centre, Is.EqualTo(7.34f).Within(.0001f));
            // Innermost geometry (reflector mounts) on the 7m edge, never in.
            Assert.That(centre - CairoAuthoredStreetKit.CurbInnerExtent,
                Is.EqualTo(CairoAuthoredStreetKit.Q1DrivableHalfWidth).Within(.0001f));
            // Outer lip stays inside the non-collidable shoulder.
            Assert.That(centre + CairoAuthoredStreetKit.CurbOuterExtent,
                Is.LessThan(CairoAuthoredStreetKit.Q1GuardrailInnerFaceOffset));
        }

        [Test]
        public void ClutterClearanceCoversEachVariantHalfExtent()
        {
            Assert.That(CairoAuthoredRoadsideClutter.VariantHalfExtent(0),
                Is.EqualTo(.54f).Within(.0001f)); // planter
            Assert.That(CairoAuthoredRoadsideClutter.VariantHalfExtent(1),
                Is.EqualTo(.55f).Within(.0001f)); // crate stack
            Assert.That(CairoAuthoredRoadsideClutter.VariantHalfExtent(2),
                Is.EqualTo(1.08f).Within(.0001f)); // cafe table

            for (var variant = 0; variant < 3; variant++)
            {
                var required = CairoAuthoredRoadsideClutter.RequiredCenterlineClearance(variant);
                Assert.That(required, Is.GreaterThan(9.5f));
                Assert.That(CairoAuthoredRoadsideClutter.IsClearOfGuardrailCorridor(required, variant),
                    Is.True, $"variant {variant} at exact clearance");
                // Centre on the guardrail face still pokes into the corridor.
                Assert.That(CairoAuthoredRoadsideClutter.IsClearOfGuardrailCorridor(9.5f, variant),
                    Is.False, $"variant {variant} centred on the face");
                Assert.That(CairoAuthoredRoadsideClutter.IsClearOfGuardrailCorridor(7f, variant),
                    Is.False, $"variant {variant} on the drivable edge");
            }
        }

        [Test]
        public void CenterlineDistanceUsesSegmentNotWaypoint()
        {
            var start = new Vector3(0f, .3f, 0f);
            var end = new Vector3(0f, .3f, 12f);
            // Midpoint of the segment, 9.5m to the side: segment distance is
            // 9.5 even though the nearest waypoint is ~10.7m away.
            var midpoint = new Vector3(9.5f, 0f, 6f);
            Assert.That(CairoAuthoredRoadsideClutter.DistanceToCenterlineSegment(midpoint, start, end),
                Is.EqualTo(9.5f).Within(.0001f));
            // Beyond the segment end, distance clamps to the endpoint.
            var beyond = new Vector3(0f, 0f, 15f);
            Assert.That(CairoAuthoredRoadsideClutter.DistanceToCenterlineSegment(beyond, start, end),
                Is.EqualTo(3f).Within(.0001f));
            // Degenerate segment behaves as a point.
            Assert.That(CairoAuthoredRoadsideClutter.DistanceToCenterlineSegment(
                    new Vector3(3f, 0f, 4f), start, start),
                Is.EqualTo(5f).Within(.0001f));
        }
    }
}
