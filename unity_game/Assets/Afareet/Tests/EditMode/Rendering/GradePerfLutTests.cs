using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class GradePerfLutTests
    {
        [Test]
        public void LutHasExpectedSizeAndRange()
        {
            foreach (var id in NightGradePolicy.StageIds)
            {
                var lut = SplitToneLutPolicy.BuildLut(id);
                Assert.That(lut.Length,
                    Is.EqualTo(32 * 32 * 32 * 3), id);
                foreach (var v in lut)
                    Assert.That(v, Is.InRange(0f, 1f), id);
            }
        }

        [Test]
        public void LutSplitTonesGreysTealToWarm()
        {
            var lut = SplitToneLutPolicy.BuildLut(NightGradePolicy.CairoNightId);
            SplitToneLutPolicy.Sample(lut, 32, 0.1f, 0.1f, 0.1f,
                out var sr, out var sg, out var sb);
            Assert.That(sb, Is.GreaterThan(sg), "shadow grey leans teal");
            Assert.That(sg, Is.GreaterThan(sr));

            SplitToneLutPolicy.Sample(lut, 32, 0.5f, 0.5f, 0.5f,
                out var mr, out var mg, out var mb);
            foreach (var c in new[] { mr, mg, mb })
                Assert.That(c, Is.EqualTo(0.5f).Within(0.03f), "mid grey stays neutral");

            SplitToneLutPolicy.Sample(lut, 32, 0.9f, 0.9f, 0.9f,
                out var hr, out var hg, out var hb);
            Assert.That(hr, Is.GreaterThan(hg), "highlight grey leans warm");
            Assert.That(hg, Is.GreaterThan(hb));
        }

        [Test]
        public void LutIsMonotonicInRed()
        {
            var lut = SplitToneLutPolicy.BuildLut(NightGradePolicy.DowntownId);
            var previous = -1f;
            for (var i = 0; i <= 10; i++)
            {
                SplitToneLutPolicy.Sample(lut, 32, i / 10f, 0.4f, 0.4f,
                    out var r, out _, out _);
                Assert.That(r, Is.GreaterThanOrEqualTo(previous - 0.001f));
                previous = r;
            }
        }

        [Test]
        public void LutBoostsNeonSaturation()
        {
            var lut = SplitToneLutPolicy.BuildLut(NightGradePolicy.CairoNightId);
            SplitToneLutPolicy.Sample(lut, 32, 0.1f, 0.3f, 0.35f,
                out var r, out var g, out var b);
            Assert.That(b - r, Is.GreaterThan(0.25f));
            Assert.That(g, Is.GreaterThan(r));
        }

        [Test]
        public void SCurvePinsEndpoints()
        {
            Assert.That(SplitToneLutPolicy.SCurve(0f), Is.EqualTo(0f).Within(0.001f));
            Assert.That(SplitToneLutPolicy.SCurve(1f), Is.EqualTo(1f).Within(0.001f));
            Assert.That(SplitToneLutPolicy.SCurve(0.5f), Is.EqualTo(0.5f).Within(0.001f));
        }
    }
}
