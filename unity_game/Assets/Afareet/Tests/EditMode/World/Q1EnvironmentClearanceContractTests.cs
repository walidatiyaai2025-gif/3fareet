using System.IO;
using Afareet.World.Environment;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Gate Q1 environment clearance contract (NFS brief §0/§1/§2):
    /// drivable half-width 7 m, shoulder to the guardrail inner face at
    /// 9.5 m, and every street clutter prop fully behind the guardrail
    /// by its roadward extent, not just its centre. Also pins the
    /// removal of wood track furniture from the street builders.
    /// </summary>
    public sealed class Q1EnvironmentClearanceContractTests
    {
        [Test]
        public void Q1TrackStandardNumbers()
        {
            Assert.That(EnvironmentDetailPolicy.DrivableHalfWidth,
                Is.EqualTo(7f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.GuardrailInnerFaceOffset,
                Is.EqualTo(9.5f).Within(0.001f));
            // Shoulder (drivable edge to guardrail) inside the §2 2-3 m band.
            var shoulder = EnvironmentDetailPolicy.GuardrailInnerFaceOffset -
                           EnvironmentDetailPolicy.DrivableHalfWidth;
            Assert.That(shoulder, Is.InRange(2f, 3f));
            // Centre clearance for standard clutter covers guardrail face
            // plus the half-extent allowance (9.5 + 0.7 = 10.2), so the
            // prop's nearest point still clears the guardrail line.
            Assert.That(EnvironmentDetailPolicy.MaxStandardClutterHalfExtent,
                Is.EqualTo(0.7f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.MinRouteClearance,
                Is.EqualTo(10.2f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.MinRouteClearance,
                Is.EqualTo(EnvironmentDetailPolicy.GuardrailInnerFaceOffset +
                           EnvironmentDetailPolicy.MaxStandardClutterHalfExtent)
                    .Within(0.001f));
        }

        [Test]
        public void RequiredCentreClearanceAccountsForHalfExtent()
        {
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(0f),
                Is.EqualTo(9.5f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(0.31f),
                Is.EqualTo(9.81f).Within(0.001f), "Jersey barrier base");
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(0.7f),
                Is.EqualTo(EnvironmentDetailPolicy.MinRouteClearance).Within(0.001f));
            // Large-extent props need more than the blanket minimum: a
            // centre-only 10.2 m check would let the kiosk awning (2.35 m
            // roadward extent) hang in front of the guardrail.
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(
                    EnvironmentDetailPolicy.KioskHalfExtent),
                Is.EqualTo(11.85f).Within(0.001f));
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(
                    EnvironmentDetailPolicy.KioskHalfExtent),
                Is.GreaterThan(EnvironmentDetailPolicy.MinRouteClearance));
            // Negative extents are clamped, never shrink the clearance.
            Assert.That(EnvironmentDetailPolicy.RequiredCentreClearance(-1f),
                Is.EqualTo(9.5f).Within(0.001f));
        }

        [Test]
        public void BehindGuardrailRejectsPreQ1Placements()
        {
            // Boundary: exactly guardrail + extent passes, inside fails.
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(10.2f, 0.7f),
                Is.True);
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(10.19f, 0.7f),
                Is.False);
            // Pre-Q1 placements that put prop extent on the shoulder /
            // in front of the guardrail must stay rejected.
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(9.5f, 0.30f),
                Is.False, "old lamp post centre on the guardrail line");
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(8.9f, 0.31f),
                Is.False, "old Jersey barrier on the shoulder");
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(8.75f, 0.21f),
                Is.False, "old cone line on the shoulder");
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(9.7f, 0.48f),
                Is.False, "old planter hedge in front of the guardrail");
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(10.4f, 0.93f),
                Is.False, "old bus-stop roof edge in front of the guardrail");
            Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(11.1f, 2.35f),
                Is.False, "old kiosk awning in front of the guardrail");
        }

        [Test]
        public void EveryStreetPropPlacementIsFullyBehindGuardrail()
        {
            var placements = new[]
            {
                (EnvironmentDetailPolicy.LampPostOffset,
                    EnvironmentDetailPolicy.LampPostHalfExtent, "lamp"),
                (EnvironmentDetailPolicy.LampPostElevatedOffset,
                    EnvironmentDetailPolicy.LampPostHalfExtent, "lamp elevated"),
                (EnvironmentDetailPolicy.BarrierOffset,
                    EnvironmentDetailPolicy.BarrierHalfExtent, "barrier"),
                (EnvironmentDetailPolicy.ConeOffset,
                    EnvironmentDetailPolicy.ConeHalfExtent, "cone"),
                (EnvironmentDetailPolicy.BusStopOffset,
                    EnvironmentDetailPolicy.BusStopHalfExtent, "bus stop"),
                (EnvironmentDetailPolicy.BusStopElevatedOffset,
                    EnvironmentDetailPolicy.BusStopHalfExtent, "bus stop elevated"),
                (EnvironmentDetailPolicy.KioskOffset,
                    EnvironmentDetailPolicy.KioskHalfExtent, "kiosk"),
                (EnvironmentDetailPolicy.BillboardOffset,
                    EnvironmentDetailPolicy.BillboardHalfExtent, "billboard"),
                (EnvironmentDetailPolicy.BillboardElevatedOffset,
                    EnvironmentDetailPolicy.BillboardHalfExtent, "billboard elevated"),
                (EnvironmentDetailPolicy.ClutterOffset,
                    EnvironmentDetailPolicy.ClutterHalfExtent, "clutter"),
                (EnvironmentDetailPolicy.ParkedBikeOffset,
                    EnvironmentDetailPolicy.ParkedBikeHalfExtent, "parked bike"),
                (EnvironmentDetailPolicy.PalmOffset,
                    EnvironmentDetailPolicy.PalmHalfExtent, "palm"),
                (EnvironmentDetailPolicy.StreetTreeOffset,
                    EnvironmentDetailPolicy.StreetTreeHalfExtent, "street tree"),
                (EnvironmentDetailPolicy.PlanterOffset,
                    EnvironmentDetailPolicy.PlanterHalfExtent, "planter")
            };
            foreach (var (offset, halfExtent, name) in placements)
            {
                Assert.That(EnvironmentDetailPolicy.IsFullyBehindGuardrail(
                        offset, halfExtent), Is.True,
                    $"{name}: centre {offset} m, half-extent {halfExtent} m, " +
                    $"nearest point {offset - halfExtent} m must be >= 9.5 m");
                Assert.That(offset, Is.GreaterThanOrEqualTo(
                    EnvironmentDetailPolicy.RequiredCentreClearance(halfExtent) - 0.001f),
                    name);
            }
        }

        [Test]
        public void PolicyContractValidatesQ1Placements()
        {
            Assert.DoesNotThrow(EnvironmentDetailPolicy.ValidateContract);
        }

        [Test]
        public void StreetBuildersUseNoWoodTrackFurniture()
        {
            // Q1/§2: wood/rustic track furniture is replaced by concrete,
            // dark metal and neon. The palette material itself belongs to
            // another module; the street builders must not consume it.
            var path = Path.Combine(Application.dataPath,
                "Afareet/Scripts/World/Environment/EnvironmentStreetBuilders.cs");
            Assert.That(File.Exists(path), Is.True, path);
            var source = File.ReadAllText(path);
            Assert.That(source.Contains("CrateWood"), Is.False,
                "EnvironmentStreetBuilders must not place wood furniture.");
            // Placement offsets come from the pinned policy constants,
            // not ad-hoc literals that could drift back onto the shoulder.
            foreach (var constant in new[]
                     {
                         "LampPostOffset", "BarrierOffset", "ConeOffset",
                         "BusStopOffset", "KioskOffset", "BillboardOffset",
                         "ClutterOffset", "ParkedBikeOffset", "PalmOffset",
                         "StreetTreeOffset", "PlanterOffset",
                         "RequiredCentreClearance"
                     })
                Assert.That(source.Contains(constant), Is.True,
                    $"Street builders must use EnvironmentDetailPolicy.{constant}.");
        }
    }
}
