using Afareet.Rendering;
using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    /// <summary>G95 atmosphere slice: layered teal-violet fog, teal
    /// sky, stronger teal-orange grade/bloom with tier gating.</summary>
    public sealed class AtmosphereG95Tests
    {
        [Test]
        public void FogKeepsSilhouettesReadableAndMeltsDistance()
        {
            foreach (var id in NightGradePolicy.StageIds)
            {
                var fog = CairoNightLightingPolicy.FogForStage(id);
                Assert.That(CairoNightLightingPolicy.FogFactorAt(60f, fog.Density),
                    Is.GreaterThan(0.90f), id + " near skyline crisp");
                Assert.That(CairoNightLightingPolicy.FogFactorAt(150f, fog.Density),
                    Is.InRange(0.45f, 0.85f), id + " mid depth layer");
                Assert.That(CairoNightLightingPolicy.FogFactorAt(250f, fog.Density),
                    Is.LessThan(id == NightGradePolicy.GizaId ? 0.65f : 0.40f),
                    id + " far skyline melts into haze (Giza stays clearer)");
                // Teal-violet: blue dominant, never grey/black fog.
                Assert.That(fog.B, Is.GreaterThan(fog.G), id);
                Assert.That(fog.B, Is.GreaterThan(fog.R), id);
                Assert.That(CairoNightLightingPolicy.Luminance(fog.R, fog.G, fog.B),
                    Is.GreaterThan(0.06f), id);
            }
            // Ring Road spray haze densest, Giza desert clearest.
            Assert.That(CairoNightLightingPolicy.FogForStage("ring_road").Density,
                Is.GreaterThan(CairoNightLightingPolicy.FogForStage("downtown").Density));
            Assert.That(CairoNightLightingPolicy.FogForStage("giza").Density,
                Is.LessThan(CairoNightLightingPolicy.FogForStage("nile_corniche").Density));
            Assert.That(CairoNightLightingPolicy.FogFactorAt(0f, 0.005f), Is.EqualTo(1f));
            Assert.That(CairoNightLightingPolicy.FogFactorAt(float.NaN, 0.005f), Is.EqualTo(1f));
        }

        [Test]
        public void SkyIsDeepTealNotFlatBlue()
        {
            var h = CairoNightLightingPolicy.Hierarchy;
            Assert.That(h.SkyG, Is.GreaterThan(h.SkyR * 3f), "teal zenith");
            Assert.That(h.SkyB, Is.GreaterThan(h.SkyG), "blue still deepest");
            Assert.That(CairoNightLightingPolicy.Luminance(h.SkyR, h.SkyG, h.SkyB),
                Is.InRange(0.05f, 0.16f), "dark but not pitch black");
            // Orange horizon core is warm-dominant.
            Assert.That(CairoNightLightingPolicy.HorizonGlowR,
                Is.GreaterThan(CairoNightLightingPolicy.HorizonGlowG));
            Assert.That(CairoNightLightingPolicy.HorizonGlowG,
                Is.GreaterThan(CairoNightLightingPolicy.HorizonGlowB));
            Assert.That(CairoNightLightingPolicy.HierarchyIsOrdered(h, 3.4f), Is.True);
        }

        [Test]
        public void GradeIsConceptStrengthTealOrange()
        {
            foreach (var id in NightGradePolicy.StageIds)
            {
                var grade = NightGradePolicy.GradeForStage(id);
                Assert.That(grade.Saturation, Is.GreaterThanOrEqualTo(1.16f), id);
                Assert.That(grade.SplitToneStrength, Is.GreaterThanOrEqualTo(1.05f), id);
                Assert.That(grade.ShadowB, Is.GreaterThan(0.08f), id + " teal shadows");
                Assert.That(grade.HighlightR, Is.GreaterThan(1.07f), id + " orange highlights");
                Assert.That(grade.VignetteIntensity, Is.InRange(0.34f, 0.42f), id);
                Assert.That(grade.BloomThreshold, Is.LessThanOrEqualTo(0.66f), id);
                Assert.That(grade.BloomIntensity, Is.GreaterThanOrEqualTo(0.95f), id);
            }
        }

        [Test]
        public void LowKeepsGradeWithReducedBloom()
        {
            var low = NightGradePolicy.FoldInFor(
                MobileRenderTier.Low, "cairo_night", false, true);
            var high = NightGradePolicy.FoldInFor(
                MobileRenderTier.High, "cairo_night", false, true);
            var ultra = NightGradePolicy.FoldInFor(
                MobileRenderTier.Ultra, "cairo_night", false, true);
            Assert.That(low.CompositeAlwaysOn, Is.True);
            Assert.That(low.Grade.Saturation, Is.EqualTo(high.Grade.Saturation),
                "grade identity survives Low");
            Assert.That(low.Grade.BloomIntensity,
                Is.LessThan(high.Grade.BloomIntensity * 0.6f), "Low bloom reduced");
            Assert.That(low.Grade.BloomThreshold,
                Is.GreaterThan(high.Grade.BloomThreshold), "Low threshold higher");
            Assert.That(ultra.Grade.BloomIntensity,
                Is.GreaterThan(high.Grade.BloomIntensity));
        }
    }
}
