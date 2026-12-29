using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Stages
{
    /// <summary>
    /// Q1-TRACK-001 contract for the Ring Road stage (NFS §2): 18 m
    /// drivable asphalt, 2.5 m non-collidable shoulder each side,
    /// guardrail inner face at |lateral| 11.5 with the collider exactly
    /// matching the visible barrier, and every prop behind the guardrail.
    /// Pure constant/route maths — no scene build, runs headless.
    /// </summary>
    public sealed class Q1RingRoadStageContractTests
    {
        [Test]
        public void DrivableWidthAndShoulderMatchQ1Standard()
        {
            Assert.That(RingRoadStage.RoadWidth, Is.EqualTo(18f).Within(.001f),
                "Ring Road drivable asphalt is 18 m (14-18 m Q1 band).");
            Assert.That(RingRoadStage.ShoulderWidth, Is.InRange(2f, 3f));
            Assert.That(RingRoadStage.ShoulderWidth, Is.EqualTo(2.5f).Within(.001f));
            Assert.That(RingRoadStage.GuardrailInnerLateral,
                Is.EqualTo(RingRoadStage.RoadWidth * .5f + RingRoadStage.ShoulderWidth)
                    .Within(.001f));
            Assert.That(RingRoadStage.GuardrailInnerLateral, Is.EqualTo(11.5f).Within(.001f),
                "Guardrail inner face must sit at |lateral| 11.5.");
        }

        [Test]
        public void GuardrailColliderFaceEqualsVisibleFace()
        {
            // Collider and visual concrete share center + thickness, so the
            // collider inner face is the visible inner face.
            Assert.That(
                RingRoadStage.GuardrailCenterLateral -
                    RingRoadStage.GuardrailThickness * .5f,
                Is.EqualTo(RingRoadStage.GuardrailInnerLateral).Within(.001f));
            Assert.That(
                RingRoadStage.GuardrailCenterLateral +
                    RingRoadStage.GuardrailThickness * .5f,
                Is.EqualTo(RingRoadStage.GuardrailOuterLateral).Within(.001f));
            Assert.That(RingRoadStage.GuardrailHeight,
                Is.EqualTo(RingRoadStage.GuardrailConcreteHeight +
                           RingRoadStage.GuardrailSteelHeight).Within(.001f),
                "Collider height covers concrete + steel with no invisible gap band.");
            // One collider per side per segment, matching each visual box.
            Assert.That(RingRoadStage.MaxGuardrailColliders,
                Is.EqualTo(RingRoadStage.WaypointCount * 2));
            Assert.That(RingRoadStage.MaxDeckColliders,
                Is.EqualTo(RingRoadStage.WaypointCount));
        }

        [Test]
        public void DeckSupportsShoulderUpToGuardrail()
        {
            // A car that uses the shoulder must not fall off the deck edge
            // before reaching the guardrail.
            Assert.That(RingRoadStage.DeckWidth * .5f,
                Is.GreaterThanOrEqualTo(RingRoadStage.GuardrailOuterLateral - .001f));
            Assert.That(RingRoadStage.DeckWidth,
                Is.EqualTo(RingRoadStage.GuardrailOuterLateral * 2f).Within(.001f));
        }

        [Test]
        public void AllPropsStandBehindGuardrail()
        {
            var outer = RingRoadStage.GuardrailOuterLateral;
            Assert.That(RingRoadStage.GantryPostLateral - .225f, Is.GreaterThan(outer),
                "Gantry posts behind guardrail.");
            Assert.That(RingRoadStage.StartPostLateral - .35f, Is.GreaterThan(outer),
                "Start/finish posts behind guardrail.");
            Assert.That(RingRoadStage.StreetLightLateral - .14f, Is.GreaterThan(outer),
                "Street-light masts behind guardrail.");
            Assert.That(RingRoadStage.ChevronLateral - 1.1f, Is.GreaterThan(outer),
                "Chevron boards behind guardrail.");
            Assert.That(RingRoadStage.RampCenterLateral - 3.25f, Is.GreaterThan(outer),
                "Visual ramp inner edge behind guardrail (no fake opening).");
        }

        [Test]
        public void SupportColumnsStayUnderDeck()
        {
            Assert.That(
                RingRoadStage.SupportColumnLateral +
                    RingRoadStage.SupportColumnWidth * .5f,
                Is.LessThan(RingRoadStage.RoadWidth * .5f),
                "Column outer edge must stay inside the drivable half-width " +
                "(under the deck, never in the racing surface).");
            Assert.That(RingRoadStage.SupportColumnLateral,
                Is.EqualTo(RingRoadStage.RoadWidth * .32f).Within(.001f),
                "Column placement unchanged from the authored stage.");
        }

        [Test]
        public void OverheadFurnitureClearsCarAndCamera()
        {
            Assert.That(RingRoadStage.GantrySignBottomHeight,
                Is.GreaterThanOrEqualTo(5f),
                "Lowest overhead panel bottom must clear car + chase camera.");
        }

        [Test]
        public void GameplayConstantsPreserved()
        {
            // Q1 surface work must not retune traffic/checkpoints/race shape.
            Assert.That(RingRoadStage.TrafficLaneLateral, Is.EqualTo(4.7f).Within(.001f));
            Assert.That(RingRoadStage.TrafficLaneLateral,
                Is.LessThan(RingRoadStage.RoadWidth * .5f - 2f),
                "Traffic lane well inside the drivable surface.");
            Assert.That(RingRoadStage.RecommendedCheckpointTriggerWidth,
                Is.EqualTo(17f).Within(.001f));
            Assert.That(RingRoadStage.RecommendedCheckpointTriggerWidth,
                Is.LessThan(RingRoadStage.RoadWidth));
            Assert.That(RingRoadStage.CheckpointCount, Is.EqualTo(12));
            Assert.That(RingRoadStage.RivalCount, Is.EqualTo(7));
            Assert.That(RingRoadStage.MaxBankDegrees, Is.EqualTo(7f).Within(.001f));
        }

        [Test]
        public void ContractValidatesWithQ1Corridor()
        {
            Assert.That(RingRoadStage.ValidateContract(out var reason), Is.True, reason);
        }

        [Test]
        public void TightestCornerRadiusAndBankAreBounded()
        {
            // Audit lock: tightest corner is ~30 m radius (waypoint ~89)
            // with bank capped at 7 degrees. Q1 does not reroute the stage;
            // this guards against the corner getting tighter unnoticed.
            var points = RingRoadStage.RoutePoints();
            var n = points.Length;
            var minRadius = float.MaxValue;
            for (var i = 0; i < n; i++)
            {
                var incoming = (points[i] - points[(i - 1 + n) % n]).normalized;
                var outgoing = (points[(i + 1) % n] - points[i]).normalized;
                var turn = Mathf.Abs(Vector3.SignedAngle(incoming, outgoing, Vector3.up));
                if (turn < .01f) continue;
                var segment = Vector3.Distance(points[i], points[(i + 1) % n]);
                minRadius = Mathf.Min(minRadius, segment / (turn * Mathf.Deg2Rad));
                Assert.That(Mathf.Abs(RingRoadStage.BankDegrees(points, i)),
                    Is.LessThanOrEqualTo(RingRoadStage.MaxBankDegrees + .001f));
            }
            Assert.That(minRadius, Is.GreaterThan(25f),
                $"tightest corner radius {minRadius:0.0} m");
        }

        [Test]
        public void RacingLineAndTrafficStayOffShoulder()
        {
            var points = RingRoadStage.RoutePoints();
            for (var i = 0; i < points.Length; i++)
                Assert.That(Mathf.Abs(RingRoadStage.RacingLineOffset(points, i)),
                    Is.LessThan(RingRoadStage.RoadWidth * .5f - 2f), $"offset {i}");
        }
    }
}
