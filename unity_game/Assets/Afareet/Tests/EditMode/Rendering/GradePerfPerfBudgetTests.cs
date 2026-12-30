using Afareet.Rendering;
using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class GradePerfPerfBudgetTests
    {
        [Test]
        public void ContractHolds() =>
            Assert.DoesNotThrow(PerfBudgetPolicy.ValidateContract);

        [Test]
        public void LowIsSinglePassButKeepsGrade()
        {
            var low = PerfBudgetPolicy.ForTier(MobileRenderTier.Low);
            Assert.That(low.FullScreenPasses, Is.EqualTo(1));
            Assert.That(low.Bloom, Is.False);
            Assert.That(low.PlanarReflections, Is.False);
            Assert.That(low.Volumetrics, Is.False);
            Assert.That(low.RainMaxParticles, Is.EqualTo(0));
            Assert.That(low.CompositeGradeAlwaysOn, Is.True);
            Assert.That(low.DefaultTargetFps, Is.EqualTo(30));
            Assert.That(low.UnderglowCars, Is.EqualTo(1));
        }

        [Test]
        public void TierTableMatchesDesignTargets()
        {
            var mid = PerfBudgetPolicy.ForTier(MobileRenderTier.Mid);
            Assert.That(mid.ReflectionResolutionScale, Is.EqualTo(0.35f));
            Assert.That(mid.ReflectionUpdateEveryNFrames, Is.EqualTo(2));
            Assert.That(mid.BloomDivisor, Is.EqualTo(4));
            Assert.That(mid.MaxVolumetricCones, Is.EqualTo(12));
            Assert.That(mid.RainMaxParticles, Is.EqualTo(450));

            var high = PerfBudgetPolicy.ForTier(MobileRenderTier.High);
            Assert.That(high.ReflectionResolutionScale, Is.EqualTo(0.50f));
            Assert.That(high.BloomDivisor, Is.EqualTo(2));
            Assert.That(high.BloomMips, Is.EqualTo(3));
            Assert.That(high.MaxVolumetricCones, Is.EqualTo(24));
            Assert.That(high.MaxInstancesPerBatch, Is.EqualTo(1023));
            Assert.That(high.DefaultTargetFps, Is.EqualTo(60));

            var ultra = PerfBudgetPolicy.ForTier(MobileRenderTier.Ultra);
            // Ultra widens bloom instead of adding passes past the cap.
            Assert.That(ultra.FullScreenPasses,
                Is.EqualTo(high.FullScreenPasses));
            Assert.That(ultra.BloomBlurStepScale,
                Is.GreaterThan(high.BloomBlurStepScale));
            Assert.That(ultra.RainMaxParticles, Is.EqualTo(1200));
            Assert.That(ultra.UnderglowCars, Is.EqualTo(8));
        }

        [Test]
        public void BudgetsGrowMonotonically()
        {
            var tiers = new[]
            {
                MobileRenderTier.Low, MobileRenderTier.Mid,
                MobileRenderTier.High, MobileRenderTier.Ultra
            };
            for (var i = 1; i < tiers.Length; i++)
            {
                var a = PerfBudgetPolicy.ForTier(tiers[i - 1]);
                var b = PerfBudgetPolicy.ForTier(tiers[i]);
                Assert.That(b.RelativeCostIndex, Is.GreaterThan(a.RelativeCostIndex));
                Assert.That(b.FullScreenPasses,
                    Is.LessThanOrEqualTo(PerfBudgetPolicy.MaxFullScreenPasses));
                Assert.That(b.MaxInstancesPerBatch,
                    Is.LessThanOrEqualTo(PerfBudgetPolicy.MaxInstancesHardCap));
            }
        }

        [Test]
        public void ReflectionSizeRespectsScaleAndCap()
        {
            var high = PerfBudgetPolicy.ForTier(MobileRenderTier.High);
            var (w, h) = PerfBudgetPolicy.ReflectionSize(high, 2400, 1080);
            Assert.That(w, Is.LessThanOrEqualTo(960));
            Assert.That(h, Is.LessThanOrEqualTo(540));
            var low = PerfBudgetPolicy.ForTier(MobileRenderTier.Low);
            Assert.That(PerfBudgetPolicy.ReflectionSize(low, 2400, 1080),
                Is.EqualTo((0, 0)));
        }

        [Test]
        public void PlayerFpsChoiceWins()
        {
            var high = PerfBudgetPolicy.ForTier(MobileRenderTier.High);
            Assert.That(PerfBudgetPolicy.ResolveTargetFps(high, 30), Is.EqualTo(30));
            Assert.That(PerfBudgetPolicy.ResolveTargetFps(high, 60), Is.EqualTo(60));
            Assert.That(PerfBudgetPolicy.ResolveTargetFps(high, 0), Is.EqualTo(60));
            var low = PerfBudgetPolicy.ForTier(MobileRenderTier.Low);
            Assert.That(PerfBudgetPolicy.ResolveTargetFps(low, 60), Is.EqualTo(60));
            Assert.That(PerfBudgetPolicy.ResolveTargetFps(low, 0), Is.EqualTo(30));
        }
    }
}
