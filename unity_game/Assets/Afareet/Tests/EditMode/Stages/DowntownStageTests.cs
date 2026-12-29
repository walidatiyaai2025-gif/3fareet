using System.Collections.Generic;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    public sealed class DowntownStageTests
    {
        [Test]
        public void DefinitionCarriesStageIdentityAndDifficulty()
        {
            var definition = DowntownStage.Definition;

            Assert.That(definition.Id, Is.EqualTo("downtown"));
            Assert.That(definition.ArabicName, Is.EqualTo("وسط البلد"));
            Assert.That(definition.EnglishName, Is.EqualTo("Downtown Cairo"));
            Assert.That(definition.Difficulty, Is.EqualTo(3));
            Assert.That(definition.RivalCount, Is.EqualTo(3));
            Assert.That(definition.RoadWidthMeters, Is.EqualTo(14f).Within(0.001f));
            Assert.That(definition.WaypointCount, Is.EqualTo(DowntownStage.WaypointCount));
            Assert.That(definition.CheckpointGateCount,
                Is.EqualTo(DowntownStage.CheckpointGateIndices().Length));
        }

        [Test]
        public void RouteIsClosedTechnicalLoopOfExpectedLength()
        {
            var route = DowntownStage.SampleRoute();

            Assert.That(route.Length, Is.EqualTo(66));
            Assert.That(DowntownStage.RouteLengthMeters(), Is.InRange(500f, 700f));
            Assert.That(DowntownStage.Definition.RouteLengthMeters,
                Is.EqualTo(DowntownStage.RouteLengthMeters()).Within(0.01f));

            for (var i = 0; i < route.Length; i++)
            {
                var leg = Vector3.Distance(route[i], route[(i + 1) % route.Length]);
                Assert.That(leg, Is.InRange(2.5f, 12f), $"leg {i}");
                Assert.That(route[i].y, Is.EqualTo(0f).Within(0.001f), $"point {i} height");
            }
        }

        [Test]
        public void RouteCornersAreTechnicalButNeverHairpinSharpPerSegment()
        {
            var route = DowntownStage.SampleRoute();
            var technical = 0;
            for (var i = 0; i < route.Length; i++)
            {
                var prev = route[(i - 1 + route.Length) % route.Length];
                var next = route[(i + 1) % route.Length];
                var turn = Vector3.Angle(route[i] - prev, next - route[i]);
                Assert.That(turn, Is.LessThan(35f), $"turn at {i}");
                if (turn > 10f) technical++;
            }
            // Difficulty 3 street circuit: most samples are working a
            // corner, kink or dog-leg, not cruising a straight.
            Assert.That(technical, Is.GreaterThan(20));
        }

        [Test]
        public void RouteNeverFoldsBackOntoItselfWithinRoadWidth()
        {
            var route = DowntownStage.SampleRoute();
            for (var i = 0; i < route.Length; i++)
            {
                for (var j = 0; j < route.Length; j++)
                {
                    var separation = Mathf.Min(
                        Mathf.Abs(i - j), route.Length - Mathf.Abs(i - j));
                    if (separation < 4) continue;
                    Assert.That(Vector3.Distance(route[i], route[j]),
                        Is.GreaterThan(DowntownStage.RoadWidth),
                        $"points {i} and {j}");
                }
            }
        }

        [Test]
        public void StartIsOnSouthStraightHeadingEast()
        {
            var route = DowntownStage.SampleRoute();
            var heading = (route[1] - route[route.Length - 1]).normalized;

            Assert.That(route[0].z, Is.LessThan(-60f), "start on the southern street");
            Assert.That(heading.x, Is.GreaterThan(0.85f), "start heading east");
            // Eastern tram avenue stays east; western return stays west.
            for (var i = 18; i <= 30; i++)
                Assert.That(route[i].x, Is.GreaterThan(55f), $"avenue point {i}");
            for (var i = 48; i <= 60; i++)
                Assert.That(route[i].x, Is.LessThan(-50f), $"west return point {i}");
        }

        [Test]
        public void CheckpointGatesAreOrderedUniqueAndCoverTheLoop()
        {
            var gates = DowntownStage.CheckpointGateIndices();

            Assert.That(gates.Length, Is.EqualTo(11));
            Assert.That(gates[0], Is.EqualTo(0), "first gate is the start/finish gantry");
            var seen = new HashSet<int>();
            for (var i = 0; i < gates.Length; i++)
            {
                Assert.That(seen.Add(gates[i]), Is.True, $"duplicate gate {gates[i]}");
                Assert.That(gates[i], Is.InRange(0, DowntownStage.WaypointCount - 1));
                if (i > 0)
                    Assert.That(gates[i], Is.GreaterThan(gates[i - 1]),
                        "gates strictly increase in race order");
            }
            for (var i = 1; i < gates.Length; i++)
                Assert.That(gates[i] - gates[i - 1],
                    Is.EqualTo(DowntownStage.CheckpointGateEvery));
            Assert.That(DowntownStage.WaypointCount - gates[gates.Length - 1],
                Is.EqualTo(DowntownStage.CheckpointGateEvery));
        }

        [Test]
        public void PreviewRoutePointsMatchSampledRouteXz()
        {
            var preview = DowntownStage.PreviewRoutePoints();
            var route = DowntownStage.SampleRoute();

            Assert.That(preview.Length, Is.EqualTo(route.Length));
            for (var i = 0; i < route.Length; i++)
            {
                Assert.That(preview[i].x, Is.EqualTo(route[i].x).Within(0.001f), $"x {i}");
                Assert.That(preview[i].y, Is.EqualTo(route[i].z).Within(0.001f), $"z {i}");
            }
        }

        [Test]
        public void ControlPointsAreDefensivelyCopied()
        {
            var first = DowntownStage.ControlPoints();
            var original = first[0];
            first[0] = Vector3.zero;

            Assert.That(DowntownStage.ControlPoints()[0], Is.EqualTo(original));
            Assert.That(first.Length * DowntownStage.SamplesPerControlPoint,
                Is.EqualTo(DowntownStage.WaypointCount));
        }

        [Test]
        public void ShopNamesAreInventedNonEmptyAndUnique()
        {
            Assert.That(DowntownStage.ShopNames.Length, Is.GreaterThanOrEqualTo(8));
            var seen = new HashSet<string>();
            foreach (var name in DowntownStage.ShopNames)
            {
                Assert.That(string.IsNullOrWhiteSpace(name), Is.False);
                Assert.That(seen.Add(name), Is.True, $"duplicate shop name {name}");
            }
        }

        [Test]
        public void PracticalLightsStayWithinMobileBudget()
        {
            // CairoNightLightingPolicy Low tier caps enabled practicals at 8.
            Assert.That(DowntownStage.PracticalLightCount, Is.InRange(1, 8));
        }
    }
}
