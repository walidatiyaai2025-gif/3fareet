using Afareet.Rendering;
using Afareet.Rendering.NeonNight;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class NeonNightPolicyTests
    {
        private static readonly string[] Stages =
            { "cairo_night", "downtown", "nile_corniche", "ring_road", "giza" };

        [Test]
        public void EveryCityStageIsWetOnHigh()
        {
            foreach (var stage in Stages)
            {
                var s = NeonNightPolicy.For(MobileRenderTier.High, stage);
                Assert.That(s.Wetness, Is.GreaterThan(0.25f), stage);
                Assert.That(s.ReflectionStrength, Is.GreaterThan(0.4f), stage);
            }
            // The playtest defect: cairo road was authored dry (0.15).
            Assert.That(NeonNightPolicy.For(MobileRenderTier.High, "cairo_night").Wetness,
                Is.GreaterThanOrEqualTo(0.65f));
            Assert.That(NeonNightPolicy.For(MobileRenderTier.High, "ring_road").Wetness,
                Is.GreaterThanOrEqualTo(0.9f));
            // Giza is damp, never flooded.
            Assert.That(NeonNightPolicy.For(MobileRenderTier.High, "giza").Wetness,
                Is.LessThan(0.4f));
        }

        [Test]
        public void LowIsReducedButStillNeon()
        {
            var low = NeonNightPolicy.For(MobileRenderTier.Low, "cairo_night");
            var high = NeonNightPolicy.For(MobileRenderTier.High, "cairo_night");
            Assert.That(low.StreakMax, Is.EqualTo(8)); // ground-streak fallback pool
            Assert.That(low.ReflectionStrength, Is.LessThan(high.ReflectionStrength * 0.5f));
            Assert.That(low.BloomIntensity, Is.LessThan(high.BloomIntensity));
            Assert.That(low.NeonEmission, Is.GreaterThan(1.5f)); // signs still glow
            Assert.That(low.SkylineGlow, Is.GreaterThan(0f));
        }

        [Test]
        public void HighAndUltraGetFullStack()
        {
            foreach (var tier in new[] { MobileRenderTier.High, MobileRenderTier.Ultra })
            {
                var s = NeonNightPolicy.For(tier, "downtown");
                Assert.That(s.StreakMax, Is.GreaterThanOrEqualTo(24), tier.ToString());
                Assert.That(s.NeonEmission, Is.GreaterThanOrEqualTo(3.4f), tier.ToString());
                Assert.That(s.BloomSoftKnee, Is.InRange(0.4f, 0.55f), tier.ToString());
            }
        }

        [Test]
        public void EmissionNeverBlowsOut()
        {
            foreach (var tier in new[]
                     { MobileRenderTier.Low, MobileRenderTier.Mid,
                       MobileRenderTier.High, MobileRenderTier.Ultra })
            foreach (var stage in Stages)
            {
                var s = NeonNightPolicy.For(tier, stage);
                Assert.That(s.NeonEmission,
                    Is.LessThanOrEqualTo(NeonNightPolicy.EmissionCeiling),
                    tier + "/" + stage);
            }
        }

        [Test]
        public void BloomCatchesNeonButNotFacades()
        {
            var s = NeonNightPolicy.For(MobileRenderTier.High, "cairo_night");
            // Neon pixel luma ~ emission * palette luma (~0.45 pink).
            float neon = NeonNightPolicy.SoftKneeWeight(
                s.NeonEmission * 0.45f, s.BloomThreshold, s.BloomSoftKnee);
            Assert.That(neon, Is.InRange(0.5f, 1.0f));
            float facade = NeonNightPolicy.SoftKneeWeight(
                0.30f, s.BloomThreshold, s.BloomSoftKnee);
            Assert.That(facade, Is.LessThan(0.05f));
            Assert.That(NeonNightPolicy.SoftKneeWeight(0f, s.BloomThreshold, s.BloomSoftKnee),
                Is.EqualTo(0f));
        }

        [Test]
        public void FogIsBlueHazeNeverBlack()
        {
            foreach (var stage in Stages)
            {
                var s = NeonNightPolicy.For(MobileRenderTier.High, stage);
                // City stages: teal-blue haze. Giza: golden-night
                // warm haze (adapted variant, see acceptance doc).
                if (stage == "giza")
                    Assert.That(s.FogR, Is.GreaterThan(s.FogB), stage);
                else
                    Assert.That(s.FogB, Is.GreaterThan(s.FogR), stage);
                Assert.That(s.FogDensity, Is.InRange(0.0015f, 0.005f), stage);
            }
        }

        [Test]
        public void StreaksOnlyAtSpeed()
        {
            var s = NeonNightPolicy.For(MobileRenderTier.High, "cairo_night");
            Assert.That(NeonNightPolicy.StreakLengthMeters(30f, s), Is.EqualTo(0f));
            Assert.That(NeonNightPolicy.StreakAlpha(30f, s), Is.EqualTo(0f));
            Assert.That(NeonNightPolicy.StreakLengthMeters(160f, s),
                Is.GreaterThan(4f));
            Assert.That(NeonNightPolicy.StreakLengthMeters(200f, s),
                Is.LessThanOrEqualTo(6.01f));
            var low = NeonNightPolicy.For(MobileRenderTier.Low, "cairo_night");
            Assert.That(NeonNightPolicy.StreakLengthMeters(200f, low),
                Is.LessThan(NeonNightPolicy.StreakLengthMeters(200f, s)));
        }

        [Test]
        public void WetReflectionIsGrazingDominant()
        {
            float grazing = NeonNightPolicy.WetReflectionAmount(0.9f, 0.9f, 0.05f);
            float headOn = NeonNightPolicy.WetReflectionAmount(0.9f, 0.9f, 1.0f);
            Assert.That(grazing, Is.GreaterThan(headOn * 2f));
            Assert.That(NeonNightPolicy.WetReflectionAmount(0f, 0.9f, 0.05f),
                Is.EqualTo(0f));
        }

        [Test]
        public void FlickerIsSubtleAndDeterministic()
        {
            for (int seed = 0; seed < 32; seed++)
            for (float t = 0f; t < 10f; t += 0.13f)
            {
                float f = NeonNightPolicy.Flicker(seed, t, 0.10f);
                Assert.That(f, Is.InRange(0.90f, 1.0f));
                Assert.That(NeonNightPolicy.Flicker(seed, t, 0.10f), Is.EqualTo(f));
            }
            Assert.That(NeonNightPolicy.Flicker(3, 1f, 0f), Is.EqualTo(1f));
        }

        [Test]
        public void CornicheIsTheConceptFrame()
        {
            // Concept art IS the corniche: it must top wet/reflection/
            // bloom/skyline on High; downtown only wins sign density.
            var corniche = NeonNightPolicy.For(MobileRenderTier.High, "nile_corniche");
            foreach (var stage in Stages)
            {
                if (stage == "nile_corniche") continue;
                var s = NeonNightPolicy.For(MobileRenderTier.High, stage);
                Assert.That(corniche.Wetness, Is.GreaterThanOrEqualTo(s.Wetness), stage);
                Assert.That(corniche.ReflectionStrength,
                    Is.GreaterThanOrEqualTo(s.ReflectionStrength), stage);
                Assert.That(corniche.BloomIntensity,
                    Is.GreaterThanOrEqualTo(s.BloomIntensity), stage);
                Assert.That(corniche.SkylineGlow,
                    Is.GreaterThanOrEqualTo(s.SkylineGlow), stage);
            }
            Assert.That(NeonNightPolicy.For(MobileRenderTier.High, "downtown")
                .SignDensityPer100m, Is.GreaterThan(corniche.SignDensityPer100m));
            // Violet underglow pool, teal-orange grade (concept car/sky).
            Assert.That(corniche.UnderglowB, Is.GreaterThan(corniche.UnderglowR));
            Assert.That(corniche.GradeTealShadow, Is.GreaterThan(0.4f));
            Assert.That(corniche.GradeOrangeHighlight, Is.GreaterThan(0.4f));
            Assert.That(corniche.GradeSaturation, Is.InRange(1.1f, 1.4f));
        }

        [Test]
        public void GizaIsGoldenNightNotFloodedNeon()
        {
            var giza = NeonNightPolicy.For(MobileRenderTier.High, "giza");
            Assert.That(giza.HorizonWarmth, Is.GreaterThan(0.9f));
            Assert.That(giza.GradeOrangeHighlight,
                Is.GreaterThan(giza.GradeTealShadow));
            Assert.That(giza.UnderglowR, Is.GreaterThan(giza.UnderglowB)); // gold
            Assert.That(giza.SignDensityPer100m, Is.LessThan(5f));
            Assert.That(giza.Wetness, Is.LessThan(0.4f));
        }

        [Test]
        public void EveryStageTierInsideCostBudget()
        {
            foreach (var tier in new[]
                     { MobileRenderTier.Low, MobileRenderTier.Mid,
                       MobileRenderTier.High, MobileRenderTier.Ultra })
            foreach (var stage in Stages)
            {
                var s = NeonNightPolicy.For(tier, stage);
                Assert.That(NeonNightPolicy.EstimatedCostScore(tier, s),
                    Is.LessThanOrEqualTo(NeonNightPolicy.CostBudget(tier)),
                    tier + "/" + stage);
                // Grade support present on every tier (cheap post math).
                Assert.That(s.GradeSaturation, Is.GreaterThan(1.05f),
                    tier + "/" + stage);
                Assert.That(s.SignDensityPer100m, Is.GreaterThan(0f),
                    tier + "/" + stage);
            }
        }

        [Test]
        public void StageInferenceFromRoadMaterialNames()
        {
            Assert.That(NeonNightPolicy.StageIdFromRoadMaterialName("DowntownRoadPbr"),
                Is.EqualTo("downtown"));
            Assert.That(NeonNightPolicy.StageIdFromRoadMaterialName("CornicheRoadPbr"),
                Is.EqualTo("nile_corniche"));
            Assert.That(NeonNightPolicy.StageIdFromRoadMaterialName("GizaRoadPbr"),
                Is.EqualTo("giza"));
            Assert.That(NeonNightPolicy.StageIdFromRoadMaterialName("EnvAsphaltPbr"),
                Is.EqualTo("cairo_night"));
            Assert.That(NeonNightPolicy.StageIdFromRoadMaterialName("FacadeA"), Is.Null);
            Assert.That(NeonNightPolicy.IsRoadMaterialName("EnvAsphaltWetPbr"), Is.True);
            Assert.That(NeonNightPolicy.IsNeonMaterialName("NeonPink"), Is.True);
            Assert.That(NeonNightPolicy.NormalizeStageId("bogus"),
                Is.EqualTo("cairo_night"));
            Assert.That(NeonNightPolicy.NormalizeStageId(null),
                Is.EqualTo("cairo_night"));
        }
    }
}
