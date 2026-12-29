using System.Collections.Generic;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    public sealed class NileCornicheStageTests
    {
        [Test]
        public void DefinitionCarriesStageIdentityAndDifficulty()
        {
            var definition = NileCornicheStage.Definition;

            Assert.That(definition.Id, Is.EqualTo("nile_corniche"));
            Assert.That(definition.ArabicName, Is.EqualTo("كورنيش النيل"));
            Assert.That(definition.Difficulty, Is.EqualTo(2));
            Assert.That(definition.RivalCount, Is.EqualTo(3));
            Assert.That(definition.RoadWidthMeters, Is.EqualTo(14f).Within(0.001f));
            Assert.That(definition.WaypointCount, Is.EqualTo(NileCornicheStage.WaypointCount));
            Assert.That(definition.CheckpointGateCount,
                Is.EqualTo(NileCornicheStage.CheckpointGateIndices().Length));
        }

        [Test]
        public void RouteIsClosedLoopComparableToExistingTrack()
        {
            var route = NileCornicheStage.SampleRoute();

            Assert.That(route.Length, Is.EqualTo(72));
            // Existing Cairo circuit is ~503 m; the corniche must be a real
            // playable route of comparable length, not a short loop.
            Assert.That(NileCornicheStage.RouteLengthMeters(),
                Is.InRange(450f, 560f));
            Assert.That(NileCornicheStage.Definition.RouteLengthMeters,
                Is.EqualTo(NileCornicheStage.RouteLengthMeters()).Within(0.01f));

            // Every leg (including the closing leg back to the start) is a
            // drivable segment: no duplicates, no teleport jumps.
            for (var i = 0; i < route.Length; i++)
            {
                var leg = Vector3.Distance(route[i], route[(i + 1) % route.Length]);
                Assert.That(leg, Is.InRange(2.5f, 12f), $"leg {i}");
                Assert.That(route[i].y, Is.EqualTo(0f).Within(0.001f), $"point {i} height");
            }
        }

        [Test]
        public void RouteCornersAreVariedButNeverHairpinSharpPerSegment()
        {
            var route = NileCornicheStage.SampleRoute();
            var gentle = 0;
            var medium = 0;
            for (var i = 0; i < route.Length; i++)
            {
                var prev = route[(i - 1 + route.Length) % route.Length];
                var next = route[(i + 1) % route.Length];
                var turn = Vector3.Angle(route[i] - prev, next - route[i]);
                Assert.That(turn, Is.LessThan(35f), $"turn at {i}");
                if (turn < 4f) gentle++;
                else if (turn > 10f) medium++;
            }
            // Long corniche straights plus real corners (hairpin, chicanes,
            // sweeper): both populations must exist.
            Assert.That(gentle, Is.GreaterThan(8));
            Assert.That(medium, Is.GreaterThan(8));
        }

        [Test]
        public void RouteNeverFoldsBackOntoItselfWithinRoadWidth()
        {
            var route = NileCornicheStage.SampleRoute();
            // Non-neighbouring centreline points stay farther apart than the
            // 14 m road width, so opposite edges/boundary colliders of one
            // part of the route cannot intrude into another part.
            for (var i = 0; i < route.Length; i++)
            {
                for (var j = 0; j < route.Length; j++)
                {
                    var separation = Mathf.Min(
                        Mathf.Abs(i - j), route.Length - Mathf.Abs(i - j));
                    if (separation < 4) continue;
                    Assert.That(Vector3.Distance(route[i], route[j]),
                        Is.GreaterThan(NileCornicheStage.RoadWidth),
                        $"points {i} and {j}");
                }
            }
        }

        [Test]
        public void StartIsOnCornicheHeadingNorthWithRiverOnRight()
        {
            var route = NileCornicheStage.SampleRoute();
            var start = route[0];
            var heading = (route[1] - route[route.Length - 1]).normalized;

            Assert.That(start.x, Is.GreaterThan(30f), "start on the eastern corniche straight");
            Assert.That(heading.z, Is.GreaterThan(0.85f), "start heading north");
            // The eastern straight stays east (river side) for its whole run.
            for (var i = 0; i <= 15; i++)
                Assert.That(route[i].x, Is.GreaterThan(30f), $"corniche point {i}");
            // And the western return stays west, between the buildings.
            for (var i = 36; i <= 51; i++)
                Assert.That(route[i].x, Is.LessThan(-20f), $"west return point {i}");
        }

        [Test]
        public void CheckpointGatesAreOrderedUniqueAndCoverTheLoop()
        {
            var gates = NileCornicheStage.CheckpointGateIndices();

            Assert.That(gates.Length, Is.EqualTo(12));
            Assert.That(gates[0], Is.EqualTo(0), "first gate is the start/finish gantry");
            var seen = new HashSet<int>();
            for (var i = 0; i < gates.Length; i++)
            {
                Assert.That(seen.Add(gates[i]), Is.True, $"duplicate gate {gates[i]}");
                Assert.That(gates[i], Is.InRange(0, NileCornicheStage.WaypointCount - 1));
                if (i > 0)
                    Assert.That(gates[i], Is.GreaterThan(gates[i - 1]),
                        "gates strictly increase in race order");
            }
            // Even cadence: every gate is the same number of waypoints after
            // the previous one, including across the start line.
            for (var i = 1; i < gates.Length; i++)
                Assert.That(gates[i] - gates[i - 1],
                    Is.EqualTo(NileCornicheStage.CheckpointGateEvery));
            Assert.That(NileCornicheStage.WaypointCount - gates[gates.Length - 1],
                Is.EqualTo(NileCornicheStage.CheckpointGateEvery));
        }

        [Test]
        public void ControlPointsAreDefensivelyCopied()
        {
            var first = NileCornicheStage.ControlPoints();
            var original = first[0];
            first[0] = Vector3.zero;

            Assert.That(NileCornicheStage.ControlPoints()[0], Is.EqualTo(original));
            Assert.That(first.Length * NileCornicheStage.SamplesPerControlPoint,
                Is.EqualTo(NileCornicheStage.WaypointCount));
        }

        [Test]
        public void PracticalLightsStayWithinMobileBudget()
        {
            // CairoNightLightingPolicy Low tier caps enabled practicals at 8;
            // the stage authors fewer so vehicle accents keep headroom.
            Assert.That(NileCornicheStage.PracticalLightCount, Is.InRange(1, 8));
        }
    }
}
