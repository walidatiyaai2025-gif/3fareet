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
            // Authored lamps run 3.4 intensity, start line 4.2.
            Assert.That(
                CairoNightLightingPolicy.HierarchyIsOrdered(
                    CairoNightLightingPolicy.Hierarchy,
                    CairoNightLightingPolicy.StreetLampIntensity),
                Is.True);
        }

        [Test]
        public void HierarchyStaysReadableNotPitchBlack()
        {
            // Regression guard for the first device video: equator ambient
            // luminance was ~0.07 and facades rendered near black. Floors
            // below keep a 0.23-albedo facade visibly modelled at night.
            var h = CairoNightLightingPolicy.Hierarchy;
            Assert.That(CairoNightLightingPolicy.Luminance(h.AmbientEquatorR, h.AmbientEquatorG, h.AmbientEquatorB),
                Is.GreaterThan(0.20f), "equator fill must read on vertical facades");
            Assert.That(CairoNightLightingPolicy.Luminance(h.AmbientGroundR, h.AmbientGroundG, h.AmbientGroundB),
                Is.GreaterThan(0.08f), "warm ground bounce must lift road/kerbs");
            Assert.That(h.MoonIntensity, Is.GreaterThan(1.3f));
            Assert.That(h.FogDensity, Is.LessThan(0.0055f), "G95 layered fog hazes, silhouettes stay readable (AtmosphereG95Tests)");
            Assert.That(CairoNightLightingPolicy.Luminance(h.FogR, h.FogG, h.FogB),
                Is.GreaterThan(0.08f), "fog colour is city glow, not black");
            Assert.That(CairoNightLightingPolicy.Luminance(h.SkyR, h.SkyG, h.SkyB),
                Is.GreaterThan(0.05f), "night sky must not clear to pitch black");
            Assert.That(CairoNightLightingPolicy.StreetLampRangeMeters, Is.GreaterThan(12f),
                "lamp pools must overlap along the road");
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

            Assert.That(selected.Count, Is.EqualTo(8));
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
