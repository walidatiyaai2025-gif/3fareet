using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class AdvancedGraphicsPolicyTests
    {
        [Test]
        public void LowDisablesExpensivePassesButKeepsInstancingAndGrading()
        {
            var s = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Low);
            Assert.That(s.Instancing, Is.True);
            Assert.That(s.PlanarReflections, Is.False);
            Assert.That(s.Volumetrics, Is.False);
            Assert.That(s.Bloom, Is.False);
            Assert.That(s.ColorGrading, Is.True);
            Assert.That(s.PbrTextureSize, Is.LessThanOrEqualTo(256));
        }

        [Test]
        public void HighAndUltraEnableFullStack()
        {
            foreach (var tier in new[] { MobileRenderTier.High, MobileRenderTier.Ultra })
            {
                var s = AdvancedGraphicsPolicy.ForTier(tier);
                Assert.That(s.PlanarReflections, Is.True, tier.ToString());
                Assert.That(s.Bloom, Is.True, tier.ToString());
                Assert.That(s.Volumetrics, Is.True, tier.ToString());
                Assert.That(s.MaxInstancesPerBatch, Is.EqualTo(1023));
                Assert.That(s.Anisotropy, Is.GreaterThanOrEqualTo(8));
            }
        }

        [Test]
        public void BudgetsScaleMonotonicallyWithTier()
        {
            var low = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Low);
            var mid = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Mid);
            var high = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.High);
            var ultra = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Ultra);
            Assert.That(mid.ReflectionResolutionScale,
                Is.LessThan(high.ReflectionResolutionScale));
            Assert.That(high.ReflectionResolutionScale,
                Is.LessThan(ultra.ReflectionResolutionScale));
            Assert.That(low.InstanceCullMeters, Is.LessThan(mid.InstanceCullMeters));
            Assert.That(mid.MaxVolumetricCones, Is.LessThan(high.MaxVolumetricCones));
            Assert.That(high.BloomMips, Is.LessThan(ultra.BloomMips));
            Assert.That(mid.PbrTextureSize, Is.LessThanOrEqualTo(ultra.PbrTextureSize));
        }

        [Test]
        public void ReflectionSizeClampsAndLowIsZero()
        {
            var low = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Low);
            Assert.That(AdvancedGraphicsPolicy.ReflectionSize(2400, 1080, low),
                Is.EqualTo((0, 0)));
            var ultra = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.Ultra);
            var (w, h) = AdvancedGraphicsPolicy.ReflectionSize(2400, 1080, ultra);
            Assert.That(w, Is.LessThanOrEqualTo(1280));
            Assert.That(h, Is.LessThanOrEqualTo(720));
            Assert.That(w, Is.GreaterThan(0));
        }

        [Test]
        public void BatchCountRespects1023Cap()
        {
            var high = AdvancedGraphicsPolicy.ForTier(MobileRenderTier.High);
            Assert.That(AdvancedGraphicsPolicy.BatchCount(0, high), Is.EqualTo(0));
            Assert.That(AdvancedGraphicsPolicy.BatchCount(1023, high), Is.EqualTo(1));
            Assert.That(AdvancedGraphicsPolicy.BatchCount(1024, high), Is.EqualTo(2));
            Assert.That(AdvancedGraphicsPolicy.BatchCount(5000, high), Is.EqualTo(5));
        }

        [TestCase("cairo_night")]
        [TestCase("nile_corniche")]
        [TestCase("downtown")]
        [TestCase("giza")]
        [TestCase("ring_road")]
        public void EveryStageHasGrade(string stageId)
        {
            var g = AdvancedGraphicsPolicy.GradeForStage(stageId);
            Assert.That(g.StageId, Is.EqualTo(stageId));
            Assert.That(g.Exposure, Is.InRange(0.9f, 1.2f));
            Assert.That(g.BloomIntensity, Is.GreaterThan(0f));
        }

        [Test]
        public void UnknownStageFallsBackToCairoNight()
        {
            Assert.That(AdvancedGraphicsPolicy.GradeForStage("nope").StageId,
                Is.EqualTo("cairo_night"));
            Assert.That(AdvancedGraphicsPolicy.GradeForStage(null).StageId,
                Is.EqualTo("cairo_night"));
        }
    }
}
