using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    /// <summary>Q6-PERF-001 bridge arithmetic. Rendering-assembly policy
    /// (DRS hitch guard, ceilings, FPS cap) is pinned by
    /// tools/android/tests/test_q6_tier_contract.py because this test
    /// assembly references Afareet.Vehicle only.</summary>
    public sealed class Q6TierContractTests
    {
        [Test]
        public void ScaledCountScalesCeilingsAndCaps()
        {
            Assert.That(QualityTierBridge.ScaledCount(20, 0.45f, 8), Is.EqualTo(8));
            Assert.That(QualityTierBridge.ScaledCount(20, 0.7f, 14), Is.EqualTo(14));
            Assert.That(QualityTierBridge.ScaledCount(100, 0.35f, 0), Is.EqualTo(35));
            Assert.That(QualityTierBridge.ScaledCount(0, 1f, 10), Is.EqualTo(0));
            Assert.That(QualityTierBridge.ScaledCount(10, 2f, 0), Is.EqualTo(10));
        }

        [Test]
        public void PreApplyBridgeDefaultsAreMidLikeAndSafe()
        {
            // Before the controller applies a tier these must not be the
            // zero-valued budget (which would kill post/particles/traffic).
            Assert.That(QualityTierBridge.PostEnabledByTier, Is.True);
            Assert.That(QualityTierBridge.ParticleBudgetScale, Is.GreaterThan(0f));
            Assert.That(QualityTierBridge.TrafficCount(20), Is.GreaterThan(0));
            Assert.That(QualityTierBridge.ParticleCount(100), Is.GreaterThan(0));
        }
    }
}
