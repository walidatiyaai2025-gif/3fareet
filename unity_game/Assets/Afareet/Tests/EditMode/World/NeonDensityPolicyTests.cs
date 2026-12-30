using Afareet.Rendering;
using Afareet.World.Environment;
using Afareet.World.NeonDensity;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>Density-layer contract: tier budgets, stage weather,
    /// fictional-brand glyph coverage, deterministic placement, culling
    /// and the per-stage concept acceptance checklist.</summary>
    public sealed class NeonDensityPolicyTests
    {
        [Test]
        public void ContractIsInternallyValid() =>
            Assert.DoesNotThrow(NeonDensityPolicy.ValidateContract);

        [Test]
        public void BudgetsScaleWithTierAndLowPaysNoRain()
        {
            var low = NeonDensityPolicy.BudgetFor(MobileRenderTier.Low);
            var ultra = NeonDensityPolicy.BudgetFor(MobileRenderTier.Ultra);
            Assert.That(low.RainParticles, Is.EqualTo(0));
            Assert.That(low.SplashRings, Is.EqualTo(0));
            Assert.That(ultra.StorefrontSpacing, Is.LessThan(low.StorefrontSpacing));
            Assert.That(ultra.CullDistance, Is.GreaterThan(low.CullDistance));
            Assert.That(ultra.ParkedPer100m, Is.GreaterThan(low.ParkedPer100m));
            foreach (MobileRenderTier tier in System.Enum.GetValues(typeof(MobileRenderTier)))
                Assert.That(NeonDensityPolicy.BudgetFor(tier).WorstCaseDrawCalls,
                    Is.LessThanOrEqualTo(48 * NeonDensityMaterials.MaterialCap));
        }

        [Test]
        public void StageWeatherDefaultsMatchConceptBar()
        {
            Assert.That(NeonDensityPolicy.WeatherForStage("ring_road"),
                Is.EqualTo(NeonWeather.Rain));
            Assert.That(NeonDensityPolicy.WeatherForStage("nile_corniche"),
                Is.EqualTo(NeonWeather.Wet));
            Assert.That(NeonDensityPolicy.WeatherForStage("cairo_night"),
                Is.EqualTo(NeonWeather.Wet));
            Assert.That(NeonDensityPolicy.WeatherForStage("downtown"),
                Is.EqualTo(NeonWeather.Wet));
            Assert.That(NeonDensityPolicy.WeatherForStage("giza"),
                Is.EqualTo(NeonWeather.Damp));
            Assert.That(NeonDensityPolicy.WeatherForStage("unknown"),
                Is.EqualTo(NeonWeather.Dry));
            Assert.That(NeonDensityPolicy.Wetness01(NeonWeather.Rain),
                Is.GreaterThan(NeonDensityPolicy.Wetness01(NeonWeather.Wet)));
        }

        [Test]
        public void FictionalBrandsAreGlyphCoveredAndUnique()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var brand in NeonDensityPolicy.BillboardBrands)
            {
                Assert.That(seen.Add(brand), Is.True, brand);
                foreach (var c in brand)
                    Assert.That(ArabicSignageStrokes.HasGlyph(c), Is.True,
                        $"{brand} U+{(int)c:X4}");
                Assert.That(ArabicSignageStrokes.LayoutSegments(brand).Count,
                    Is.GreaterThanOrEqualTo(10), brand);
            }
        }

        [Test]
        public void PlacementHashIsDeterministicAndBounded()
        {
            for (int i = 0; i < 200; i++)
            {
                float a = NeonDensityPolicy.Hash01(7, i, 3);
                Assert.That(a, Is.EqualTo(NeonDensityPolicy.Hash01(7, i, 3)));
                Assert.That(a, Is.InRange(0f, 1f));
                Assert.That(NeonDensityPolicy.Pick(7, i, 8), Is.InRange(0, 7));
            }
            Assert.That(NeonDensityPolicy.Keep(7, 0, 1f), Is.True);
            Assert.That(NeonDensityPolicy.Keep(7, 0, 0f), Is.False);
        }

        [Test]
        public void ChunkingAndCullingRespectCaps()
        {
            var budget = NeonDensityPolicy.BudgetFor(MobileRenderTier.High);
            Assert.That(NeonDensityPolicy.ChunkCount(0f, budget), Is.EqualTo(0));
            Assert.That(NeonDensityPolicy.ChunkCount(100000f, budget),
                Is.EqualTo(budget.MaxChunks));
            Assert.That(NeonDensityPolicy.IsCulled(budget.CullDistance + 1f, budget), Is.True);
            Assert.That(NeonDensityPolicy.IsCulled(10f, budget), Is.False);
        }

        [Test]
        public void AcceptanceChecklistCoversAllFiveStages()
        {
            Assert.That(NeonDensityAcceptance.CoversAllStages(), Is.True);
            Assert.That(NeonDensityAcceptance.StageIds.Length, Is.EqualTo(5));
            foreach (var id in NeonDensityAcceptance.StageIds)
                Assert.That(NeonDensityAcceptance.StageNotes[id],
                    Does.Contain("screenshot"));
        }

        [Test]
        public void UnregisteredStageFallsBackSafely()
        {
            Assert.That(NeonDensityRegistry.IsRegistered("no_such_stage"), Is.False);
            var result = NeonDensityRegistry.BuildRegistered("no_such_stage");
            Assert.That(result.Chunks, Is.EqualTo(0));
            Assert.That(result.DrawCalls, Is.EqualTo(0));
            var empty = NeonDensityRegistry.BuildAlongRoute(null, "cairo_night",
                new Vector3[0], 9f, true);
            Assert.That(empty.Storefronts, Is.EqualTo(0));
        }

        [Test]
        public void SignageSpacingConsumesStageDensityWithinTierClamp()
        {
            // Downtown 22/100 m packs tighter than the High budget;
            // Giza 3/100 m thins out; both stay inside [0.7x, 1.6x].
            var high = NeonDensityPolicy.BudgetFor(MobileRenderTier.High)
                .StorefrontSpacing;
            Assert.That(NeonDensityPolicy.SignageSpacing(high, 22f),
                Is.LessThan(high));
            Assert.That(NeonDensityPolicy.SignageSpacing(high, 3f),
                Is.EqualTo(high * 1.6f).Within(0.001f));
            Assert.That(NeonDensityPolicy.SignageSpacing(high, 1000f),
                Is.EqualTo(high * 0.7f).Within(0.001f));
            // Unknown density keeps the tier budget untouched.
            Assert.That(NeonDensityPolicy.SignageSpacing(high, 0f),
                Is.EqualTo(high));
            Assert.That(NeonDensityPolicy.SignageSpacing(high, -1f),
                Is.EqualTo(high));
        }

        [Test]
        public void BillboardSizesAreOrdered()
        {
            Assert.That(NeonBillboardBuilder.Dimensions(
                NeonBillboardBuilder.Size.Large).x,
                Is.GreaterThan(NeonBillboardBuilder.Dimensions(
                    NeonBillboardBuilder.Size.Small).x));
        }
    }
}
