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
        public void StageProfilesPinReflectionPlaneAndWetness()
        {
            var corniche = StageGraphicsProfiles.ForStage("nile_corniche");
            Assert.That(corniche.ReflectionPlaneY,
                Is.EqualTo(StageGraphicsProfiles.NileWaterY));
            Assert.That(corniche.RoadWetness, Is.GreaterThan(0.5f));
            Assert.That(corniche.WetRoadSurface, Is.True);

            var downtown = StageGraphicsProfiles.ForStage("downtown");
            Assert.That(downtown.ReflectionPlaneY, Is.EqualTo(0f));
            Assert.That(downtown.WetRoadSurface, Is.True);

            var ring = StageGraphicsProfiles.ForStage("ring_road");
            Assert.That(ring.RoadWetness, Is.EqualTo(1f));
            Assert.That(ring.WetRoadSurface, Is.True);

            var giza = StageGraphicsProfiles.ForStage("giza");
            Assert.That(giza.RoadWetness, Is.EqualTo(0f));
            Assert.That(giza.WetRoadSurface, Is.False);

            var unknown = StageGraphicsProfiles.ForStage("nope");
            Assert.That(unknown.StageId, Is.EqualTo("cairo_night"));
            Assert.That(StageGraphicsProfiles.ForStage(null).StageId,
                Is.EqualTo("cairo_night"));
        }

        [Test]
        public void InstancingGateKeepsLowAndUnsupportedOnFallbackMeshes()
        {
            Assert.That(StageGraphicsProfiles.UseInstancing(
                MobileRenderTier.Low, supportsInstancing: true), Is.False);
            Assert.That(StageGraphicsProfiles.UseInstancing(
                MobileRenderTier.High, supportsInstancing: false), Is.False);
            foreach (var tier in new[]
                     { MobileRenderTier.Mid, MobileRenderTier.High, MobileRenderTier.Ultra })
                Assert.That(StageGraphicsProfiles.UseInstancing(
                    tier, supportsInstancing: true), Is.True, tier.ToString());
        }

        [Test]
        public void PostMergeScalesAcesLutAndBloomByTier()
        {
            var low = StageGraphicsProfiles.PostMergeFor(
                MobileRenderTier.Low, "cairo_night");
            Assert.That(low.BloomIntensityScale, Is.EqualTo(0f));
            Assert.That(low.AcesAmount, Is.InRange(0.01f, 0.99f));
            Assert.That(low.LutAmount, Is.InRange(0.01f, 0.99f));
            Assert.That(low.FilmGrain, Is.EqualTo(0f));

            var high = StageGraphicsProfiles.PostMergeFor(
                MobileRenderTier.High, "cairo_night");
            Assert.That(high.AcesAmount, Is.EqualTo(1f));
            Assert.That(high.LutAmount, Is.EqualTo(1f));
            // Normalised against the High/cairo baseline: owner bloom
            // intensity survives roughly intact.
            Assert.That(high.BloomIntensityScale, Is.InRange(0.9f, 1.1f));
            Assert.That(high.BloomThresholdOffset, Is.EqualTo(0f).Within(0.001f));

            var mid = StageGraphicsProfiles.PostMergeFor(
                MobileRenderTier.Mid, "ring_road");
            Assert.That(mid.BloomIntensityScale, Is.InRange(0.35f, 1.25f));
            Assert.That(mid.BloomThresholdOffset, Is.GreaterThan(0f));

            foreach (var stage in new[]
                     { "cairo_night", "nile_corniche", "downtown", "giza", "ring_road" })
            {
                var merge = StageGraphicsProfiles.PostMergeFor(
                    MobileRenderTier.Ultra, stage);
                Assert.That(merge.BloomIntensityScale,
                    Is.InRange(0.35f, 1.25f), stage);
                Assert.That(merge.AcesAmount, Is.EqualTo(1f), stage);
            }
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
