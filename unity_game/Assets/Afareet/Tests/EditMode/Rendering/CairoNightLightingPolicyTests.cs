using System.Collections.Generic;
using Afareet.Rendering;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class CairoNightLightingPolicyTests
    {
        [Test]
        public void HierarchyOrdersBrightPracticalAboveMoonAboveAmbient()
        {
            // Authored lamps run ~2.2 intensity, start line 4.2.
            Assert.That(
                CairoNightLightingPolicy.HierarchyIsOrdered(CairoNightLightingPolicy.Hierarchy, 2.2f),
                Is.True);
        }

        [Test]
        public void BudgetsAreMonotonicAndPixelCapNeverExceedsEnabledCap()
        {
            var low = CairoNightLightingPolicy.BudgetFor(MobileRenderTier.Low);
            var mid = CairoNightLightingPolicy.BudgetFor(MobileRenderTier.Mid);
            var high = CairoNightLightingPolicy.BudgetFor(MobileRenderTier.High);
            Assert.That(low.MaxEnabled, Is.LessThan(mid.MaxEnabled));
            Assert.That(mid.MaxEnabled, Is.LessThan(high.MaxEnabled));
            Assert.That(low.MaxPixel, Is.LessThanOrEqualTo(low.MaxEnabled));
            Assert.That(mid.MaxPixel, Is.LessThanOrEqualTo(mid.MaxEnabled));
            Assert.That(high.MaxPixel, Is.LessThanOrEqualTo(high.MaxEnabled));
            Assert.That(low.CullDistanceMeters, Is.LessThan(mid.CullDistanceMeters));
            Assert.That(mid.CullDistanceMeters, Is.LessThan(high.CullDistanceMeters));
        }

        [Test]
        public void SelectionCapsCountAndCullsFarPracticals()
        {
            var candidates = new List<PracticalLightCandidate>();
            for (var i = 0; i < 20; i++)
                candidates.Add(new PracticalLightCandidate((ulong)i, 5f + i, 2.2f, 8f));
            candidates.Add(new PracticalLightCandidate(99UL, 500f, 4.2f, 9f));

            var selected = CairoNightLightingPolicy.SelectEnabled(
                candidates, CairoNightLightingPolicy.BudgetFor(MobileRenderTier.Low));

            Assert.That(selected.Count, Is.EqualTo(6));
            Assert.That(selected.Contains(99UL), Is.False);
            Assert.That(selected[0], Is.EqualTo(0UL));
        }

        [Test]
        public void SelectionPrefersStrongNearPracticalOverWeakFarOne()
        {
            var candidates = new List<PracticalLightCandidate>
            {
                new PracticalLightCandidate(1UL, 40f, 0.5f, 8f),
                new PracticalLightCandidate(2UL, 6f, 4.2f, 9f)
            };
            var selected = CairoNightLightingPolicy.SelectEnabled(
                candidates, new PracticalLightBudget(1, 1, 80f));
            Assert.That(selected, Is.EqualTo(new[] { 2UL }));
        }

        [Test]
        public void SelectionTieBreaksDeterministicallyById()
        {
            var candidates = new List<PracticalLightCandidate>
            {
                new PracticalLightCandidate(7UL, 10f, 2f, 8f),
                new PracticalLightCandidate(3UL, 10f, 2f, 8f)
            };
            var selected = CairoNightLightingPolicy.SelectEnabled(
                candidates, new PracticalLightBudget(2, 1, 80f));
            Assert.That(selected, Is.EqualTo(new[] { 3UL, 7UL }));
        }

        [Test]
        public void BrokenCandidatesNeverWinBudget()
        {
            var candidates = new List<PracticalLightCandidate>
            {
                new PracticalLightCandidate(1UL, float.NaN, 99f, 20f),
                new PracticalLightCandidate(2UL, 5f, float.PositiveInfinity, 20f),
                new PracticalLightCandidate(3UL, 5f, 2f, 8f)
            };
            var selected = CairoNightLightingPolicy.SelectEnabled(
                candidates, new PracticalLightBudget(3, 1, 80f));
            Assert.That(selected, Is.EqualTo(new[] { 3UL }));
        }

        [Test]
        public void ContactShadowIsDarkestAtGroundAndFadesWithHeight()
        {
            Assert.That(CairoNightLightingPolicy.ContactShadowAlpha(0f),
                Is.EqualTo(CairoNightLightingPolicy.ContactShadowBaseAlpha).Within(0.0001f));
            Assert.That(CairoNightLightingPolicy.ContactShadowAlpha(1f),
                Is.LessThan(CairoNightLightingPolicy.ContactShadowAlpha(0f)));
            Assert.That(CairoNightLightingPolicy.ContactShadowAlpha(99f), Is.EqualTo(0f));
            Assert.That(CairoNightLightingPolicy.ContactShadowAlpha(float.NaN), Is.EqualTo(0f));
        }

        [Test]
        public void ContactShadowSpreadsWithHeightAndClamps()
        {
            Assert.That(CairoNightLightingPolicy.ContactShadowScale(0f),
                Is.EqualTo(CairoNightLightingPolicy.ContactShadowBaseScale).Within(0.0001f));
            Assert.That(CairoNightLightingPolicy.ContactShadowScale(1f),
                Is.GreaterThan(CairoNightLightingPolicy.ContactShadowScale(0f)));
            Assert.That(CairoNightLightingPolicy.ContactShadowScale(99f),
                Is.EqualTo(CairoNightLightingPolicy.ContactShadowMaxScale).Within(0.0001f));
            Assert.That(CairoNightLightingPolicy.ContactShadowScale(-5f),
                Is.EqualTo(CairoNightLightingPolicy.ContactShadowBaseScale).Within(0.0001f));
        }
    }
}
