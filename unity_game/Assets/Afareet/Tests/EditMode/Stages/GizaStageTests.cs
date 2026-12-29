using System;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Structural contract for the Giza stage («الأهرامات والجيزة»):
    /// identity/difficulty, a closed sweeping route of comparable length to
    /// the Cairo circuit, waypoint/checkpoint parity for the shared race
    /// runtime, and the authored performance budgets. Scene assertions build
    /// the stage once and destroy it again; nothing here needs PlayMode.
    /// </summary>
    public sealed class GizaStageTests
    {
        [Test]
        public void DefinitionCarriesStageIdentity()
        {
            var definition = GizaStage.Definition;

            Assert.That(definition.Id, Is.EqualTo("giza"));
            Assert.That(definition.ArabicName, Is.EqualTo("الأهرامات والجيزة"));
            Assert.That(definition.Difficulty, Is.EqualTo(3));
            Assert.That(definition.RivalCount, Is.EqualTo(3));
            Assert.That(definition.RoadWidthMeters, Is.EqualTo(14f));
            Assert.That(GizaStage.StageId, Is.EqualTo(definition.Id));
            Assert.That(GizaStage.ArabicName, Is.EqualTo(definition.ArabicName));
            Assert.That(GizaStage.Difficulty, Is.EqualTo(definition.Difficulty));
        }

        [Test]
        public void CheckpointsMatchWaypointsForSharedRaceRuntime()
        {
            // RaceCheckpointRuntimeBuilder.Build creates one ordered trigger
            // per waypoint; AiRacer.Configure consumes the same list.
            Assert.That(GizaStage.Definition.CheckpointCount,
                Is.EqualTo(GizaStage.Definition.WaypointCount));
            Assert.That(GizaStage.WaypointCount % GizaStage.VisualCheckpointGateCount,
                Is.EqualTo(0), "visual gates must land exactly on waypoints");
        }

        [Test]
        public void RouteIsClosedSweepingAndComparableLength()
        {
            var route = GizaStage.SampleRoute(GizaStage.WaypointCount);

            Assert.That(route.Length, Is.EqualTo(GizaStage.WaypointCount));

            var length = GizaStage.RouteLength(route);
            Assert.That(length, Is.InRange(700f, 900f),
                "Giza lap should be a full-length circuit, not a sprint stub");
            Assert.That(GizaStage.Definition.ApproximateLengthMeters,
                Is.EqualTo(length).Within(.5f));

            // Sweeping fast corners: no hairpins anywhere on the loop.
            Assert.That(GizaStage.MinCornerRadius(route), Is.GreaterThan(40f));

            // Closed loop with even spacing: no duplicate or jumped samples,
            // including across the start/finish wrap.
            for (var i = 0; i < route.Length; i++)
            {
                var step = Vector3.Distance(route[i], route[(i + 1) % route.Length]);
                Assert.That(step, Is.InRange(3f, 14f), $"sample {i} spacing");
                Assert.That(route[i].y, Is.EqualTo(0f), $"sample {i} stays on the plateau");
            }
        }

        [Test]
        public void RouteHitsEveryControlPoint()
        {
            var control = GizaStage.RouteControlPoints();
            var route = GizaStage.SampleRoute(GizaStage.WaypointCount);
            var perSegment = GizaStage.WaypointCount / control.Length;

            Assert.That(control.Length, Is.GreaterThanOrEqualTo(10));
            for (var i = 0; i < control.Length; i++)
            {
                var sample = route[i * perSegment];
                Assert.That(sample.x, Is.EqualTo(control[i].x).Within(.01f));
                Assert.That(sample.z, Is.EqualTo(control[i].y).Within(.01f));
            }

            // The returned polygon is a copy; mutating it must not poison
            // later route sampling.
            control[0] = Vector2.zero;
            Assert.That(GizaStage.RouteControlPoints()[0], Is.Not.EqualTo(Vector2.zero));
        }

        [Test]
        public void SampleRouteRejectsInvalidCounts()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => GizaStage.SampleRoute(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => GizaStage.SampleRoute(95));
            Assert.Throws<ArgumentNullException>(() => GizaStage.RouteLength(null));
            Assert.Throws<ArgumentNullException>(() => GizaStage.MinCornerRadius(null));
            Assert.Throws<ArgumentNullException>(() => GizaStage.Build(null));
            Assert.Throws<ArgumentNullException>(() => GizaStage.ApplyDuskLighting(null));
        }

        [Test]
        public void BuildProducesPlayableTrackWithinBudgets()
        {
            var parent = new GameObject("GizaStageTests Root");
            try
            {
                var track = GizaStage.Build(parent.transform);

                Assert.That(track.Waypoints.Count, Is.EqualTo(GizaStage.WaypointCount));
                for (var i = 0; i < track.Waypoints.Count; i++)
                    Assert.That(track.Waypoints[i], Is.Not.Null, $"waypoint {i}");

                // Start pose and rival grid come from TrackRuntime, exactly
                // as AfareetBootstrap consumes CairoTrackBuilder's track.
                Assert.That(track.StartPosition.y, Is.GreaterThan(0f));
                var gridSlots = new Vector3[GizaStage.RivalCount];
                for (var i = 0; i < gridSlots.Length; i++)
                {
                    gridSlots[i] = track.GridPosition(i + 1);
                    for (var j = 0; j < i; j++)
                        Assert.That(Vector3.Distance(gridSlots[i], gridSlots[j]),
                            Is.GreaterThan(2f), "rival grid slots must not overlap");
                }

                var renderers = parent.GetComponentsInChildren<MeshRenderer>();
                Assert.That(renderers.Length, Is.LessThanOrEqualTo(GizaStage.MaxRendererCount),
                    "static geometry must stay batched per material");
                Assert.That(renderers.Length, Is.GreaterThan(8),
                    "stage should actually contain dressed geometry");

                var triangles = 0;
                foreach (var filter in parent.GetComponentsInChildren<MeshFilter>())
                    triangles += filter.sharedMesh.triangles.Length / 3;
                Assert.That(triangles, Is.LessThanOrEqualTo(GizaStage.MaxTriangleCount));
                Assert.That(triangles, Is.GreaterThan(10000),
                    "pyramids/sphinx/road dressing should be real geometry");

                var colliders = parent.GetComponentsInChildren<Collider>();
                Assert.That(colliders.Length, Is.LessThanOrEqualTo(GizaStage.MaxColliderCount));
                Assert.That(colliders.Length, Is.GreaterThanOrEqualTo(GizaStage.WaypointCount),
                    "every road segment needs collision");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
