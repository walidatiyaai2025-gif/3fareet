using Afareet.Traffic;
using NUnit.Framework;

namespace Afareet.Tests.Traffic
{
    /// <summary>Stage TrafficDensity wiring in CairoTrafficPolicy.</summary>
    public sealed class StageTrafficDensityTests
    {
        [Test]
        public void ActiveTrafficCount_BaselineDensityIsBaselinePool()
        {
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(1f),
                Is.EqualTo(CairoTrafficPolicy.TrafficPoolSize));
        }

        [Test]
        public void ActiveTrafficCount_QuietStageFewerDenseStageMore()
        {
            // Giza 0.70 vs Ring Road 1.50 in the stage registry.
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(.70f),
                Is.LessThan(CairoTrafficPolicy.TrafficPoolSize));
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(1.50f),
                Is.EqualTo(CairoTrafficPolicy.MaxTrafficPoolSize));
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(1.30f),
                Is.GreaterThan(CairoTrafficPolicy.TrafficPoolSize));
        }

        [Test]
        public void ActiveTrafficCount_ClampsAndToleratesInvalidDensity()
        {
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(0f),
                Is.GreaterThanOrEqualTo(3));
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(99f),
                Is.EqualTo(CairoTrafficPolicy.MaxTrafficPoolSize));
            Assert.That(CairoTrafficPolicy.ActiveTrafficCount(float.NaN),
                Is.EqualTo(CairoTrafficPolicy.TrafficPoolSize));
        }
    }
}
