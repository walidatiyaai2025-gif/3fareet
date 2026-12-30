using Afareet.Vehicle.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.Vehicle
{
    /// <summary>Neon-night car presentation policy: tier gating, rear
    /// readability, underglow persistence helpers, reduced motion.</summary>
    public sealed class PresentationPolicyTests
    {
        [Test]
        public void TierGating_LowShedsLuxuriesButKeepsGloss()
        {
            Assert.That(CarPresentationPolicy.RivalRigBudget(0), Is.EqualTo(0));
            Assert.That(CarPresentationPolicy.RivalRigBudget(1), Is.EqualTo(3));
            Assert.That(CarPresentationPolicy.RivalRigBudget(2), Is.EqualTo(6));
            Assert.That(CarPresentationPolicy.RivalRigBudget(99), Is.EqualTo(6));
            Assert.That(CarPresentationPolicy.UnderglowPulses(0), Is.False);
            Assert.That(CarPresentationPolicy.UnderglowPulses(2), Is.True);
            Assert.That(CarPresentationPolicy.ExhaustLayers(0), Is.EqualTo(1));
            Assert.That(CarPresentationPolicy.ExhaustLayers(1), Is.EqualTo(2));
            Assert.That(CarPresentationPolicy.PaintFlakeStrength(0), Is.EqualTo(0f));
            // Even Low keeps clearcoat so paint never reads as a matte slab.
            Assert.That(CarPresentationPolicy.ClearcoatStrength(0), Is.GreaterThan(0.4f));
            Assert.That(CarPresentationPolicy.ConesAllowed(0, true), Is.False);
            Assert.That(CarPresentationPolicy.ConesAllowed(1, true), Is.True);
            Assert.That(CarPresentationPolicy.ConesAllowed(1, false), Is.False);
            Assert.That(CarPresentationPolicy.ConesAllowed(2, false), Is.True);
        }

        [Test]
        public void Underglow_PulseIsSubtleAndReducedMotionIsSteady()
        {
            for (var t = 0f; t < 10f; t += 0.13f)
            {
                var v = CarPresentationPolicy.UnderglowIntensity(t, 2, false);
                Assert.That(v, Is.InRange(0.42f, 0.46f)); // soft pool, 0.44 base ±4%
                Assert.That(CarPresentationPolicy.UnderglowIntensity(t, 2, true),
                    Is.EqualTo(0.44f).Within(0.0001f));
                Assert.That(CarPresentationPolicy.UnderglowIntensity(t, 0, false),
                    Is.EqualTo(0.44f).Within(0.0001f));
            }
        }

        [Test]
        public void Underglow_HeightFadeDetachesInAir()
        {
            Assert.That(CarPresentationPolicy.UnderglowHeightFade(0f), Is.EqualTo(1f));
            Assert.That(CarPresentationPolicy.UnderglowHeightFade(2.2f), Is.EqualTo(0f).Within(0.001f));
            Assert.That(CarPresentationPolicy.UnderglowHeightFade(float.NaN), Is.EqualTo(1f));
        }

        [Test]
        public void RearReadability_BrakeTriplesTaillight()
        {
            // Concept running bar is already dominant; braking doubles it.
            Assert.That(CarPresentationPolicy.TaillightIntensity(false),
                Is.GreaterThan(1.4f));
            Assert.That(CarPresentationPolicy.TaillightIntensity(true),
                Is.GreaterThan(CarPresentationPolicy.TaillightIntensity(false) * 2f));
            Assert.That(CarPresentationPolicy.SpoilerEdgeIntensity(false),
                Is.LessThan(0.5f)); // dim gold line, not a neon strip
            Assert.That(CarPresentationPolicy.BrakeGlowAlpha(true),
                Is.GreaterThan(CarPresentationPolicy.BrakeGlowAlpha(false)));
            Assert.That(CarPresentationPolicy.IsBraking(true, 0f, 0f), Is.True);
            Assert.That(CarPresentationPolicy.IsBraking(false, 80f, -1f), Is.True);
            Assert.That(CarPresentationPolicy.IsBraking(false, 80f, 1f), Is.False);
        }

        [Test]
        public void ReverseLight_OnlyWhenReversing()
        {
            Assert.That(CarPresentationPolicy.ReverseLightAlpha(-10f, 0f), Is.GreaterThan(0f));
            Assert.That(CarPresentationPolicy.ReverseLightAlpha(0f, -1f), Is.GreaterThan(0f));
            Assert.That(CarPresentationPolicy.ReverseLightAlpha(60f, -1f), Is.EqualTo(0f));
            Assert.That(CarPresentationPolicy.ReverseLightAlpha(60f, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void ExhaustFlame_NitroOnlyAndLayeredColours()
        {
            Assert.That(CarPresentationPolicy.ExhaustFlameScale(false, 200f), Is.EqualTo(0f));
            Assert.That(CarPresentationPolicy.ExhaustFlameScale(true, 0f),
                Is.EqualTo(0.34f).Within(0.0001f)); // small nitro-only flame
            Assert.That(CarPresentationPolicy.ExhaustFlameScale(true, 220f),
                Is.InRange(0.42f, 0.50f));
            var core = CarPresentationPolicy.ExhaustFlameColor(0f);
            var outer = CarPresentationPolicy.ExhaustFlameColor(1f);
            // Single violet hue family (no blue/orange rainbow stack).
            Assert.That(core.b, Is.GreaterThan(core.r));
            Assert.That(outer.b, Is.GreaterThan(outer.r));
            Assert.That(outer.r, Is.GreaterThan(outer.g));
        }

        [Test]
        public void SpeedLines_ReducedMotionAndLowTierForceOff()
        {
            Assert.That(CarPresentationPolicy.SpeedLineAlpha(240f, true, 2, true),
                Is.EqualTo(0f));
            Assert.That(CarPresentationPolicy.SpeedLineAlpha(240f, true, 0, false),
                Is.EqualTo(0f));
            Assert.That(CarPresentationPolicy.SpeedLineAlpha(60f, false, 2, false),
                Is.EqualTo(0f));
            var full = CarPresentationPolicy.SpeedLineAlpha(240f, false, 2, false);
            Assert.That(full, Is.InRange(0.28f, 0.32f)); // restrained cap
            Assert.That(CarPresentationPolicy.SpeedLineAlpha(130f, false, 2, false),
                Is.EqualTo(0f)); // no streaks at city speed, HUD stays clean
            var nitroFloor = CarPresentationPolicy.SpeedLineAlpha(80f, true, 2, false);
            Assert.That(nitroFloor, Is.InRange(0.05f, 0.1f));
            Assert.That(CarPresentationPolicy.SpeedLineAlpha(220f, false, 1, false),
                Is.LessThan(full));
        }

        [Test]
        public void UnderglowPalette_IndexWrapsAndNamesMatch()
        {
            Assert.That(UnderglowSettings.Palette.Length,
                Is.EqualTo(UnderglowSettings.PaletteNames.Length));
            Assert.That(UnderglowSettings.NormalizeIndex(-1),
                Is.EqualTo(UnderglowSettings.Palette.Length - 1));
            Assert.That(UnderglowSettings.NormalizeIndex(UnderglowSettings.Palette.Length),
                Is.EqualTo(0));
            foreach (var colour in UnderglowSettings.Palette)
                Assert.That(colour.maxColorComponent, Is.GreaterThan(0.5f),
                    "every underglow colour must read at night");
        }

        [Test]
        public void ConceptPalette_DeepPurpleGoldVioletPool()
        {
            var paint = CarPresentationPolicy.HeroPaint;
            Assert.That(paint.b, Is.GreaterThan(paint.r * 2f)); // violet, not magenta
            Assert.That(paint.g, Is.LessThan(0.10f));
            // Bright enough to read purple at night (was 0.40 max and
            // rendered as a blue/black silhouette on device).
            Assert.That(paint.maxColorComponent, Is.InRange(0.65f, 0.80f));
            Assert.That(paint.r, Is.GreaterThan(0.28f));
            foreach (var gold in new[]
            {
                CarPresentationPolicy.GoldAccent, CarPresentationPolicy.GoldRim,
            })
            {
                Assert.That(gold.r, Is.GreaterThan(gold.g));
                Assert.That(gold.g, Is.GreaterThan(gold.b)); // warm gold, never chrome/grey
            }
            var glow = CarPresentationPolicy.HeroUnderglow;
            Assert.That(glow.b, Is.InRange(0.85f, 0.95f)); // violet, not neon-saturated
            Assert.That(glow.r, Is.GreaterThan(glow.g * 2f)); // violet pool, not cyan
            // First-run default is the concept violet; cyan stays a choice.
            Assert.That(UnderglowSettings.Palette[UnderglowSettings.DefaultIndex],
                Is.EqualTo(glow));
            // Hero pool spills wider/longer and brighter than any rival's.
            Assert.That(CarPresentationPolicy.UnderglowPoolSize(true).x,
                Is.GreaterThan(CarPresentationPolicy.UnderglowPoolSize(false).x));
            Assert.That(CarPresentationPolicy.UnderglowPoolSize(true).y,
                Is.GreaterThan(CarPresentationPolicy.UnderglowPoolSize(false).y));
            Assert.That(CarPresentationPolicy.UnderglowCarScale(false), Is.LessThan(1f));
            // Only the stock hero paint is recoloured to the concept.
            Assert.That(CarPresentationPolicy.IsDefaultHeroPaint(
                CarPresentationPolicy.FactoryHeroPaint), Is.True);
            Assert.That(CarPresentationPolicy.IsDefaultHeroPaint(
                new Color(0.015f, 0.28f, 0.36f)), Is.False); // spirit livery kept
        }

        [Test]
        public void Hero95_SculptMaterialAndExhaustValues()
        {
            // Smoothing groups + loft subdivision tier gating.
            Assert.That(CarPresentationPolicy.SmoothingAngleDegrees,
                Is.InRange(35f, 50f));
            Assert.That(CarPresentationPolicy.LoftSubdivisions(2), Is.EqualTo(1));
            Assert.That(CarPresentationPolicy.LoftSubdivisions(1), Is.EqualTo(1));
            Assert.That(CarPresentationPolicy.LoftSubdivisions(0), Is.EqualTo(0));
            // Clearcoat purple + brushed gold + dark glass canopy.
            Assert.That(CarPresentationPolicy.PaintSmoothness, Is.GreaterThan(0.9f));
            Assert.That(CarPresentationPolicy.PaintEnvReflection, Is.InRange(1.0f, 1.3f));
            // Night readability: low metallic + emission/rim floor.
            Assert.That(CarPresentationPolicy.PaintMetallic, Is.LessThan(0.2f));
            Assert.That(CarPresentationPolicy.PaintEmission, Is.InRange(0.08f, 0.25f));
            Assert.That(CarPresentationPolicy.PaintRimStrength, Is.InRange(0.3f, 0.8f));
            Assert.That(CarPresentationPolicy.GoldMetallic, Is.EqualTo(1f));
            Assert.That(CarPresentationPolicy.GoldSmoothness, Is.InRange(0.8f, 0.92f));
            Assert.That(CarPresentationPolicy.GlassCanopy.maxColorComponent,
                Is.LessThan(0.14f));
            Assert.That(CarPresentationPolicy.GlassEnvReflection, Is.GreaterThan(1.3f));
            // Exhaust: heat glow is nitro-only and capped; no standing orb.
            Assert.That(CarPresentationPolicy.ExhaustHeatAlpha(false, 1f), Is.EqualTo(0f));
            Assert.That(CarPresentationPolicy.ExhaustHeatAlpha(true, 1f),
                Is.InRange(0.2f, 0.4f));
            Assert.That(CarPresentationPolicy.ExhaustTipGlowSize, Is.LessThan(0.14f));
            Assert.That(CarPresentationPolicy.NitroGlowMaxIntensity, Is.LessThan(3f));
            // Underglow pool is subtle: footprint and base intensity capped.
            Assert.That(CarPresentationPolicy.UnderglowPoolSize(true).x,
                Is.LessThanOrEqualTo(3.0f));
            Assert.That(CarPresentationPolicy.UnderglowIntensity(0f, 0, false),
                Is.LessThan(0.7f));
            // Factory-paint match must equal CarFactory's hero paint
            // (.30,.06,.62) or the concept swap silently never applies.
            Assert.That(CarPresentationPolicy.FactoryHeroPaint.r,
                Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(CarPresentationPolicy.IsDefaultHeroPaint(
                new Color(0.30f, 0.06f, 0.62f)), Is.True);
        }

        [Test]
        public void Trails_FaintShortAndRivalsBelowHero()
        {
            // Additive ribbons: alpha/time/width capped, rivals fainter.
            Assert.That(CarPresentationPolicy.HeroTrailAlpha, Is.InRange(0.2f, 0.45f));
            Assert.That(CarPresentationPolicy.RivalTrailAlpha,
                Is.LessThan(CarPresentationPolicy.HeroTrailAlpha));
            Assert.That(CarPresentationPolicy.HeroTrailTime, Is.LessThan(0.4f));
            Assert.That(CarPresentationPolicy.RivalTrailTime,
                Is.LessThan(CarPresentationPolicy.HeroTrailTime));
            Assert.That(CarPresentationPolicy.RivalTrailWidth,
                Is.LessThan(CarPresentationPolicy.HeroTrailWidth));
            Assert.That(CarPresentationPolicy.NitroGlowMaxIntensity, Is.LessThan(2f));
        }

        [Test]
        public void RigAnchors_RearPartsSitBehindCentre()
        {
            Assert.That(CarPresentationRig.TailBarPosition.z, Is.LessThan(-2f));
            Assert.That(CarPresentationRig.SpoilerEdgePosition.y,
                Is.GreaterThan(CarPresentationRig.TailBarPosition.y));
            Assert.That(CarPresentationRig.ExhaustLeft.x,
                Is.EqualTo(-CarPresentationRig.ExhaustRight.x).Within(0.0001f));
        }
    }
}
