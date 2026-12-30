using Afareet.Rendering;
using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class GradePerfNightGradeTests
    {
        [Test]
        public void ContractHoldsForAllStagesAndTiers() =>
            Assert.DoesNotThrow(NightGradePolicy.ValidateContract);

        [Test]
        public void EveryStageGradeIsReadableNotDarkNotWashed()
        {
            foreach (var id in NightGradePolicy.StageIds)
            {
                var grade = NightGradePolicy.GradeForStage(id);
                Assert.That(grade.Exposure,
                    Is.InRange(NightGradePolicy.MinExposure, NightGradePolicy.MaxExposure), id);
                Assert.That(grade.Saturation,
                    Is.InRange(NightGradePolicy.MinSaturation, NightGradePolicy.MaxSaturation), id);
                Assert.That(grade.VignetteIntensity,
                    Is.LessThanOrEqualTo(NightGradePolicy.MaxVignette), id);
                // Teal shadows, warm highlights (concept palette direction).
                Assert.That(grade.ShadowB, Is.GreaterThan(grade.ShadowG), id);
                Assert.That(grade.ShadowG, Is.GreaterThanOrEqualTo(grade.ShadowR), id);
            }
        }

        [Test]
        public void UnknownStageFallsBackToCairoNight()
        {
            Assert.That(NightGradePolicy.GradeForStage("nope").StageId,
                Is.EqualTo(NightGradePolicy.CairoNightId));
            Assert.That(NightGradePolicy.GradeForStage(null).StageId,
                Is.EqualTo(NightGradePolicy.CairoNightId));
            Assert.That(NightGradePolicy.GradeForStage(" GIZA ").StageId,
                Is.EqualTo(NightGradePolicy.GizaId));
        }

        [Test]
        public void GizaGetsMostExposureDowntownLeast()
        {
            var giza = NightGradePolicy.GradeForStage(NightGradePolicy.GizaId);
            var downtown = NightGradePolicy.GradeForStage(NightGradePolicy.DowntownId);
            Assert.That(giza.Exposure, Is.GreaterThan(downtown.Exposure));
            Assert.That(giza.ShadowLift, Is.GreaterThan(downtown.ShadowLift));
            Assert.That(downtown.Saturation, Is.GreaterThan(giza.Saturation));
        }

        [Test]
        public void AcesShoulderLeavesMidtonesAlone()
        {
            // Full ACES lifts 0.5 to 0.616 (washed); shoulder must not.
            Assert.That(NightGradePolicy.AcesFilm(0.5f), Is.EqualTo(0.616f).Within(0.01f));
            Assert.That(NightGradePolicy.AcesShoulder(0.5f, 0.8f, 1.25f, 0.55f),
                Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(NightGradePolicy.AcesShoulder(0.18f, 0.8f, 1.25f, 0.55f),
                Is.EqualTo(0.18f).Within(0.001f));
            // White stays white; HDR emissive compresses instead of clipping flat.
            Assert.That(NightGradePolicy.AcesShoulder(1f, 0.8f, 1.25f, 0.55f),
                Is.EqualTo(1f).Within(0.01f));
            var emissive = NightGradePolicy.AcesShoulder(3.8f, 0.8f, 1.25f, 0.55f);
            Assert.That(emissive, Is.InRange(1.2f, 2.2f));
        }

        [Test]
        public void GradeRgbOpensShadowsWithoutGreyingBlacks()
        {
            var foldIn = NightGradePolicy.FoldInFor(
                MobileRenderTier.High, NightGradePolicy.CairoNightId, false, true);
            NightGradePolicy.GradeRgb(foldIn, 0f, 0f, 0f,
                out var br, out var bg, out var bb);
            // Teal floor, deep but not a black slab, not grey wash.
            Assert.That(bb, Is.GreaterThan(bg));
            Assert.That(bg, Is.GreaterThan(br));
            Assert.That(bb, Is.InRange(0.02f, 0.09f));

            NightGradePolicy.GradeRgb(foldIn, 0.05f, 0.05f, 0.05f,
                out var sr, out var sg, out var sb);
            Assert.That(sb, Is.GreaterThan(0.05f), "shadow detail must lift");
            Assert.That(sb, Is.LessThan(0.16f), "shadow must not wash");
            Assert.That(sr, Is.LessThan(sg));
        }

        [Test]
        public void GradeRgbKeepsMidtonesAndSaturatesNeon()
        {
            var foldIn = NightGradePolicy.FoldInFor(
                MobileRenderTier.High, NightGradePolicy.CairoNightId, false, true);
            NightGradePolicy.GradeRgb(foldIn, 0.5f, 0.5f, 0.5f,
                out var mr, out var mg, out var mb);
            foreach (var c in new[] { mr, mg, mb })
                Assert.That(c, Is.InRange(0.48f, 0.68f));

            // Cyan neon probe gets more saturated, orange probe stays warm.
            NightGradePolicy.GradeRgb(foldIn, 0.1f, 0.3f, 0.35f,
                out var cr, out var cg, out var cb);
            Assert.That(cb - cr, Is.GreaterThan(0.25f));
            NightGradePolicy.GradeRgb(foldIn, 0.8f, 0.45f, 0.1f,
                out var orr, out var og, out var ob);
            Assert.That(orr, Is.GreaterThan(og));
            Assert.That(og, Is.GreaterThan(ob));
            Assert.That(orr, Is.LessThanOrEqualTo(1.05f), "highlight must roll off");
        }

        [Test]
        public void GrainIsTierGatedAndUserControllable()
        {
            Assert.That(NightGradePolicy.FoldInFor(
                MobileRenderTier.Low, "cairo_night", false, true).Grain, Is.EqualTo(0f));
            Assert.That(NightGradePolicy.FoldInFor(
                MobileRenderTier.High, "cairo_night", false, true).Grain,
                Is.InRange(0.005f, NightGradePolicy.MaxGrain));
            foreach (var tier in new[]
                     { MobileRenderTier.Low, MobileRenderTier.Mid,
                       MobileRenderTier.High, MobileRenderTier.Ultra })
            {
                Assert.That(NightGradePolicy.FoldInFor(tier, "cairo_night", true, true).Grain,
                    Is.EqualTo(0f), tier + " reduced-motion");
                Assert.That(NightGradePolicy.FoldInFor(tier, "cairo_night", false, false).Grain,
                    Is.EqualTo(0f), tier + " user off");
                // Grade identity survives every tier, including Low.
                var foldIn = NightGradePolicy.FoldInFor(tier, "cairo_night", false, true);
                Assert.That(foldIn.CompositeAlwaysOn, Is.True, tier.ToString());
                Assert.That(foldIn.AcesAmount, Is.LessThan(1f), tier.ToString());
                Assert.That(foldIn.LutAmount, Is.InRange(0.4f, 0.9f), tier.ToString());
            }
        }
    }
}
