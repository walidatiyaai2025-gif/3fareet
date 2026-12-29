using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    public sealed class VehicleVfxBudgetPolicyTests
    {
        [Test]
        public void BudgetGrowsWithTierAndStaysBounded()
        {
            var low = VehicleVfxBudgetPolicy.ForTier(VehicleVfxBudgetPolicy.TierLow, false);
            var mid = VehicleVfxBudgetPolicy.ForTier(VehicleVfxBudgetPolicy.TierMid, false);
            var high = VehicleVfxBudgetPolicy.ForTier(VehicleVfxBudgetPolicy.TierHigh, false);

            Assert.That(low.WorstCaseParticles, Is.LessThan(mid.WorstCaseParticles));
            Assert.That(mid.WorstCaseParticles, Is.LessThan(high.WorstCaseParticles));
            // AAA uplift: flames + wet spray + scrape sparks joined the budget
            // (documented in VehicleVfxBudgetPolicy); they are gated by nitro /
            // weather / contact so they never all peak together.
            Assert.That(high.WorstCaseParticles, Is.LessThanOrEqualTo(460));
            Assert.That(low.WetSprayParticles, Is.EqualTo(0));
            Assert.That(high.NitroFlameParticles, Is.GreaterThan(low.NitroFlameParticles));
            Assert.That(low.SkidMaxSegments, Is.LessThan(high.SkidMaxSegments));
        }

        [Test]
        public void ReducedMotionShrinksEveryTier()
        {
            foreach (var tier in new[] { 0, 1, 2 })
            {
                var normal = VehicleVfxBudgetPolicy.ForTier(tier, false);
                var reduced = VehicleVfxBudgetPolicy.ForTier(tier, true);
                Assert.That(reduced.WorstCaseParticles, Is.LessThan(normal.WorstCaseParticles));
                Assert.That(reduced.SkidLifetimeSeconds, Is.LessThan(normal.SkidLifetimeSeconds));
            }
        }

        [Test]
        public void ContractValidates()
        {
            Assert.DoesNotThrow(() => VehicleVfxBudgetPolicy.ValidateContract());
        }

        [Test]
        public void TierResolutionPrefersOverrideThenMemory()
        {
            Assert.That(VehicleVfxBudgetPolicy.TierFromOverride("low", 2), Is.EqualTo(0));
            Assert.That(VehicleVfxBudgetPolicy.TierFromOverride("HIGH", 0), Is.EqualTo(2));
            Assert.That(VehicleVfxBudgetPolicy.TierFromOverride("", 1), Is.EqualTo(1));
            Assert.That(VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(2048), Is.EqualTo(0));
            Assert.That(VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(6144), Is.EqualTo(1));
            Assert.That(VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(12288), Is.EqualTo(2));
            Assert.That(VehicleVfxBudgetPolicy.TierFromSystemMemoryMb(0), Is.EqualTo(1));
        }

        [Test]
        public void SmokeRequiresDriftGroundAndSpeed()
        {
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(true, true, 80f), Is.True);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(false, true, 80f), Is.False);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(true, false, 80f), Is.False);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(true, true, 10f), Is.False);
        }

        [Test]
        public void SmokeRateScalesWithIntensityWithinBudget()
        {
            var budget = VehicleVfxBudgetPolicy.ForTier(1, false);
            var gentle = VehicleVfxBudgetPolicy.SmokeRate(budget, 0f);
            var hard = VehicleVfxBudgetPolicy.SmokeRate(budget, 1f);
            Assert.That(gentle, Is.GreaterThan(0f));
            Assert.That(hard, Is.EqualTo(budget.SmokeRatePerSecond).Within(0.001f));
            Assert.That(VehicleVfxBudgetPolicy.SmokeRate(budget, float.NaN),
                Is.EqualTo(gentle).Within(0.001f));
        }

        [Test]
        public void ImpactBurstScalesWithSpeedAndRejectsSoftTouches()
        {
            Assert.That(VehicleVfxBudgetPolicy.ImpactBurstCount(40, 3f), Is.EqualTo(0));
            Assert.That(VehicleVfxBudgetPolicy.ImpactBurstCount(40, float.NaN), Is.EqualTo(0));
            var medium = VehicleVfxBudgetPolicy.ImpactBurstCount(40, 18f);
            var hard = VehicleVfxBudgetPolicy.ImpactBurstCount(40, 40f);
            Assert.That(medium, Is.GreaterThan(0));
            Assert.That(hard, Is.EqualTo(40));
            Assert.That(medium, Is.LessThan(hard));
        }

        [Test]
        public void SkidAlphaHoldsThenFadesToZero()
        {
            Assert.That(VehicleVfxBudgetPolicy.SkidAlpha(0f, 10f, .5f), Is.EqualTo(.5f));
            Assert.That(VehicleVfxBudgetPolicy.SkidAlpha(5f, 10f, .5f), Is.EqualTo(.5f));
            Assert.That(VehicleVfxBudgetPolicy.SkidAlpha(7.5f, 10f, .5f),
                Is.EqualTo(.25f).Within(0.001f));
            Assert.That(VehicleVfxBudgetPolicy.SkidAlpha(10f, 10f, .5f), Is.EqualTo(0f));
            Assert.That(VehicleVfxBudgetPolicy.SkidAlpha(1f, 0f, .5f), Is.EqualTo(0f));
        }
    }
}
