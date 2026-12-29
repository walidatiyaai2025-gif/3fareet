using System.Collections.Generic;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Q1-TRACK-001 contract for the Downtown stage (NFS instructions
    /// §2): 14 m drivable asphalt, 2.5 m non-collidable rumble shoulder
    /// each side, a continuous guardrail whose inner face sits at
    /// |lateral| 9.5 m with the collider exactly matching the visible
    /// panel, shoulder support up to the rail, and every collidable
    /// prop behind the guardrail back (9.8 m) by full footprint. The
    /// scene audit builds the stage once and measures real collider
    /// footprints against the sampled centreline polyline; nothing here
    /// needs PlayMode.
    /// </summary>
    public sealed class Q1DowntownStageContractTests
    {
        [Test]
        public void Q1SurfaceStandardConstants()
        {
            Assert.That(DowntownStage.RoadWidth, Is.EqualTo(14f).Within(0.001f),
                "drivable asphalt width");
            Assert.That(DowntownStage.ShoulderWidthMeters, Is.InRange(2f, 3f),
                "shoulder must stay inside the 2-3 m spec");
            Assert.That(DowntownStage.ShoulderWidthMeters,
                Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(DowntownStage.GuardrailFaceOffsetMeters,
                Is.EqualTo(9.5f).Within(0.001f),
                "guardrail inner face = half road (7) + shoulder (2.5)");
            Assert.That(DowntownStage.GuardrailFaceOffsetMeters,
                Is.EqualTo(DowntownStage.RoadWidth * 0.5f +
                           DowntownStage.ShoulderWidthMeters).Within(0.001f));
            Assert.That(DowntownStage.GuardrailOuterOffsetMeters,
                Is.EqualTo(DowntownStage.GuardrailFaceOffsetMeters +
                           DowntownStage.GuardrailThicknessMeters).Within(0.001f));
            Assert.That(DowntownStage.RoadCollisionWidthMeters * 0.5f,
                Is.GreaterThanOrEqualTo(DowntownStage.GuardrailFaceOffsetMeters),
                "road collider must support the shoulder up to the rail face");
        }

        [Test]
        public void PropLateralsKeepFullExtentBehindGuardrail()
        {
            var back = DowntownStage.GuardrailOuterOffsetMeters;
            // Centre lateral minus the prop's widest half-extent toward
            // the road must stay behind the guardrail back.
            Assert.That(DowntownStage.ReflectorPostLateralMeters - 0.115f,
                Is.GreaterThan(back), "reflector post cap");
            Assert.That(DowntownStage.CafeLateralMeters - 0.55f,
                Is.GreaterThan(back), "cafe table top");
            Assert.That(DowntownStage.CafeHedgeLateralMeters - 0.375f,
                Is.GreaterThan(back), "cafe planter hedge");
            Assert.That(DowntownStage.TreePlanterLateralMeters - 0.75f,
                Is.GreaterThan(back), "tree planter");
            Assert.That(DowntownStage.KioskLateralMeters - 1.25f,
                Is.GreaterThan(back), "kiosk awning edge");
            Assert.That(DowntownStage.LampLateralMeters - 0.32f,
                Is.GreaterThan(back), "lamp base");
            Assert.That(DowntownStage.CatenaryPoleLateralMeters - 0.3f,
                Is.GreaterThan(back), "catenary pole base");
            Assert.That(DowntownStage.ChevronLateralMeters - 0.06f,
                Is.GreaterThan(back), "chevron board face");
            Assert.That(DowntownStage.GatePylonLateralMeters - 0.4f,
                Is.GreaterThan(back), "checkpoint pylon cap");
            Assert.That(DowntownStage.GantryTowerLateralMeters - 0.475f,
                Is.GreaterThan(back), "gantry tower cap");
            Assert.That(DowntownStage.ParkedCarLateralMeters - 1.06f,
                Is.GreaterThan(back), "parked car mirror");
            Assert.That(DowntownStage.TramShelterLateralMeters - 1.0f,
                Is.GreaterThan(back), "tram shelter roof edge");
        }

        [Test]
        public void OverheadBannersClearCarAndCamera()
        {
            Assert.That(DowntownStage.CheckpointBannerBottomMeters,
                Is.GreaterThanOrEqualTo(5f),
                "checkpoint banner soffit must clear car + chase camera");
            Assert.That(DowntownStage.StartBannerBottomMeters,
                Is.GreaterThanOrEqualTo(5f),
                "start banner soffit must clear car + chase camera");
        }

        [Test]
        public void OppositeGuardrailsNeverCrossTheCorridor()
        {
            // The tightest non-neighbour centreline separation must fit
            // two full corridors (face to face) without overlap.
            var route = DowntownStage.SampleRoute();
            for (var i = 0; i < route.Length; i++)
            {
                for (var j = 0; j < route.Length; j++)
                {
                    var separation = Mathf.Min(
                        Mathf.Abs(i - j), route.Length - Mathf.Abs(i - j));
                    if (separation < 4) continue;
                    Assert.That(Vector3.Distance(route[i], route[j]),
                        Is.GreaterThan(
                            DowntownStage.GuardrailFaceOffsetMeters * 2f),
                        $"points {i} and {j}");
                }
            }
        }

        [Test]
        public void GuardrailIsContinuousWithExactFaceBothSides()
        {
            var parent = new GameObject("Q1 Downtown Guardrail Root");
            try
            {
                DowntownStage.Build(parent.transform);
                var route = DowntownStage.SampleRoute();
                var rails = CollidersNamed(parent, "Downtown Guardrail Collision");

                // One box per kept segment per side: 66 + 65. The single
                // trimmed segment is the inside of the tight SW corner,
                // where its neighbours meet at their mutual miter.
                Assert.That(DowntownStage.GuardrailColliderCount(), Is.EqualTo(131));
                Assert.That(rails.Count,
                    Is.EqualTo(DowntownStage.GuardrailColliderCount()),
                    "one guardrail run per kept segment per side, no gaps");

                foreach (var rail in rails)
                {
                    Assert.That(rail.size.x,
                        Is.EqualTo(DowntownStage.GuardrailThicknessMeters)
                            .Within(0.001f),
                        "collider thickness matches the visible panel");
                    Assert.That(rail.size.y,
                        Is.EqualTo(DowntownStage.GuardrailHeightMeters)
                            .Within(0.001f),
                        "collider height matches plinth + panel + top rail");
                    Assert.That(rail.transform.position.y - rail.size.y * 0.5f,
                        Is.EqualTo(0.20f).Within(0.001f),
                        "guardrail base sits on the shoulder surface");

                    // Every footprint corner stays at or behind the 9.5 m
                    // face (miter corners read up to ~9.84 m from the
                    // nearest centreline point); nothing dips inside the
                    // corridor on corners.
                    var nearest = NearestCornerClearance(rail, route);
                    Assert.That(nearest, Is.InRange(9.49f, 9.9f),
                        $"guardrail face corner at {nearest:0.00} m, " +
                        "expected ~9.5 m");
                }
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void ShoulderIsSupportedAndNoPropColliderIntrudes()
        {
            var parent = new GameObject("Q1 Downtown Corridor Root");
            try
            {
                DowntownStage.Build(parent.transform);
                var route = DowntownStage.SampleRoute();

                var roadSlabs = CollidersNamed(parent, "Downtown Road Collision");
                Assert.That(roadSlabs.Count, Is.EqualTo(DowntownStage.WaypointCount),
                    "one road collision slab per segment");
                foreach (var slab in roadSlabs)
                {
                    Assert.That(slab.size.x,
                        Is.EqualTo(DowntownStage.RoadCollisionWidthMeters)
                            .Within(0.001f),
                        "slab supports asphalt + shoulders to the rail back");
                    Assert.That(slab.transform.position.y + slab.size.y * 0.5f,
                        Is.EqualTo(0.20f).Within(0.001f),
                        "slab top flush with the asphalt surface");
                }

                // Every other collider is a solid prop behind the rail:
                // its whole footprint (nearest corner, sampled against
                // the centreline polyline) stays behind the rail back.
                var props = 0;
                foreach (var collider in
                         parent.GetComponentsInChildren<BoxCollider>())
                {
                    if (collider.name == "Downtown Guardrail Collision" ||
                        collider.name.StartsWith("Downtown Road Collision") ||
                        collider.name == "Downtown Ground Collision")
                        continue;
                    props++;
                    var nearest = NearestCornerClearance(collider, route);
                    Assert.That(nearest,
                        Is.GreaterThan(DowntownStage.GuardrailOuterOffsetMeters),
                        $"{collider.name} footprint corner at " +
                        $"{nearest:0.00} m, expected behind " +
                        $"{DowntownStage.GuardrailOuterOffsetMeters:0.0} m");
                }
                // Gate pylons/caps, gantry legs/caps, parked cars,
                // kiosks, hedges, planters and the tram shelter all
                // carry colliders; the audit must not be vacuous.
                Assert.That(props, Is.GreaterThan(60),
                    "expected exact-extent colliders on the solid props");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void GameplayConstantsPreserved()
        {
            // Q1 surface work must not retune the race shape.
            Assert.That(DowntownStage.WaypointCount, Is.EqualTo(66));
            Assert.That(DowntownStage.CheckpointGateIndices().Length, Is.EqualTo(11));
            Assert.That(DowntownStage.PracticalLightCount, Is.InRange(1, 8));
            Assert.That(DowntownStage.Definition.RoadWidthMeters,
                Is.EqualTo(14f).Within(0.001f));
            Assert.That(DowntownStage.RivalCount, Is.EqualTo(3));
        }

        private static List<BoxCollider> CollidersNamed(
            GameObject root, string name)
        {
            var found = new List<BoxCollider>();
            foreach (var collider in root.GetComponentsInChildren<BoxCollider>())
            {
                if (collider.name == name ||
                    collider.name.StartsWith(name + " "))
                    found.Add(collider);
            }
            return found;
        }

        /// <summary>
        /// Smallest XZ distance from any footprint corner of the
        /// collider to the centreline polyline (segments, not points).
        /// </summary>
        private static float NearestCornerClearance(
            BoxCollider collider, Vector3[] route)
        {
            var half = collider.size * 0.5f;
            var nearest = float.MaxValue;
            foreach (var sx in new[] { -1f, 1f })
            {
                foreach (var sz in new[] { -1f, 1f })
                {
                    var corner = collider.transform.TransformPoint(
                        new Vector3(sx * half.x, -half.y, sz * half.z));
                    nearest = Mathf.Min(nearest, DistanceToRoute(corner, route));
                }
            }
            return nearest;
        }

        private static float DistanceToRoute(Vector3 point, Vector3[] route)
        {
            var best = float.MaxValue;
            for (var i = 0; i < route.Length; i++)
            {
                var a = route[i];
                var b = route[(i + 1) % route.Length];
                var abx = b.x - a.x;
                var abz = b.z - a.z;
                var lengthSq = abx * abx + abz * abz;
                var t = lengthSq > 0f
                    ? Mathf.Clamp01(
                        ((point.x - a.x) * abx + (point.z - a.z) * abz) / lengthSq)
                    : 0f;
                var dx = point.x - (a.x + abx * t);
                var dz = point.z - (a.z + abz * t);
                best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
            }
            return best;
        }
    }
}
