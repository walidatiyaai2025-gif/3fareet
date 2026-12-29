using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    /// <summary>
    /// Q4-GRAPHICS-001: pooled/budgeted smoke, sparks, nitro flame/heat,
    /// dust, speed streaks and tire-mark hooks (NFS §10/§14). Static
    /// contract only — gate PASS still needs owner-judged device video.
    /// </summary>
    public sealed class Q4VfxContractTests
    {
        [Test]
        public void DustHeatStreaksBudgetedMonotonicAndLowGated()
        {
            var low = VehicleVfxBudgetPolicy.ForTier(0, false);
            var mid = VehicleVfxBudgetPolicy.ForTier(1, false);
            var high = VehicleVfxBudgetPolicy.ForTier(2, false);
            Assert.That(low.DustParticles, Is.GreaterThan(0));
            Assert.That(low.DustParticles, Is.LessThan(mid.DustParticles));
            Assert.That(mid.DustParticles, Is.LessThan(high.DustParticles));
            // Heat/streaks are Mid/High presentation, never Low cost.
            Assert.That(low.NitroHeatParticles, Is.EqualTo(0));
            Assert.That(low.SpeedStreakParticles, Is.EqualTo(0));
            Assert.That(mid.NitroHeatParticles, Is.GreaterThan(0));
            Assert.That(mid.NitroHeatParticles, Is.LessThan(high.NitroHeatParticles));
            Assert.That(mid.SpeedStreakParticles, Is.LessThan(high.SpeedStreakParticles));
            // Reallocation, not cap growth.
            Assert.That(high.WorstCaseParticles, Is.LessThanOrEqualTo(460));
            Assert.DoesNotThrow(() => VehicleVfxBudgetPolicy.ValidateContract());
        }

        [Test]
        public void ReducedMotionNeverResurrectsTierDisabledSystems()
        {
            var reducedLow = VehicleVfxBudgetPolicy.ForTier(0, true);
            Assert.That(reducedLow.WetSprayParticles, Is.EqualTo(0));
            Assert.That(reducedLow.NitroHeatParticles, Is.EqualTo(0));
            Assert.That(reducedLow.SpeedStreakParticles, Is.EqualTo(0));
            Assert.That(reducedLow.WorstCaseParticles,
                Is.LessThan(VehicleVfxBudgetPolicy.ForTier(0, false).WorstCaseParticles));
        }

        [Test]
        public void DustRequiresOffRoadGroundAndSpeed()
        {
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitDust(true, true, 60f), Is.True);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitDust(false, true, 60f), Is.False);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitDust(true, false, 60f), Is.False);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitDust(true, true, 5f), Is.False);
            var budget = VehicleVfxBudgetPolicy.ForTier(2, false);
            Assert.That(VehicleVfxBudgetPolicy.DustRate(budget, 1f),
                Is.LessThanOrEqualTo(budget.DustParticles));
            Assert.That(VehicleVfxBudgetPolicy.DustRate(budget, float.NaN),
                Is.GreaterThan(0f));
        }

        [Test]
        public void SpeedStreaksGateOnSpeedNitroAndReducedMotion()
        {
            Assert.That(VehicleVfxBudgetPolicy.SpeedStreakIntensity(80f, false, false),
                Is.EqualTo(0f));
            Assert.That(VehicleVfxBudgetPolicy.SpeedStreakIntensity(190f, false, false),
                Is.EqualTo(1f).Within(0.001f));
            Assert.That(VehicleVfxBudgetPolicy.SpeedStreakIntensity(70f, true, false),
                Is.GreaterThan(0f));
            Assert.That(VehicleVfxBudgetPolicy.SpeedStreakIntensity(70f, true, true),
                Is.EqualTo(0f));
            Assert.That(VehicleVfxBudgetPolicy.SpeedStreakIntensity(float.NaN, true, false),
                Is.EqualTo(0f));
        }

        [Test]
        public void SmokeAndMarksCoverBurnoutAndBraking()
        {
            // Standing burnout: full throttle, grounded, near-stationary.
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                false, true, 3f, 1f, false), Is.True);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                false, true, 3f, 0.4f, false), Is.False);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                false, false, 3f, 1f, false), Is.False);
            // Hard braking at speed lays rubber; gentle braking does not.
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                false, true, 120f, 0f, true), Is.True);
            Assert.That(VehicleVfxBudgetPolicy.ShouldEmitSmoke(
                false, true, 40f, 0f, true), Is.False);
        }

        [Test]
        public void FlameRateStaysWithinParticleCap()
        {
            foreach (var tier in new[] { 0, 1, 2 })
            {
                var budget = VehicleVfxBudgetPolicy.ForTier(tier, false);
                // Worst flicker/speed: rate x max lifetime (.26+.16s)
                // must not exceed the cap by more than the mean-life slack.
                var rate = VehicleVfxBudgetPolicy.FlameRate(budget, 1f, 5f);
                Assert.That(rate * 0.35f,
                    Is.LessThanOrEqualTo(budget.NitroFlameParticles * 1.05f));
                Assert.That(VehicleVfxBudgetPolicy.FlameRate(budget, 0f, float.NaN),
                    Is.GreaterThan(0f));
            }
        }

        [Test]
        public void BudgetSanitisesNegativeAndNaNInputs()
        {
            var budget = new VehicleVfxBudget(-5, float.NaN, -1, -2f, -3, -4, -5,
                -6, -7, -8, -9, -10, -11);
            Assert.That(budget.WorstCaseParticles, Is.EqualTo(0));
            Assert.That(budget.SmokeRatePerSecond, Is.EqualTo(0f));
            Assert.That(budget.SkidLifetimeSeconds, Is.EqualTo(0f));
        }

        [Test]
        public void UltraOverrideMapsToHighTier()
        {
            Assert.That(VehicleVfxBudgetPolicy.TierFromOverride("ultra", 0), Is.EqualTo(2));
            Assert.That(VehicleVfxBudgetPolicy.TierFromOverride("ULTRA", 0), Is.EqualTo(2));
        }
    }
}
