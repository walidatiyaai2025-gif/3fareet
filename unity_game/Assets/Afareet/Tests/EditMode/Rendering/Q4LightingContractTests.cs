using System.Collections.Generic;
using Afareet.Rendering;
using Afareet.Rendering.AdvancedGraphics;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    /// <summary>Q4-GRAPHICS-001 lighting/sky/fog contract (NFS §10):
    /// navy/gold/cyan-magenta hero palette, fog matched to horizon,
    /// one hierarchy owner per stage, corridor shadow splits, honest
    /// probe/practical/volumetric budgets per tier. Static contract
    /// only — Q4 PASS still needs owner-judged real-device video.</summary>
    public sealed class Q4LightingContractTests
    {
        private static readonly MobileRenderTier[] Tiers =
        {
            MobileRenderTier.Low, MobileRenderTier.Mid,
            MobileRenderTier.High, MobileRenderTier.Ultra
        };

        [Test]
        public void HeroPaletteIsNavyGoldCyanMagenta()
        {
            Assert.That(CairoNightLightingPolicy.PaletteIsCinematic(), Is.True);
        }

        [Test]
        public void FogMatchesHorizonAndSkyKeepsHorizonHue()
        {
            var h = CairoNightLightingPolicy.Hierarchy;
            Assert.That(h.FogR, Is.EqualTo(CairoNightLightingPolicy.HorizonR).Within(0.001f));
            Assert.That(h.FogG, Is.EqualTo(CairoNightLightingPolicy.HorizonG).Within(0.001f));
            Assert.That(h.FogB, Is.EqualTo(CairoNightLightingPolicy.HorizonB).Within(0.001f));
            // Camera clear: same hue as horizon (ratios preserved), darker.
            Assert.That(h.SkyR / h.FogR, Is.EqualTo(h.SkyB / h.FogB).Within(0.01f));
            Assert.That(CairoNightLightingPolicy.Luminance(h.SkyR, h.SkyG, h.SkyB),
                Is.LessThan(CairoNightLightingPolicy.Luminance(h.FogR, h.FogG, h.FogB)));
            Assert.That(CairoNightLightingPolicy.Luminance(h.SkyR, h.SkyG, h.SkyB),
                Is.GreaterThan(0.05f), "sky must not clear to pitch black");
        }

        [Test]
        public void ExactlyOneHierarchyOwnerPerStage()
        {
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor("cairo_night"), Is.True);
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor("ring_road"), Is.True);
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor(null), Is.True);
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor("downtown"), Is.False);
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor("nile_corniche"), Is.False);
            Assert.That(CairoNightLightingPolicy.OwnsHierarchyFor("giza"), Is.False);
            // Stage table and policy agree on ownership for every stage.
            foreach (var id in new[] { "cairo_night", "downtown", "nile_corniche", "giza", "ring_road" })
                Assert.That(StageGraphicsProfiles.LightingForStage(id).StageOwnsAtmosphere,
                    Is.EqualTo(!CairoNightLightingPolicy.OwnsHierarchyFor(id)), id);
        }

        [Test]
        public void StageFogStaysNearHorizonExceptPinnedNileDusk()
        {
            foreach (var id in new[] { "cairo_night", "downtown", "giza", "ring_road" })
            {
                var p = StageGraphicsProfiles.LightingForStage(id);
                var drift = System.Math.Abs(p.FogR - p.HorizonR) +
                            System.Math.Abs(p.FogG - p.HorizonG) +
                            System.Math.Abs(p.FogB - p.HorizonB);
                Assert.That(drift, Is.LessThan(0.25f), id + " fog must fade into its horizon");
                Assert.That(p.FogDensity, Is.GreaterThan(0f).And.LessThan(0.004f), id);
            }
            // Nile violet-fog exception is pinned, not accidental drift.
            var nile = StageGraphicsProfiles.LightingForStage("nile_corniche");
            Assert.That(nile.FogB, Is.GreaterThan(nile.FogR), "nile fog stays violet");
            Assert.That(nile.HorizonR, Is.GreaterThan(nile.HorizonB), "nile horizon stays dusk-orange");
        }

        [Test]
        public void ShadowCorridorSplitsAreOrderedAndTierHonest()
        {
            // Mirrors runtime_builtin_quality_tiers cascades 0/2/4/4.
            var expectedCascades = new[] { 0, 2, 4, 4 };
            for (var i = 0; i < Tiers.Length; i++)
            {
                var c = CairoNightLightingPolicy.ShadowCorridorFor(Tiers[i]);
                Assert.That(c.Cascades, Is.EqualTo(expectedCascades[i]), Tiers[i].ToString());
                Assert.That(c.NormalBias, Is.GreaterThan(0f).And.LessThanOrEqualTo(0.4f));
                Assert.That(c.Bias, Is.GreaterThan(0f).And.LessThan(0.1f));
                if (c.Cascades == 2)
                    Assert.That(c.Split2, Is.GreaterThan(0.05f).And.LessThan(0.5f),
                        "near cascade covers hero car + near road, not half the corridor");
                if (c.Cascades == 4)
                {
                    Assert.That(c.Split4X, Is.GreaterThan(0f).And.LessThan(c.Split4Y));
                    Assert.That(c.Split4Y, Is.LessThan(c.Split4Z));
                    Assert.That(c.Split4Z, Is.LessThan(1f));
                }
            }
            Assert.That(CairoNightLightingPolicy.ShadowCorridorFor(MobileRenderTier.Low).SoftShadows,
                Is.False, "Low config is hard shadows; do not claim soft");
            // Coarser maps get more normal bias (acne), finer maps less (contact).
            Assert.That(CairoNightLightingPolicy.ShadowCorridorFor(MobileRenderTier.Low).NormalBias,
                Is.GreaterThan(CairoNightLightingPolicy.ShadowCorridorFor(MobileRenderTier.Ultra).NormalBias));
        }

        [Test]
        public void PracticalProbeAndVolumetricBudgetsAreTierHonest()
        {
            // Mirrors runtime_builtin_quality_tiers pixelLightCount 2/4/6/8.
            var expectedPixel = new[] { 2, 4, 6, 8 };
            var previousEnabled = 0;
            for (var i = 0; i < Tiers.Length; i++)
            {
                var budget = CairoNightLightingPolicy.BudgetFor(Tiers[i]);
                Assert.That(budget.MaxPixel, Is.EqualTo(expectedPixel[i]), Tiers[i].ToString());
                Assert.That(budget.MaxEnabled, Is.GreaterThan(previousEnabled));
                previousEnabled = budget.MaxEnabled;
                // Cones only spawn on enabled lights: cap must be feedable.
                Assert.That(AdvancedGraphicsPolicy.ForTier(Tiers[i]).MaxVolumetricCones,
                    Is.LessThanOrEqualTo(budget.MaxEnabled), Tiers[i].ToString());
                var probe = CairoNightLightingPolicy.ProbeFor(Tiers[i]);
                Assert.That(probe.CubemapSize, Is.GreaterThanOrEqualTo(32).And.LessThanOrEqualTo(64));
            }
            Assert.That(CairoNightLightingPolicy.VertexLightsEvaluatedPerObject, Is.EqualTo(4),
                "Shade4PointLights contract");
        }

        [Test]
        public void ContactShadowCarriesLowAndOnlyDeepensHigherTiers()
        {
            Assert.That(CairoNightLightingPolicy.ContactShadowAlphaScaleFor(MobileRenderTier.Low),
                Is.EqualTo(1f), "no cascades on Low: blob is the grounding");
            Assert.That(CairoNightLightingPolicy.ContactShadowAlphaScaleFor(MobileRenderTier.High),
                Is.LessThan(1f), "moon map present: blob must not double-darken");
            Assert.That(CairoNightLightingPolicy.ContactShadowAlphaScaleFor(MobileRenderTier.Ultra),
                Is.LessThanOrEqualTo(
                    CairoNightLightingPolicy.ContactShadowAlphaScaleFor(MobileRenderTier.Mid)));
        }

        [Test]
        public void SelectEnabledIntoReusesBuffersAndMatchesAllocatingForm()
        {
            var candidates = new List<PracticalLightCandidate>();
            for (var i = 0; i < 20; i++)
                candidates.Add(new PracticalLightCandidate((ulong)i, 5f + i, 2.2f, 8f));
            var budget = CairoNightLightingPolicy.BudgetFor(MobileRenderTier.Mid);
            var results = new List<ulong> { 999UL };
            var scratch = new List<(ulong id, float score)>();
            CairoNightLightingPolicy.SelectEnabledInto(candidates, budget, results, scratch);
            Assert.That(results, Is.EqualTo(
                CairoNightLightingPolicy.SelectEnabled(candidates, budget)));
            // Second call with stale buffers still yields the same set.
            CairoNightLightingPolicy.SelectEnabledInto(candidates, budget, results, scratch);
            Assert.That(results.Count, Is.EqualTo(budget.MaxEnabled));
        }
    }
}
