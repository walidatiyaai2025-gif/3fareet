using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    public sealed class PostFxPolicyTests
    {
        [Test]
        public void ContractValidates()
        {
            Assert.DoesNotThrow(() => PostFxPolicy.ValidateContract());
        }

        [Test]
        public void LowTierIsLdrReducedBloomAndPassCountGrowsWithTier()
        {
            var low = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierLow, false);
            var mid = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierMid, false);
            var high = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierHigh, false);

            Assert.That(low.BloomEnabled, Is.True);
            Assert.That(low.BlurIterations, Is.EqualTo(0));
            Assert.That(low.Hdr, Is.False);
            Assert.That(low.FullScreenPasses, Is.EqualTo(2));
            Assert.That(mid.FullScreenPasses, Is.EqualTo(4));
            Assert.That(high.FullScreenPasses, Is.EqualTo(6));
            Assert.That(low.RainMaxParticles, Is.EqualTo(0));
            Assert.That(mid.RainMaxParticles, Is.LessThan(high.RainMaxParticles));
            Assert.That(low.HeadlightConeCars, Is.LessThan(high.HeadlightConeCars));
        }

        [Test]
        public void ReducedMotionRemovesMotionEffectsButKeepsGradeAndBloom()
        {
            foreach (var tier in new[] { 0, 1, 2 })
            {
                var normal = PostFxPolicy.BudgetForTier(tier, false);
                var reduced = PostFxPolicy.BudgetForTier(tier, true);
                Assert.That(reduced.SpeedLines, Is.False);
                Assert.That(reduced.ChromaticAberration, Is.False);
                Assert.That(reduced.Grain, Is.False);
                Assert.That(reduced.BloomEnabled, Is.EqualTo(normal.BloomEnabled));
            }
            Assert.That(PostFxPolicy.SpeedLineIntensity(220f, true, true, 1f), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.NitroFovPunch(1f, true), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.ShakeAmplitude(1f, true), Is.EqualTo(0f));
        }

        [Test]
        public void EveryStageHasADistinctGradeAndUnknownFallsBackToCairo()
        {
            var cairo = PostFxPolicy.GradeForStage(PostFxPolicy.CairoNightId);
            var giza = PostFxPolicy.GradeForStage(PostFxPolicy.GizaId);
            var downtown = PostFxPolicy.GradeForStage(PostFxPolicy.DowntownId);
            Assert.That(giza.TintR, Is.GreaterThan(cairo.TintR));
            Assert.That(downtown.Saturation, Is.GreaterThan(cairo.Saturation));
            Assert.That(PostFxPolicy.GradeForStage("nope").Exposure,
                Is.EqualTo(cairo.Exposure));
            Assert.That(PostFxPolicy.GradeForStage(null).Exposure,
                Is.EqualTo(cairo.Exposure));
        }

        [Test]
        public void WeatherDefaultsAndOverridesResolvePerStage()
        {
            Assert.That(PostFxPolicy.DefaultWeatherForStage(PostFxPolicy.NileCornicheId),
                Is.EqualTo(AfareetWeather.Wet));
            Assert.That(PostFxPolicy.DefaultWeatherForStage(PostFxPolicy.RingRoadId),
                Is.EqualTo(AfareetWeather.Rain));
            Assert.That(PostFxPolicy.DefaultWeatherForStage(PostFxPolicy.GizaId),
                Is.EqualTo(AfareetWeather.Dry));
            Assert.That(PostFxPolicy.ResolveWeather(PostFxPolicy.GizaId, "rain"),
                Is.EqualTo(AfareetWeather.Rain));
            Assert.That(PostFxPolicy.ResolveWeather(PostFxPolicy.RingRoadId, "dry"),
                Is.EqualTo(AfareetWeather.Dry));
            Assert.That(PostFxPolicy.ResolveWeather(PostFxPolicy.RingRoadId, "auto"),
                Is.EqualTo(AfareetWeather.Rain));
        }

        [Test]
        public void WetWeatherBoostsBloomAndCoolsTheGrade()
        {
            PostFxPolicy.WeatherGradeModifiers(AfareetWeather.Dry,
                out var dryExposure, out _, out var dryBloom, out var dryThreshold, out var dryBlue);
            PostFxPolicy.WeatherGradeModifiers(AfareetWeather.Rain,
                out var rainExposure, out _, out var rainBloom, out var rainThreshold, out var rainBlue);
            Assert.That(rainBloom, Is.GreaterThan(dryBloom));
            Assert.That(rainThreshold, Is.LessThan(dryThreshold));
            Assert.That(rainExposure, Is.LessThan(dryExposure));
            Assert.That(rainBlue, Is.GreaterThan(dryBlue));
        }

        [Test]
        public void SpeedLinesFadeInWithSpeedAndNitroFloor()
        {
            Assert.That(PostFxPolicy.SpeedLineIntensity(60f, false, false, 0f), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.SpeedLineIntensity(60f, true, false, 0f),
                Is.GreaterThan(0.4f));
            var fast = PostFxPolicy.SpeedLineIntensity(200f, false, false, 0f);
            var faster = PostFxPolicy.SpeedLineIntensity(240f, true, false, 1f);
            Assert.That(fast, Is.GreaterThan(0.8f));
            Assert.That(faster, Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void TraumaCurvesAreBoundedAndMonotonic()
        {
            Assert.That(PostFxPolicy.TraumaForImpact(5f), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.TraumaForImpact(20f),
                Is.LessThan(PostFxPolicy.TraumaForImpact(40f)));
            Assert.That(PostFxPolicy.TraumaForImpact(200f), Is.LessThanOrEqualTo(0.85f));
            Assert.That(PostFxPolicy.TraumaForLanding(0.1f, 12f), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.TraumaForLanding(0.8f, 8f), Is.GreaterThan(0f));
            Assert.That(PostFxPolicy.ShakeAmplitude(0.5f, false), Is.EqualTo(0.25f).Within(0.001f));
        }

        [Test]
        public void NearMissNeedsClosePassAtSpeed()
        {
            Assert.That(PostFxPolicy.IsNearMiss(2.2f, 0.5f, 60f, 140f), Is.True);
            Assert.That(PostFxPolicy.IsNearMiss(-2.2f, -1f, -60f, 140f), Is.True);
            Assert.That(PostFxPolicy.IsNearMiss(1.2f, 0.5f, 60f, 140f), Is.False); // contact
            Assert.That(PostFxPolicy.IsNearMiss(4.5f, 0.5f, 60f, 140f), Is.False); // too wide
            Assert.That(PostFxPolicy.IsNearMiss(2.2f, 0.5f, 10f, 140f), Is.False); // same pace
            Assert.That(PostFxPolicy.IsNearMiss(2.2f, 0.5f, 60f, 50f), Is.False);  // too slow
        }

        [Test]
        public void ScrapeSparkRateNeedsTangentialSpeedAndStaysBounded()
        {
            Assert.That(PostFxPolicy.ScrapeSparkRate(2f, 28), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.ScrapeSparkRate(10f, 28), Is.GreaterThan(0f));
            Assert.That(PostFxPolicy.ScrapeSparkRate(60f, 28),
                Is.LessThanOrEqualTo(28 * 2.2f));
        }

        [Test]
        public void SelectedStageParsesFromCareerCodecPayload()
        {
            Assert.That(PostFxPolicy.ParseSelectedStageId(
                    "v1;selected=giza;purchased=cairo_night,giza;stars=giza:2"),
                Is.EqualTo(PostFxPolicy.GizaId));
            Assert.That(PostFxPolicy.ParseSelectedStageId(""),
                Is.EqualTo(PostFxPolicy.CairoNightId));
            Assert.That(PostFxPolicy.ParseSelectedStageId("v1;selected=bogus"),
                Is.EqualTo(PostFxPolicy.CairoNightId));
            Assert.That(PostFxPolicy.ParseSelectedStageId(null),
                Is.EqualTo(PostFxPolicy.CairoNightId));
        }
    }
}
