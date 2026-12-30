using Afareet.Rendering;
using Afareet.Rendering.GradePerf;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class GradePerfGuardrailTests
    {
        [Test]
        public void FrameBudgetsAre30And60()
        {
            Assert.That(FpsGuardrailPolicy.FrameBudgetMs(60),
                Is.EqualTo(16.667f).Within(0.01f));
            Assert.That(FpsGuardrailPolicy.FrameBudgetMs(30),
                Is.EqualTo(33.333f).Within(0.01f));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => FpsGuardrailPolicy.FrameBudgetMs(45));
        }

        [Test]
        public void DegradesOnlyWhenSustainedOrSevere()
        {
            // 20 ms p95 at 60 FPS target, just started: hold.
            Assert.That(FpsGuardrailPolicy.Evaluate(20f, 60, 0, 0.5f, 0f, 10f),
                Is.EqualTo(GuardrailAction.Hold));
            // Sustained 3 s over budget: degrade one step.
            Assert.That(FpsGuardrailPolicy.Evaluate(20f, 60, 0, 3.5f, 0f, 10f),
                Is.EqualTo(GuardrailAction.DegradeStep));
            // Severe (30 ms at 60 target): degrade immediately.
            Assert.That(FpsGuardrailPolicy.Evaluate(30f, 60, 0, 0f, 0f, 0f),
                Is.EqualTo(GuardrailAction.DegradeStep));
            // Same 20 ms is fine at the 30 FPS target.
            Assert.That(FpsGuardrailPolicy.Evaluate(20f, 30, 0, 10f, 0f, 10f),
                Is.EqualTo(GuardrailAction.Hold));
            // Ladder exhausted: escalate to tier step.
            Assert.That(FpsGuardrailPolicy.Evaluate(
                    25f, 60, FpsGuardrailPolicy.MaxStep, 5f, 0f, 10f),
                Is.EqualTo(GuardrailAction.EscalateToTierStep));
        }

        [Test]
        public void RecoversSlowlyWithHeadroom()
        {
            // 10 ms p95 at 60 target but only 5 s of headroom: hold.
            Assert.That(FpsGuardrailPolicy.Evaluate(10f, 60, 2, 0f, 5f, 10f),
                Is.EqualTo(GuardrailAction.Hold));
            Assert.That(FpsGuardrailPolicy.Evaluate(10f, 60, 2, 0f, 12f, 10f),
                Is.EqualTo(GuardrailAction.RecoverStep));
            // Nothing to recover at step 0.
            Assert.That(FpsGuardrailPolicy.Evaluate(10f, 60, 0, 0f, 12f, 10f),
                Is.EqualTo(GuardrailAction.Hold));
        }

        [Test]
        public void LadderShedsLeastVisibleFirstAndKeepsGrade()
        {
            var high = PerfBudgetPolicy.ForTier(MobileRenderTier.High);
            var step2 = FpsGuardrailPolicy.ApplyStep(high, 2);
            Assert.That(step2.BloomBlurIterations,
                Is.EqualTo(high.BloomBlurIterations - 1));
            Assert.That(step2.MaxVolumetricCones,
                Is.EqualTo(high.MaxVolumetricCones));

            var step4 = FpsGuardrailPolicy.ApplyStep(high, 4);
            Assert.That(step4.MaxVolumetricCones,
                Is.EqualTo(high.MaxVolumetricCones / 2));
            Assert.That(step4.RainMaxParticles,
                Is.EqualTo(high.RainMaxParticles / 2));
            Assert.That(step4.ReflectionUpdateEveryNFrames,
                Is.GreaterThanOrEqualTo(2));

            foreach (var step in new[] { 1, 2, 3, 4, 5, 6 })
                Assert.That(FpsGuardrailPolicy.ApplyStep(high, step)
                    .CompositeGradeAlwaysOn, Is.True, "step " + step);

            var foldIn = NightGradePolicy.FoldInFor(
                MobileRenderTier.High, "cairo_night", false, true);
            Assert.That(FpsGuardrailPolicy.EffectiveGrain(foldIn, 0),
                Is.GreaterThan(0f));
            Assert.That(FpsGuardrailPolicy.EffectiveGrain(foldIn, 1),
                Is.EqualTo(0f));
            Assert.That(FpsGuardrailPolicy.EffectiveChromaticAberration(foldIn, 1),
                Is.False);
        }

        [Test]
        public void SingleOwnerDecision()
        {
            Assert.That(PostOwnershipPolicy.Decide(1, 0).IsClean, Is.True);
            var stacked = PostOwnershipPolicy.Decide(1, 1);
            Assert.That(stacked.DisableLegacyAdvanced, Is.True);
            Assert.That(stacked.DuplicateOwnersToDisable, Is.EqualTo(0));
            var duplicated = PostOwnershipPolicy.Decide(3, 0);
            Assert.That(duplicated.DuplicateOwnersToDisable, Is.EqualTo(2));
            Assert.That(PostOwnershipPolicy.Decide(0, 0).OwnerMissing, Is.True);
        }

        [Test]
        public void ConceptGapsAreHonestPerTier()
        {
            foreach (var id in NightGradePolicy.StageIds)
            {
                var low = ConceptAcceptancePolicy.Evaluate(id, MobileRenderTier.Low);
                Assert.That(low.GradeOk, Is.True, id + " Low grade");
                Assert.That(low.BloomOk, Is.False, id + " Low bloom gap");
                Assert.That(low.GapCount, Is.GreaterThan(0), id + " Low gaps listed");

                var high = ConceptAcceptancePolicy.Evaluate(id, MobileRenderTier.High);
                Assert.That(high.GapCount, Is.EqualTo(0), id + " High budget-sufficient");
                Assert.That(ConceptAcceptancePolicy.HudSupportOk(id, MobileRenderTier.High),
                    Is.True, id + " HUD support");
            }
            // Giza is dry by design: Low has no wet-reflection gap there.
            Assert.That(ConceptAcceptancePolicy.Evaluate(
                NightGradePolicy.GizaId, MobileRenderTier.Low).WetReflectionsOk,
                Is.True);
            Assert.That(ConceptAcceptancePolicy.Evaluate(
                NightGradePolicy.NileCornicheId, MobileRenderTier.Low)
                .WetReflectionsOk, Is.False);
        }

        [Test]
        public void BloomHeadroomRejectsBlownEmissives()
        {
            Assert.That(ConceptAcceptancePolicy.BloomHeadroomOk(
                NightGradePolicy.CairoNightId, 3.4f), Is.True);
            Assert.That(ConceptAcceptancePolicy.BloomHeadroomOk(
                NightGradePolicy.CairoNightId, 6.0f), Is.False);
            foreach (var id in NightGradePolicy.StageIds)
            {
                var target = ConceptAcceptancePolicy.TargetForStage(id);
                Assert.That(ConceptAcceptancePolicy.BloomHeadroomOk(
                    id, target.MaxEmissiveIntensity), Is.True, id);
                // Fog stays in the teal-blue family, density sane.
                Assert.That(target.FogB, Is.GreaterThan(target.FogG), id);
                Assert.That(target.FogG, Is.GreaterThan(target.FogR), id);
                Assert.That(target.FogDensity, Is.InRange(0.0015f, 0.006f), id);
            }
        }
    }
}
