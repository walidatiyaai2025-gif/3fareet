using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    /// <summary>Q4 post/reflections contract (NFS §10 + §4 radial-blur
    /// note): ACES/teal-gold grade inputs, controlled bloom, light
    /// vignette, CA only on nitro/impact, motion/radial blur by tier,
    /// speed lines + radial blur nitro/reduced-motion gated. Static
    /// contract only — Q4 PASS still needs owner-judged device video.</summary>
    public sealed class Q4PostFxContractTests
    {
        [Test]
        public void ChromaticAberrationOnlyOnNitroOrImpact()
        {
            // No constant High-tier fringe in normal driving.
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, false, 0f, 0f),
                Is.EqualTo(0f));
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, false, 1f, 0f),
                Is.GreaterThan(0f), "nitro CA");
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, false, 0f, 1f),
                Is.GreaterThan(0f), "impact CA");
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, false, 1f, 1f),
                Is.LessThanOrEqualTo(0.006f), "overlap capped");
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(false, false, 1f, 1f),
                Is.EqualTo(0f), "tier without CA");
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, true, 1f, 1f),
                Is.EqualTo(0f), "reduced motion");
            Assert.That(PostFxPolicy.ChromaticAberrationAmount(true, false, float.NaN, float.NaN),
                Is.EqualTo(0f));
        }

        [Test]
        public void RadialBlurIsTierScaledNitroOnlyAndReducedMotionGated()
        {
            var low = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierLow, false);
            var mid = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierMid, false);
            var high = PostFxPolicy.BudgetForTier(VehicleVfxBudgetPolicy.TierHigh, false);
            Assert.That(low.RadialBlurScale, Is.EqualTo(0f));
            Assert.That(mid.RadialBlurScale, Is.GreaterThan(0f));
            Assert.That(mid.RadialBlurScale, Is.LessThan(high.RadialBlurScale));
            Assert.That(high.RadialBlurScale, Is.EqualTo(1f));
            // Nitro only: no blur in normal driving at any tier.
            Assert.That(PostFxPolicy.RadialBlurAmount(high.RadialBlurScale, false, true, 0f),
                Is.EqualTo(0f));
            Assert.That(PostFxPolicy.RadialBlurAmount(high.RadialBlurScale, false, true, 1f),
                Is.EqualTo(1f));
            Assert.That(PostFxPolicy.RadialBlurAmount(mid.RadialBlurScale, false, true, 1f),
                Is.EqualTo(mid.RadialBlurScale).Within(0.001f));
            Assert.That(PostFxPolicy.RadialBlurAmount(high.RadialBlurScale, true, true, 1f),
                Is.EqualTo(0f), "reduced motion");
            Assert.That(PostFxPolicy.RadialBlurAmount(high.RadialBlurScale, false, false, 1f),
                Is.EqualTo(0f), "speed-lines setting off");
            foreach (var tier in new[] { 0, 1, 2 })
                Assert.That(PostFxPolicy.BudgetForTier(tier, true).RadialBlurScale,
                    Is.EqualTo(0f), "RM budget tier " + tier);
        }

        [Test]
        public void BloomIsControlledAndVignetteStaysLight()
        {
            // Raw grade x rain x merge x nitro product can reach ~2.6.
            Assert.That(PostFxPolicy.ControlledBloomIntensity(2.6f),
                Is.EqualTo(PostFxPolicy.MaxBloomIntensity));
            Assert.That(PostFxPolicy.ControlledBloomIntensity(0.9f),
                Is.EqualTo(0.9f).Within(0.001f));
            Assert.That(PostFxPolicy.ControlledBloomIntensity(0f), Is.EqualTo(0f));
            Assert.That(PostFxPolicy.ControlledBloomIntensity(float.NaN), Is.EqualTo(0f));
            foreach (var id in new[]
                     {
                         PostFxPolicy.CairoNightId, PostFxPolicy.NileCornicheId,
                         PostFxPolicy.DowntownId, PostFxPolicy.GizaId,
                         PostFxPolicy.RingRoadId
                     })
            {
                var grade = PostFxPolicy.GradeForStage(id);
                Assert.That(grade.VignetteIntensity, Is.LessThanOrEqualTo(0.40f), id);
                Assert.That(PostFxPolicy.VignetteIntensity(grade.VignetteIntensity, 1f),
                    Is.LessThanOrEqualTo(0.45f), id + " nitro vignette cap");
                Assert.That(grade.BloomThreshold, Is.GreaterThan(0.6f), id);
            }
        }

        [Test]
        public void CairoGradeIsTealShadowGoldHighlight()
        {
            var cairo = PostFxPolicy.GradeForStage(PostFxPolicy.CairoNightId);
            Assert.That(cairo.ShadowB, Is.GreaterThan(cairo.ShadowG));
            Assert.That(cairo.ShadowG, Is.GreaterThan(cairo.ShadowR), "teal shadows");
            Assert.That(cairo.HighlightR, Is.GreaterThan(cairo.HighlightG));
            Assert.That(cairo.HighlightG, Is.GreaterThan(cairo.HighlightB), "gold highlights");
        }

        [Test]
        public void SpeedLinesNitroFloorAndReducedMotionGateHold()
        {
            Assert.That(PostFxPolicy.SpeedLineIntensity(60f, true, false, 0f),
                Is.GreaterThan(0.4f), "nitro floor from rolling start");
            Assert.That(PostFxPolicy.SpeedLineIntensity(240f, true, true, 1f),
                Is.EqualTo(0f), "reduced motion");
            Assert.DoesNotThrow(() => PostFxPolicy.ValidateContract());
        }
    }
}
