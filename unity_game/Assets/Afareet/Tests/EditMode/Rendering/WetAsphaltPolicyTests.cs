using Afareet.Rendering;
using Afareet.Rendering.NeonNight;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    /// <summary>g95 wet-asphalt slice: pins the values that make the
    /// road mirror-wet on first build (no double-strength washout).</summary>
    public sealed class WetAsphaltPolicyTests
    {
        [Test]
        public void MidDefaultTierIsNearlyAsWetAsHigh()
        {
            // Mid is the default tier: the flat screenshot was Mid.
            foreach (var stage in new[] { "cairo_night", "nile_corniche", "downtown", "ring_road" })
            {
                var mid = NeonNightPolicy.For(MobileRenderTier.Mid, stage);
                var high = NeonNightPolicy.For(MobileRenderTier.High, stage);
                Assert.That(mid.Wetness, Is.GreaterThanOrEqualTo(0.93f), stage);
                Assert.That(mid.ReflectionStrength,
                    Is.GreaterThanOrEqualTo(high.ReflectionStrength * 0.9f), stage);
                Assert.That(mid.ReflectionDistort, Is.GreaterThanOrEqualTo(0.055f), stage);
            }
        }

        [Test]
        public void LowKeepsGroundStreakFallback()
        {
            var low = NeonNightPolicy.For(MobileRenderTier.Low, "cairo_night");
            Assert.That(low.StreakMax, Is.EqualTo(8));
            Assert.That(NeonNightPolicy.GroundStreakLengthMeters(low),
                Is.InRange(6f, 12f));
            Assert.That(NeonNightPolicy.GroundStreakAlpha(low, 10f),
                Is.GreaterThan(0.2f));
            Assert.That(NeonNightPolicy.GroundStreakAlpha(low, 200f),
                Is.EqualTo(0f));
            // Fake-env reflection stays visible without a planar camera.
            Assert.That(low.ReflectionStrength, Is.GreaterThan(0.45f));
        }

        [Test]
        public void GroundStreaksLengthenWithTier()
        {
            float low = NeonNightPolicy.GroundStreakLengthMeters(
                NeonNightPolicy.For(MobileRenderTier.Low, "cairo_night"));
            float high = NeonNightPolicy.GroundStreakLengthMeters(
                NeonNightPolicy.For(MobileRenderTier.High, "cairo_night"));
            Assert.That(high, Is.GreaterThan(low));
            Assert.That(high, Is.LessThanOrEqualTo(14.01f));
        }

        [Test]
        public void WetReflectionAmountIsStrongAtChaseAngles()
        {
            // Chase cam: far road ndv~0.12, near road ndv~0.55.
            Assert.That(NeonNightPolicy.WetReflectionAmount(0.95f, 0.93f, 0.12f),
                Is.GreaterThan(0.65f));
            Assert.That(NeonNightPolicy.WetReflectionAmount(0.95f, 0.93f, 0.55f),
                Is.GreaterThan(0.35f));
        }
    }
}
