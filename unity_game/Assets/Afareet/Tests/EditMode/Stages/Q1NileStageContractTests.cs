using System.Collections.Generic;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Q1-TRACK-001 contract for the Nile Corniche stage (NFS §2):
    /// 14 m drivable asphalt, 2.5 m non-collidable shoulder each side,
    /// continuous guardrail both sides (river side included) with its
    /// inner face at |lateral| 9.5 m and a collider exactly matching
    /// the visible panel, shoulder supported to the rail face, and
    /// every collidable prop behind that face. The scene audit builds
    /// the stage and measures real collider footprints against the
    /// sampled centreline; nothing here needs PlayMode.
    /// </summary>
    public sealed class Q1NileStageContractTests
    {
        [Test]
        public void Q1SurfaceStandardConstants()
        {
            Assert.That(NileCornicheStage.RoadWidth, Is.EqualTo(14f).Within(.001f),
                "drivable asphalt width");
            Assert.That(NileCornicheStage.ShoulderWidth, Is.InRange(2f, 3f),
                "shoulder must stay inside the 2-3 m spec");
            Assert.That(NileCornicheStage.ShoulderWidth, Is.EqualTo(2.5f).Within(.001f));
            Assert.That(NileCornicheStage.GuardrailInnerLateral, Is.EqualTo(9.5f).Within(.001f),
                "guardrail inner face = half road (7) + shoulder (2.5)");
            Assert.That(NileCornicheStage.GuardrailInnerLateral,
                Is.EqualTo(NileCornicheStage.RoadWidth * .5f +
                           NileCornicheStage.ShoulderWidth).Within(.001f));
            Assert.That(NileCornicheStage.GuardrailOuterLateral,
                Is.EqualTo(NileCornicheStage.GuardrailInnerLateral +
                           NileCornicheStage.GuardrailThickness).Within(.001f));
            Assert.That(NileCornicheStage.RoadCollisionWidth,
                Is.EqualTo(NileCornicheStage.GuardrailOuterLateral * 2f).Within(.001f),
                "shoulder supported right up to the rail outer face");
        }

        [Test]
        public void AllPropsStandBehindGuardrail()
        {
            var outer = NileCornicheStage.GuardrailOuterLateral;
            Assert.That(NileCornicheStage.GatePylonLateral - .575f, Is.GreaterThan(outer),
                "checkpoint pylon base behind guardrail");
            Assert.That(NileCornicheStage.StartTowerLateral - .45f, Is.GreaterThan(outer),
                "start tower cap behind guardrail");
            Assert.That(NileCornicheStage.LampLateral - .30f, Is.GreaterThan(outer),
                "lamp base behind guardrail");
            Assert.That(NileCornicheStage.PalmLateral - .24f, Is.GreaterThan(outer),
                "palm trunk behind guardrail");
            Assert.That(NileCornicheStage.ChevronLateral - 1.1f, Is.GreaterThan(outer),
                "chevron board inner edge behind guardrail");
        }

        [Test]
        public void OverheadFurnitureClearsCarAndCamera()
        {
            Assert.That(NileCornicheStage.BridgeDeckBottomHeight,
                Is.GreaterThanOrEqualTo(9f), "bridge deck underside over the road");
            Assert.That(NileCornicheStage.GateChevronBottomHeight,
                Is.GreaterThanOrEqualTo(4.5f), "lowest gate chevron");
            Assert.That(NileCornicheStage.StartBannerBottomHeight,
                Is.GreaterThanOrEqualTo(4.5f), "start banner / lights");
        }

        [Test]
        public void GameplayConstantsPreserved()
        {
            // Q1 surface work must not retune race shape or public API.
            Assert.That(NileCornicheStage.StageId, Is.EqualTo("nile_corniche"));
            Assert.That(NileCornicheStage.Difficulty, Is.EqualTo(2));
            Assert.That(NileCornicheStage.RivalCount, Is.EqualTo(3));
            Assert.That(NileCornicheStage.WaypointCount, Is.EqualTo(72));
            Assert.That(NileCornicheStage.CheckpointGateIndices().Length, Is.EqualTo(12));
            Assert.That(NileCornicheStage.PracticalLightCount, Is.InRange(1, 8));
            Assert.That(NileCornicheStage.Definition.RoadWidthMeters,
                Is.EqualTo(14f).Within(.001f));
        }

        [Test]
        public void GuardrailIsContinuousWithExactFaceBothSides()
        {
            var parent = new GameObject("Q1 Nile Guardrail Root");
            try
            {
                NileCornicheStage.Build(parent.transform);
                var route = NileCornicheStage.SampleRoute();
                var rails = CollidersNamed(parent, "Nile Guardrail Collision");

                Assert.That(rails.Count,
                    Is.EqualTo(NileCornicheStage.WaypointCount * 2),
                    "one guardrail run per segment per side, no gaps " +
                    "(river side included)");

                foreach (var rail in rails)
                {
                    Assert.That(rail.size.x,
                        Is.EqualTo(NileCornicheStage.GuardrailThickness).Within(.001f),
                        "collider thickness matches the visible panel");
                    Assert.That(rail.size.y,
                        Is.EqualTo(NileCornicheStage.GuardrailHeight).Within(.001f),
                        "collider height matches panel + top rail");
                    Assert.That(rail.transform.position.y - rail.size.y * .5f,
                        Is.EqualTo(0f).Within(.001f),
                        "rail collider reaches the ground, no gap underneath");

                    // Inner face = centreline distance of the collider
                    // centre minus half thickness. The sagitta/joint push
                    // keeps the face at 9.5 m on straights and a few cm
                    // proud at the hairpin, never inside the corridor.
                    var centreDistance = DistanceToRoute(
                        rail.transform.position, route);
                    var face = centreDistance - rail.size.x * .5f;
                    Assert.That(face, Is.InRange(9.45f, 9.80f),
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
            var parent = new GameObject("Q1 Nile Corridor Root");
            try
            {
                NileCornicheStage.Build(parent.transform);
                var route = NileCornicheStage.SampleRoute();

                foreach (var collider in
                         parent.GetComponentsInChildren<BoxCollider>())
                {
                    var name = collider.gameObject.name;
                    // The supported surface, the ground plane and the
                    // guardrail face define the corridor; every other
                    // collider is a prop and must sit fully behind 9.5 m.
                    if (name.StartsWith("Nile Road Collision") ||
                        name == "Nile Corniche Ground Collision" ||
                        name == "Nile Guardrail Collision")
                        continue;

                    foreach (var point in FootprintSamplePoints(collider))
                    {
                        var distance = DistanceToRoute(point, route);
                        Assert.That(distance,
                            Is.GreaterThanOrEqualTo(
                                NileCornicheStage.GuardrailInnerLateral - .05f),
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
        public void RoadAndGroundCollidersMatchVisibleSurface()
        {
            var parent = new GameObject("Q1 Nile Surface Root");
            try
            {
                NileCornicheStage.Build(parent.transform);

                var road = new List<BoxCollider>();
                foreach (var collider in
                         parent.GetComponentsInChildren<BoxCollider>())
                    if (collider.gameObject.name.StartsWith("Nile Road Collision"))
                        road.Add(collider);
                Assert.That(road.Count, Is.EqualTo(NileCornicheStage.WaypointCount));
                foreach (var segment in road)
                {
                    Assert.That(segment.size.x,
                        Is.EqualTo(NileCornicheStage.RoadCollisionWidth).Within(.001f),
                        "14 m road + shoulders to the rail outer face, " +
                        "no invisible overshoot beyond it");
                    Assert.That(
                        segment.transform.position.y + segment.size.y * .5f,
                        Is.EqualTo(.20f).Within(.001f),
                        "slab top flush with the asphalt visual");
                }

                // Ground collider matches the visible city-ground quad
                // (x -190..53.5 riverbank) instead of floating over
                // the river.
                var ground = CollidersNamed(parent, "Nile Corniche Ground Collision");
                Assert.That(ground.Count, Is.EqualTo(1));
                Assert.That(ground[0].size.x, Is.EqualTo(243.5f).Within(.001f));
                Assert.That(
                    ground[0].transform.position.x + ground[0].size.x * .5f,
                    Is.EqualTo(53.5f).Within(.001f),
                    "east edge at the riverbank, not over the water");

                // Exact-face prop colliders behind the rail: gate pylon
                // base + shaft per side per non-start gate, start legs.
                Assert.That(CollidersNamed(parent, "Nile Gate Pylon Collision").Count,
                    Is.EqualTo((NileCornicheStage.CheckpointGateIndices().Length - 1) * 4));
                Assert.That(CollidersNamed(parent, "Nile Start Tower Collision").Count,
                    Is.EqualTo(4));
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

        /// <summary>
        /// World-space footprint corners and edge midpoints of a box
        /// collider (ground plane).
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
