using Afareet.World;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Q1-TRACK-001 hero-track geometry contract: 14 m drivable asphalt,
    /// 2.5 m non-collidable shoulder/rumble each side, guardrail inner face
    /// at |lateral| = 9.5 m, and every collidable prop the builder places
    /// behind that face. Constants are pinned so a future dressing pass
    /// cannot silently narrow the corridor again.
    /// </summary>
    public sealed class Q1CairoTrackBuilderContractTests
    {
        [Test]
        public void HeroRoadIsFourteenMetresWide()
        {
            Assert.That(CairoTrackBuilder.RoadWidth, Is.EqualTo(14f).Within(.001f));
            Assert.That(CairoTrackBuilder.RoadHalfWidth, Is.EqualTo(7f).Within(.001f));
        }

        [Test]
        public void ShoulderRunsFromRoadEdgeToGuardrailFace()
        {
            Assert.That(CairoTrackBuilder.ShoulderWidth, Is.EqualTo(2.5f).Within(.001f));
            Assert.That(CairoTrackBuilder.ShoulderCenterLateral - CairoTrackBuilder.ShoulderWidth * .5f,
                Is.EqualTo(CairoTrackBuilder.RoadHalfWidth).Within(.001f),
                "Shoulder strip must start exactly at the asphalt edge.");
            Assert.That(CairoTrackBuilder.ShoulderCenterLateral + CairoTrackBuilder.ShoulderWidth * .5f,
                Is.EqualTo(CairoTrackBuilder.GuardrailInnerLateral).Within(.001f),
                "Shoulder strip must end exactly at the guardrail face.");
        }

        [Test]
        public void GuardrailInnerFaceSitsAtNinePointFiveMetres()
        {
            Assert.That(CairoTrackBuilder.GuardrailInnerLateral, Is.EqualTo(9.5f).Within(.001f));
            Assert.That(CairoTrackBuilder.GuardrailCenterLateral - CairoTrackBuilder.GuardrailThickness * .5f,
                Is.EqualTo(CairoTrackBuilder.GuardrailInnerLateral).Within(.001f),
                "Guardrail collider/body inner face must be flush at 9.5 m, never inside the corridor.");
            Assert.That(CairoTrackBuilder.GuardrailOuterLateral,
                Is.GreaterThan(CairoTrackBuilder.GuardrailInnerLateral));
        }

        [Test]
        public void NeonEdgeAndRumbleStayInsideTheShoulder()
        {
            var neonInner = CairoTrackBuilder.NeonEdgeCenterLateral - CairoTrackBuilder.NeonEdgeStripWidth * .5f;
            var neonOuter = CairoTrackBuilder.NeonEdgeCenterLateral + CairoTrackBuilder.NeonEdgeStripWidth * .5f;
            Assert.That(neonInner, Is.GreaterThanOrEqualTo(CairoTrackBuilder.RoadHalfWidth),
                "Neon edge line must not paint over the drivable asphalt.");
            Assert.That(neonOuter, Is.LessThan(CairoTrackBuilder.GuardrailInnerLateral));

            var rumbleInner = CairoTrackBuilder.RumbleStripCenterLateral - CairoTrackBuilder.RumbleStripWidth * .5f;
            var rumbleOuter = CairoTrackBuilder.RumbleStripCenterLateral + CairoTrackBuilder.RumbleStripWidth * .5f;
            Assert.That(rumbleInner, Is.GreaterThan(CairoTrackBuilder.RoadHalfWidth));
            Assert.That(rumbleOuter, Is.LessThan(CairoTrackBuilder.GuardrailInnerLateral),
                "Rumble band must finish before the guardrail face.");
        }

        [Test]
        public void CollidablePropsStandBehindTheGuardrail()
        {
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(
                CairoTrackBuilder.LightTotemLateral, CairoTrackBuilder.LightTotemHalfExtent), Is.True,
                "Light totem base must clear the guardrail outer face.");
            Assert.That(CairoTrackBuilder.LightTotemLateral - CairoTrackBuilder.LightTotemHalfExtent,
                Is.GreaterThan(CairoTrackBuilder.GuardrailOuterLateral));

            Assert.That(CairoTrackBuilder.IsBehindGuardrail(
                CairoTrackBuilder.FinishGatePostLateral, CairoTrackBuilder.FinishGatePostWidth * .5f), Is.True,
                "Finish gate posts must not stand in the shoulder.");

            // Buildings are rotated arbitrarily, so the worst case is the
            // half-diagonal of the widest footprint.
            var buildingHalfDiagonal = CairoTrackBuilder.BuildingMaxWidth * Mathf.Sqrt(2f) * .5f;
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(
                CairoTrackBuilder.BuildingLateralRight, buildingHalfDiagonal), Is.True);
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(
                CairoTrackBuilder.BuildingLateralLeft, buildingHalfDiagonal), Is.True);
        }

        [Test]
        public void CorridorPolicyRejectsClutterInsideTheGuardrail()
        {
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(7.84f, .28f), Is.False,
                "The pre-Q1 rail position (RoadWidth * .56) must stay rejected.");
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(8f, .35f), Is.False,
                "The pre-Q1 finish post position must stay rejected.");
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(0f, .1f), Is.False);
            Assert.That(CairoTrackBuilder.IsBehindGuardrail(-CairoTrackBuilder.GuardrailCenterLateral,
                CairoTrackBuilder.GuardrailThickness * .5f), Is.True,
                "The guardrail itself is the boundary on both sides.");
        }

        [Test]
        public void MiterExtensionClosesJoinsAtGuardrailOffset()
        {
            var straight = CairoTrackBuilder.MiterExtension(
                Vector3.forward, Vector3.forward, CairoTrackBuilder.GuardrailInnerLateral);
            Assert.That(straight, Is.EqualTo(0f).Within(.001f),
                "Straight joins butt exactly with no overlap gap.");

            var turn = Quaternion.Euler(0f, 30f, 0f) * Vector3.forward;
            var roadExtension = CairoTrackBuilder.MiterExtension(
                Vector3.forward, turn, CairoTrackBuilder.RoadHalfWidth);
            var guardrailExtension = CairoTrackBuilder.MiterExtension(
                Vector3.forward, turn, CairoTrackBuilder.GuardrailInnerLateral);
            Assert.That(guardrailExtension, Is.GreaterThan(roadExtension),
                "Outer corridor strips need a larger miter allowance than the road edge.");
            Assert.That(guardrailExtension,
                Is.EqualTo(CairoTrackBuilder.GuardrailInnerLateral * Mathf.Tan(15f * Mathf.Deg2Rad)).Within(.01f));
        }
    }
}
