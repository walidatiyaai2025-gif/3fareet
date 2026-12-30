using System.Collections.Generic;
using Afareet.Traffic;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Traffic
{
    public sealed class CairoTrafficPolicyTests
    {
        private const float RouteLength = 480f;

        [Test]
        public void ContractIsValidAndLanesStayInsideRoad()
        {
            Assert.That(CairoTrafficPolicy.ValidateContract(out var reason), Is.True, reason);
            for (var slot = 0; slot < CairoTrafficPolicy.TrafficPoolSize; slot++)
                Assert.That(Mathf.Abs(CairoTrafficPolicy.LaneLateralForSlot(slot)),
                    Is.LessThan(CairoTrafficPolicy.RoadHalfWidth));
        }

        [Test]
        public void ParkedCarsSitBeyondRailAndAlternateSides()
        {
            for (var i = 0; i < CairoTrafficPolicy.ParkedCarCount; i++)
            {
                var lateral = CairoTrafficPolicy.ParkedLateralForIndex(i);
                Assert.That(Mathf.Abs(lateral), Is.GreaterThan(CairoTrafficPolicy.RailLateral));
                Assert.That(Mathf.Sign(lateral), Is.EqualTo(i % 2 == 0 ? 1f : -1f));
            }
        }

        [Test]
        public void VariantsAndSpeedsAreDeterministicAndBounded()
        {
            for (var slot = 0; slot < 64; slot++)
            {
                Assert.That(CairoTrafficPolicy.VariantForSlot(slot),
                    Is.InRange(0, CairoTrafficPolicy.VariantCount - 1));
                Assert.That(CairoTrafficPolicy.CruiseSpeedForSlot(slot),
                    Is.InRange(CairoTrafficPolicy.MinCruiseSpeed, CairoTrafficPolicy.MaxCruiseSpeed));
                Assert.That(CairoTrafficPolicy.CruiseSpeedForSlot(slot),
                    Is.EqualTo(CairoTrafficPolicy.CruiseSpeedForSlot(slot)));
            }
        }

        [Test]
        public void InitialPoolSpreadHasNoSameLaneOverlap()
        {
            var byLane = new Dictionary<float, List<float>>();
            for (var slot = 0; slot < CairoTrafficPolicy.TrafficPoolSize; slot++)
            {
                var lane = CairoTrafficPolicy.LaneLateralForSlot(slot);
                if (!byLane.TryGetValue(lane, out var arcs)) byLane[lane] = arcs = new List<float>();
                arcs.Add(CairoTrafficPolicy.InitialArcForSlot(slot, RouteLength));
            }
            foreach (var arcs in byLane.Values)
            foreach (var a in arcs)
            foreach (var b in arcs)
            {
                if (Mathf.Approximately(a, b)) continue;
                var gap = Mathf.Abs(CairoTrafficPolicy.SignedArcDelta(a, b, RouteLength));
                Assert.That(gap, Is.GreaterThan(8f), "ambient cars must not spawn overlapped");
            }
        }

        [Test]
        public void WrapAndSignedDeltaHandleCircuitSeam()
        {
            Assert.That(CairoTrafficPolicy.WrapArc(RouteLength + 5f, RouteLength), Is.EqualTo(5f));
            Assert.That(CairoTrafficPolicy.WrapArc(-5f, RouteLength), Is.EqualTo(RouteLength - 5f));
            Assert.That(CairoTrafficPolicy.SignedArcDelta(RouteLength - 5f, 5f, RouteLength),
                Is.EqualTo(10f));
            Assert.That(CairoTrafficPolicy.SignedArcDelta(5f, RouteLength - 5f, RouteLength),
                Is.EqualTo(-10f));
        }

        [Test]
        public void FollowSpeedKeepsGapWithoutReversing()
        {
            Assert.That(CairoTrafficPolicy.FollowSpeed(12f, 8f, 40f), Is.EqualTo(12f));
            var closing = CairoTrafficPolicy.FollowSpeed(12f, 8f, 7f);
            Assert.That(closing, Is.LessThan(12f));
            Assert.That(closing, Is.GreaterThan(0f));
            Assert.That(CairoTrafficPolicy.FollowSpeed(12f, 8f, 0f), Is.LessThanOrEqualTo(8f));
            Assert.That(CairoTrafficPolicy.FollowSpeed(9f, 12f, 7f), Is.LessThanOrEqualTo(9f));
        }

        [Test]
        public void DistanceTiersAndCadenceAreOrdered()
        {
            Assert.That(CairoTrafficPolicy.TierForDistance(10f),
                Is.EqualTo(TrafficDistanceTier.Full));
            Assert.That(CairoTrafficPolicy.TierForDistance(100f),
                Is.EqualTo(TrafficDistanceTier.Reduced));
            Assert.That(CairoTrafficPolicy.TierForDistance(200f),
                Is.EqualTo(TrafficDistanceTier.Hidden));
            Assert.That(CairoTrafficPolicy.UpdateCadence(TrafficDistanceTier.Full), Is.EqualTo(1));
            Assert.That(CairoTrafficPolicy.UpdateCadence(TrafficDistanceTier.Reduced),
                Is.GreaterThan(1));
            Assert.That(CairoTrafficPolicy.UpdateCadence(TrafficDistanceTier.Hidden),
                Is.GreaterThan(CairoTrafficPolicy.UpdateCadence(TrafficDistanceTier.Reduced)));
        }

        [Test]
        public void LodIndexStepsDownWithDistance()
        {
            Assert.That(CairoTrafficPolicy.LodIndexForDistance(10f), Is.EqualTo(0));
            Assert.That(CairoTrafficPolicy.LodIndexForDistance(
                CairoTrafficPolicy.HighLodDistance), Is.EqualTo(0));
            Assert.That(CairoTrafficPolicy.LodIndexForDistance(70f), Is.EqualTo(1));
            Assert.That(CairoTrafficPolicy.LodIndexForDistance(120f), Is.EqualTo(2));
            Assert.That(CairoTrafficPolicy.MediumLodDistance,
                Is.LessThan(CairoTrafficPolicy.HiddenTierDistance));
        }

        [Test]
        public void RespawnOnlyRecyclesCarsOutsidePlayerWindow()
        {
            Assert.That(CairoTrafficPolicy.TryRespawnArc(150f, 100f, 0, RouteLength, out _),
                Is.False, "car 50 m ahead stays");
            Assert.That(CairoTrafficPolicy.TryRespawnArc(20f, 100f, 0, RouteLength, out _),
                Is.False, "car 80 m behind stays");
            Assert.That(CairoTrafficPolicy.TryRespawnArc(400f, 100f, 1, RouteLength, out var arc),
                Is.True, "car far behind on the circuit recycles");
            var lead = CairoTrafficPolicy.SignedArcDelta(100f, arc, RouteLength);
            Assert.That(lead, Is.GreaterThan(CairoTrafficPolicy.FullTierDistance),
                "respawn must not pop in at full tier");
            Assert.That(lead, Is.LessThan(CairoTrafficPolicy.RespawnAheadDistance));
        }

        [Test]
        public void ParkedCadenceCoversWholeRoute()
        {
            var previous = -1f;
            for (var i = 0; i < CairoTrafficPolicy.ParkedCarCount; i++)
            {
                var arc = CairoTrafficPolicy.ParkedArcForIndex(i, RouteLength);
                Assert.That(arc, Is.InRange(0f, RouteLength));
                Assert.That(arc, Is.GreaterThan(previous));
                previous = arc;
            }
        }

        [Test]
        public void VariantMeshesBuildWithAllSubmeshes()
        {
            for (var variant = 0; variant < CairoTrafficPolicy.VariantCount; variant++)
            {
                var mesh = TrafficVehicleMeshBuilder.MeshForVariant(variant);
                Assert.That(mesh, Is.Not.Null);
                Assert.That(mesh.subMeshCount, Is.EqualTo(TrafficVehicleMeshBuilder.SubmeshCount));
                Assert.That(mesh.vertexCount, Is.GreaterThan(50));
                // Ground plane: wheels touch y=0, nothing sinks below the street.
                Assert.That(mesh.bounds.min.y, Is.GreaterThanOrEqualTo(-.01f));
                Assert.That(mesh.bounds.size.z, Is.InRange(3.5f, 5.5f), "car-length scale cue");
                Assert.That(mesh.bounds.size.x, Is.InRange(1.6f, 2.2f), "car-width scale cue");
            }
        }
    }
}
