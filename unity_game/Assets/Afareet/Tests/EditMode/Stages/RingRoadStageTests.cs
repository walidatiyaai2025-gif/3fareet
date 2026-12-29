using System;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Structural EditMode checks for the الطريق الدائري (Ring Road) stage.
    /// Pure route/definition maths only — no scene build, so these run
    /// headless. Integrator note: Tests/EditMode/Stages needs an asmdef
    /// referencing Afareet.World (the root Afareet.EditModeTests assembly
    /// references only Afareet.Vehicle); Worker 5 wires that up.
    /// </summary>
    public sealed class RingRoadStageTests
    {
        [Test]
        public void DefinitionCarriesStageIdentity()
        {
            var definition = RingRoadStage.Definition;
            Assert.That(definition.Id, Is.EqualTo("ring_road"));
            Assert.That(definition.ArabicName, Is.EqualTo("الطريق الدائري"));
            Assert.That(definition.DistrictArabicName, Is.EqualTo("مدينة نصر"));
            Assert.That(definition.Difficulty, Is.EqualTo(4));
            Assert.That(definition.RivalCount, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void ContractIsInternallyValid()
        {
            Assert.That(RingRoadStage.ValidateContract(out var reason), Is.True, reason);
        }

        [Test]
        public void RouteIsLongestStageScaleAndElevated()
        {
            var points = RingRoadStage.RoutePoints();
            Assert.That(points.Length, Is.EqualTo(RingRoadStage.WaypointCount));
            // Longest/fastest feel: well beyond the ~72-segment Cairo circuit.
            Assert.That(RingRoadStage.RouteLength(points), Is.GreaterThan(900f));
            foreach (var point in points)
                Assert.That(point.y, Is.GreaterThanOrEqualTo(RingRoadStage.MinDeckHeight),
                    "Deck must stay elevated above the city for the whole lap.");
        }

        [Test]
        public void RouteSegmentsAndGradesAreDrivable()
        {
            var points = RingRoadStage.RoutePoints();
            for (var i = 0; i < points.Length; i++)
            {
                var next = points[(i + 1) % points.Length];
                var segment = Vector3.Distance(points[i], next);
                Assert.That(segment, Is.InRange(4f, 30f), $"segment {i}");
                Assert.That(Mathf.Abs(next.y - points[i].y) / segment,
                    Is.LessThanOrEqualTo(.08f), $"grade at {i}");
            }
        }

        [Test]
        public void SweepersBankButStayWithinLimit()
        {
            var points = RingRoadStage.RoutePoints();
            var maxBank = 0f;
            for (var i = 0; i < points.Length; i++)
            {
                var bank = RingRoadStage.BankDegrees(points, i);
                Assert.That(Mathf.Abs(bank),
                    Is.LessThanOrEqualTo(RingRoadStage.MaxBankDegrees + .001f));
                maxBank = Mathf.Max(maxBank, Mathf.Abs(bank));
            }
            Assert.That(maxBank, Is.GreaterThan(2f),
                "At least one sweeper must visibly bank.");
        }

        [Test]
        public void CheckpointsAreOrderedEvenlySpacedAndWrap()
        {
            var indices = RingRoadStage.Definition.CheckpointWaypointIndices;
            Assert.That(indices.Length, Is.EqualTo(RingRoadStage.CheckpointCount));
            Assert.That(indices[0], Is.EqualTo(0), "Checkpoint 0 is start/finish.");
            for (var i = 1; i < indices.Length; i++)
                Assert.That(indices[i] - indices[i - 1],
                    Is.EqualTo(RingRoadStage.CheckpointStride));
            Assert.That(indices[^1] + RingRoadStage.CheckpointStride,
                Is.EqualTo(RingRoadStage.WaypointCount),
                "Last checkpoint must wrap evenly back to start/finish.");
            Assert.That(RingRoadStage.RecommendedCheckpointTriggerWidth,
                Is.LessThan(RingRoadStage.RoadWidth),
                "Trigger must not poke through the guardrails.");
        }

        [Test]
        public void RacingLineStaysInsideGuardrails()
        {
            var points = RingRoadStage.RoutePoints();
            var apex = 0f;
            for (var i = 0; i < points.Length; i++)
            {
                var offset = RingRoadStage.RacingLineOffset(points, i);
                Assert.That(Mathf.Abs(offset),
                    Is.LessThan(RingRoadStage.RoadWidth * .5f - 2f), $"offset {i}");
                apex = Mathf.Max(apex, Mathf.Abs(offset));
            }
            Assert.That(apex, Is.GreaterThan(1f), "Racing line must actually move to apexes.");
        }

        [Test]
        public void TrafficIsDenserThanCairoStreetAndLanesFitDeck()
        {
            Assert.That(RingRoadStage.TrafficDensityMultiplier, Is.GreaterThan(1f));
            Assert.That(RingRoadStage.RecommendedTrafficPoolSize, Is.GreaterThan(8),
                "Cairo street pool is 8; the ring road must field more traffic.");
            Assert.That(RingRoadStage.TrafficLaneLateral,
                Is.LessThan(RingRoadStage.RoadWidth * .5f));
        }

        [Test]
        public void GantryLegendsAreOriginalArabicDirections()
        {
            Assert.That(RingRoadStage.GantryLegends.Length, Is.GreaterThanOrEqualTo(6));
            foreach (var legend in RingRoadStage.GantryLegends)
            {
                Assert.That(string.IsNullOrWhiteSpace(legend), Is.False);
                var hasArabic = false;
                foreach (var c in legend)
                    if (c >= '؀' && c <= 'ۿ') hasArabic = true;
                Assert.That(hasArabic, Is.True, $"legend '{legend}' must be Arabic");
            }
        }

        [Test]
        public void PerfBudgetsAreBounded()
        {
            Assert.That(RingRoadStage.MaxSceneryDrawCalls, Is.LessThanOrEqualTo(40));
            Assert.That(RingRoadStage.MaxSceneryTriangles, Is.LessThanOrEqualTo(160000));
            Assert.That(RingRoadStage.MaxDeckColliders,
                Is.EqualTo(RingRoadStage.WaypointCount));
            // Q1: one exact-face collider per side per segment.
            Assert.That(RingRoadStage.MaxGuardrailColliders,
                Is.EqualTo(RingRoadStage.WaypointCount * 2));
        }

        [Test]
        public void RouteIsDeterministic()
        {
            var a = RingRoadStage.RoutePoints();
            var b = RingRoadStage.RoutePoints();
            for (var i = 0; i < a.Length; i++)
                Assert.That(Vector3.Distance(a[i], b[i]), Is.LessThan(.0001f), $"point {i}");
        }

        [Test]
        public void BuildRejectsNullParent()
        {
            Assert.Throws<ArgumentNullException>(() => RingRoadStage.Build(null));
        }
    }
}
