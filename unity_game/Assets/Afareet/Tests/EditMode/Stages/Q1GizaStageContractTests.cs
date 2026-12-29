using System.Collections.Generic;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Q1-TRACK-001 contract for the Giza stage (NFS instructions §2):
    /// 14 m drivable asphalt, 2.5 m non-collidable shoulder each side,
    /// continuous guardrail with its inner face at |lateral| = 9.5 m, and
    /// every collidable prop behind that face with a collider matching its
    /// visible extent. The scene audit builds the stage once and measures
    /// real collider footprints against the sampled centreline; nothing
    /// here needs PlayMode.
    /// </summary>
    public sealed class Q1GizaStageContractTests
    {
        [Test]
        public void Q1SurfaceStandardConstants()
        {
            Assert.That(GizaStage.RoadWidthMeters, Is.EqualTo(14f),
                "drivable asphalt width");
            Assert.That(GizaStage.ShoulderWidthMeters, Is.InRange(2f, 3f),
                "shoulder must stay inside the 2-3 m spec");
            Assert.That(GizaStage.ShoulderWidthMeters, Is.EqualTo(2.5f));
            Assert.That(GizaStage.GuardrailFaceOffsetMeters, Is.EqualTo(9.5f),
                "guardrail inner face = half road (7) + shoulder (2.5)");
            Assert.That(GizaStage.GuardrailFaceOffsetMeters,
                Is.EqualTo(GizaStage.RoadWidthMeters * .5f +
                           GizaStage.ShoulderWidthMeters).Within(.001f));
        }

        [Test]
        public void GuardrailIsContinuousWithExactFaceBothSides()
        {
            var parent = new GameObject("Q1 Giza Guardrail Root");
            try
            {
                GizaStage.Build(parent.transform);
                var route = GizaStage.SampleRoute(GizaStage.WaypointCount);
                var rails = CollidersNamed(parent, "Giza Guardrail Collision");

                Assert.That(rails.Count, Is.EqualTo(GizaStage.WaypointCount * 2),
                    "one guardrail run per segment per side, no gaps");

                foreach (var rail in rails)
                {
                    Assert.That(rail.size.x, Is.EqualTo(.3f).Within(.001f),
                        "collider thickness matches the visible panel");
                    Assert.That(rail.size.y, Is.EqualTo(1.02f).Within(.001f),
                        "collider height matches panel + top rail");

                    // Inner face = centreline distance of the collider
                    // centre minus half thickness. The chord push keeps
                    // the face at 9.5 m mid-segment and a few cm proud at
                    // joints, never inside the corridor.
                    var centreDistance = DistanceToRoute(
                        rail.transform.position, route);
                    var face = centreDistance - rail.size.x * .5f;
                    Assert.That(face, Is.InRange(9.45f, 9.95f),
                        $"guardrail face at {face:0.00} m, expected ~9.5 m");
                }
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void NoCollidablePropIntrudesIntoCorridor()
        {
            var parent = new GameObject("Q1 Giza Corridor Root");
            try
            {
                GizaStage.Build(parent.transform);
                var route = GizaStage.SampleRoute(GizaStage.WaypointCount);

                foreach (var collider in
                         parent.GetComponentsInChildren<BoxCollider>())
                {
                    var name = collider.gameObject.name;
                    // The drivable surface itself, the ground plane and
                    // the guardrail face define the corridor; every other
                    // collider is a prop and must sit fully behind 9.5 m.
                    if (name == "Giza Road Collision" ||
                        name == "Giza Ground Collision" ||
                        name == "Giza Guardrail Collision")
                        continue;

                    foreach (var point in FootprintSamplePoints(collider))
                    {
                        var distance = DistanceToRoute(point, route);
                        Assert.That(distance,
                            Is.GreaterThanOrEqualTo(
                                GizaStage.GuardrailFaceOffsetMeters - .05f),
                            $"{name} footprint reaches {distance:0.00} m " +
                            "from the centreline, inside the 9.5 m corridor");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void RoadCollisionCoversRoadPlusShoulderOnly()
        {
            var parent = new GameObject("Q1 Giza Road Root");
            try
            {
                GizaStage.Build(parent.transform);
                var road = CollidersNamed(parent, "Giza Road Collision");

                Assert.That(road.Count, Is.EqualTo(GizaStage.WaypointCount));
                foreach (var segment in road)
                    Assert.That(segment.size.x, Is.EqualTo(19f).Within(.001f),
                        "14 m road + 2 x 2.5 m shoulder, flush with the " +
                        "guardrail face, no invisible overshoot");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void PropCollidersMatchVisibleExtents()
        {
            var parent = new GameObject("Q1 Giza Extents Root");
            try
            {
                GizaStage.Build(parent.transform);

                // Stall: crates/jars at x +/-3.9, rug front to canopy
                // back z +3.3..-1.8 (was a 5.6 x 3.4 box that left the
                // crates, jars and rug front uncollidable).
                var stalls = CollidersNamed(parent, "Giza Stall Collision");
                Assert.That(stalls.Count, Is.EqualTo(7));
                foreach (var stall in stalls)
                    AssertSize(stall, new Vector3(7.8f, 3.8f, 5.1f));

                // Sphinx: 11 m plinth, paws to crown (was 10 x 10 x 30).
                var sphinx = CollidersNamed(parent, "Giza Sphinx Collision");
                Assert.That(sphinx.Count, Is.EqualTo(1));
                AssertSize(sphinx[0], new Vector3(11f, 15f, 32f));

                // Pyramids: collider footprint equals the visible base
                // square (was 0.8x, leaving the stone corners drivable).
                var pyramids = CollidersNamed(parent, "Giza Pyramid Collision");
                Assert.That(pyramids.Count, Is.EqualTo(3));
                var bases = new List<float>();
                foreach (var pyramid in pyramids)
                {
                    Assert.That(pyramid.size.x,
                        Is.EqualTo(pyramid.size.z).Within(.001f));
                    bases.Add(pyramid.size.x);
                }
                bases.Sort();
                Assert.That(bases, Is.EqualTo(new List<float> { 34f, 50f, 66f }));

                // Previously uncollidable solid props behind the rail.
                Assert.That(CollidersNamed(parent, "Giza Camel Collision").Count,
                    Is.GreaterThanOrEqualTo(7));
                Assert.That(CollidersNamed(parent, "Giza Obelisk Collision").Count,
                    Is.EqualTo(4));
                Assert.That(
                    CollidersNamed(parent, "Giza Checkpoint Pylon Collision").Count,
                    Is.EqualTo((GizaStage.VisualCheckpointGateCount - 1) * 2));
                Assert.That(
                    CollidersNamed(parent, "Giza Gantry Pylon Collision").Count,
                    Is.EqualTo(2));
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        private static List<BoxCollider> CollidersNamed(
            GameObject parent, string name)
        {
            var found = new List<BoxCollider>();
            foreach (var collider in parent.GetComponentsInChildren<BoxCollider>())
                if (collider.gameObject.name == name)
                    found.Add(collider);
            return found;
        }

        private static void AssertSize(BoxCollider collider, Vector3 expected)
        {
            Assert.That(collider.size.x, Is.EqualTo(expected.x).Within(.001f),
                collider.gameObject.name);
            Assert.That(collider.size.y, Is.EqualTo(expected.y).Within(.001f),
                collider.gameObject.name);
            Assert.That(collider.size.z, Is.EqualTo(expected.z).Within(.001f),
                collider.gameObject.name);
        }

        /// <summary>
        /// World-space footprint corners and edge midpoints of a box
        /// collider (ground plane), so long thin colliders such as the
        /// stone wall are sampled along their road-facing edge too.
        /// </summary>
        private static IEnumerable<Vector3> FootprintSamplePoints(
            BoxCollider collider)
        {
            var hx = collider.size.x * .5f;
            var hz = collider.size.z * .5f;
            var transform = collider.transform;
            foreach (var local in new[]
                     {
                         new Vector3(-hx, 0f, -hz), new Vector3(0f, 0f, -hz),
                         new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, 0f),
                         new Vector3(hx, 0f, hz), new Vector3(0f, 0f, hz),
                         new Vector3(-hx, 0f, hz), new Vector3(-hx, 0f, 0f),
                     })
            {
                var world = transform.TransformPoint(
                    collider.center + local);
                world.y = 0f;
                yield return world;
            }
        }

        /// <summary>Shortest ground-plane distance to the closed route.</summary>
        private static float DistanceToRoute(Vector3 point, Vector3[] route)
        {
            var best = float.PositiveInfinity;
            for (var i = 0; i < route.Length; i++)
            {
                var a = route[i];
                var b = route[(i + 1) % route.Length];
                var ab = b - a;
                var t = Mathf.Clamp01(
                    Vector3.Dot(point - a, ab) / ab.sqrMagnitude);
                var closest = a + ab * t;
                var dx = point.x - closest.x;
                var dz = point.z - closest.z;
                var distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance < best) best = distance;
            }
            return best;
        }
    }
}
