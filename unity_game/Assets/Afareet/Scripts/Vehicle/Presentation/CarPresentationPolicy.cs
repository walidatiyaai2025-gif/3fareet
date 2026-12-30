using UnityEngine;

namespace Afareet.Vehicle.Presentation
{
    /// <summary>
    /// Pure policy for the neon-night car presentation layer (original
    /// content; quality bar is "glossy night street racer", no third-party
    /// assets/branding). All numbers live here so EditMode tests can pin
    /// tier gating, brake/reverse readability and reduced-motion behaviour
    /// without a scene. Tiers match VehicleVfxBudgetPolicy: 0 Low, 1 Mid,
    /// 2 High (QualityTierBridge.VfxTier).
    /// </summary>
    public static class CarPresentationPolicy
    {
        public const int TierLow = 0;
        public const int TierMid = 1;
        public const int TierHigh = 2;

        public static int ClampTier(int tier) => Mathf.Clamp(tier, TierLow, TierHigh);

        // ---- concept palette (Walid's 100% target image) -----------------
        // Glossy deep-violet hero, metallic gold roof/accents/rims, violet
        // underglow pool on wet asphalt, dominant red taillight bar.
        // Original palette sampled from the concept's mood, no third-party
        // livery/branding. Applied only to the default hero; the spirit
        // unlock and rival liveries keep their own colours.
        public static readonly Color HeroPaint = new Color(0.16f, 0.02f, 0.40f);
        public static readonly Color GoldAccent = new Color(0.85f, 0.58f, 0.16f);
        public static readonly Color GoldRim = new Color(0.62f, 0.42f, 0.14f);
        public static readonly Color HeroUnderglow = new Color(0.42f, 0.08f, 0.92f);

        /// <summary>CarFactory's stock hero paint. The pass swaps exactly
        /// this (or its own fallback) for <see cref="HeroPaint"/> so an
        /// equipped/custom livery is never recoloured.</summary>
        public static readonly Color FactoryHeroPaint = new Color(0.21f, 0.045f, 0.44f);

        public static bool IsDefaultHeroPaint(Color paint) =>
            Mathf.Abs(paint.r - FactoryHeroPaint.r) < 0.03f &&
            Mathf.Abs(paint.g - FactoryHeroPaint.g) < 0.03f &&
            Mathf.Abs(paint.b - FactoryHeroPaint.b) < 0.03f;

        /// <summary>Underglow pool footprint (width, length) in metres.
        /// Soft violet pool hugging the car (subtle, not a neon blob);
        /// rivals stay tighter/dimmer so the hero pool is the one the
        /// eye lands on.</summary>
        public static Vector2 UnderglowPoolSize(bool isHero) =>
            isHero ? new Vector2(3.2f, 5.0f) : new Vector2(2.8f, 4.4f);

        public static float UnderglowCarScale(bool isHero) => isHero ? 1f : 0.55f;

        /// <summary>Spoiler edge-light multiplier: a dim gold line on the
        /// concept car, not a neon strip competing with the taillight bar.</summary>
        public static float SpoilerEdgeIntensity(bool braking) => braking ? 0.45f : 0.22f;

        // ---- tier gating -------------------------------------------------
        /// <summary>Rival cars that also get a presentation rig (hero always).</summary>
        public static int RivalRigBudget(int tier) => ClampTier(tier) switch
        {
            TierLow => 0,
            TierMid => 3,
            _ => 6,
        };

        /// <summary>Underglow pulse is a Mid+ luxury; Low keeps a static pool.</summary>
        public static bool UnderglowPulses(int tier) => ClampTier(tier) >= TierMid;

        /// <summary>Volumetric headlight cones from this rig (only used when
        /// the existing HeadlightGlowPass has not claimed the car).</summary>
        public static bool ConesAllowed(int tier, bool isHero) =>
            isHero ? ClampTier(tier) >= TierMid : ClampTier(tier) >= TierHigh;

        /// <summary>Exhaust flame layers per tip: Low 1 (core), Mid/High 2.</summary>
        public static int ExhaustLayers(int tier) => ClampTier(tier) >= TierMid ? 2 : 1;

        /// <summary>Metallic-flake sparkle strength in the clearcoat paint.</summary>
        public static float PaintFlakeStrength(int tier) => ClampTier(tier) switch
        {
            TierLow => 0f,
            TierMid => 0.25f,
            _ => 0.45f,
        };

        /// <summary>Clearcoat lobe strength; even Low keeps gloss so the car
        /// never reads as a matte slab under streetlights.</summary>
        public static float ClearcoatStrength(int tier) => ClampTier(tier) switch
        {
            TierLow => 0.55f,
            TierMid => 0.85f,
            _ => 1f,
        };

        // ---- underglow ---------------------------------------------------
        /// <summary>Steady concept pool: soft base with only a ±4%
        /// breathing pulse (~0.45 Hz) so the wet-asphalt pool reads as
        /// light, not as a blinking effect. Reduced motion / Low = steady.</summary>
        public static float UnderglowIntensity(float timeSeconds, int tier, bool reducedMotion)
        {
            const float baseIntensity = 0.55f;
            if (reducedMotion || !UnderglowPulses(tier)) return baseIntensity;
            return baseIntensity * (1f + 0.04f * Mathf.Sin(timeSeconds * 2.83f));
        }

        /// <summary>Ground-pool fade as the car leaves the ground (jumps):
        /// full at/below 0.25 m, gone by 2.2 m so it never looks glued on.</summary>
        public static float UnderglowHeightFade(float heightAboveGround)
        {
            if (float.IsNaN(heightAboveGround)) return 1f;
            return 1f - Mathf.Clamp01((heightAboveGround - 0.25f) / 1.95f);
        }

        // ---- rear readability (chase cam) --------------------------------
        /// <summary>Taillight-bar emissive multiplier. Running light is
        /// always on at night; braking roughly triples it so the rear
        /// silhouette reads instantly from the chase camera.</summary>
        public static float TaillightIntensity(bool braking) => braking ? 3.2f : 1.45f;

        /// <summary>Brake glow-quad alpha (additive halo over the bar).</summary>
        public static float BrakeGlowAlpha(bool braking) => braking ? 0.45f : 0.16f;

        /// <summary>Reverse lamp alpha: only when actually rolling backwards
        /// or holding reverse throttle at a standstill.</summary>
        public static float ReverseLightAlpha(float speedKph, float throttleInput)
        {
            var rollingBack = speedKph < -1.5f;
            var holdingReverse = throttleInput < -0.05f && speedKph < 2f;
            return rollingBack || holdingReverse ? 0.9f : 0f;
        }

        public static bool IsBraking(bool brakeInput, float speedKph, float throttleInput) =>
            brakeInput || (throttleInput < -0.05f && speedKph > 8f);

        // ---- exhaust flames ----------------------------------------------
        /// <summary>Flame length scale from nitro state. Flicker is added by
        /// the rig; this is the smooth envelope (fast attack, slower decay
        /// handled by the caller's lerp rates).</summary>
        public static float ExhaustFlameScale(bool nitroActive, float speedKph)
        {
            if (!nitroActive) return 0f;
            var speedStretch = Mathf.Clamp01(Mathf.Abs(speedKph) / 220f) * 0.2f;
            return 0.5f + speedStretch;
        }

        /// <summary>Core colour (near-white blue) to outer colour (orange)
        /// blend for the layered flame cones; t=0 core, t=1 outer shell.</summary>
        public static Color ExhaustFlameColor(float t)
        {
            var core = new Color(0.55f, 0.8f, 1f);
            var outer = new Color(1f, 0.42f, 0.08f);
            return Color.Lerp(core, outer, Mathf.Clamp01(t));
        }

        // ---- hero sculpt / material / exhaust (95% wave) -----------------
        /// <summary>Angle (deg) below which adjacent faces share smoothed
        /// normals; sharper creases (shoulder, box edges) stay hard.</summary>
        public const float SmoothingAngleDegrees = 42f;
        /// <summary>Loft subdivision passes per tier: one Catmull-Rom
        /// pass (27 body stations at High) kills slab facets from the
        /// chase cam within the mobile triangle budget; Low stays raw.</summary>
        public static int LoftSubdivisions(int tier) =>
            ClampTier(tier) == TierLow ? 0 : 1;
        // Clearcoat paint / gold / glass material values (factory reads these).
        public const float PaintMetallic = 0.35f;
        public const float PaintSmoothness = 0.96f;
        public const float PaintEnvReflection = 1.5f;
        public const float GoldMetallic = 1f;
        public const float GoldSmoothness = 0.86f;   // brushed gold, not chrome
        public const float GoldEnvReflection = 1.25f;
        public const float GlassSmoothness = 0.98f;
        public const float GlassEnvReflection = 1.6f;
        public static readonly Color GlassCanopy = new Color(0.012f, 0.02f, 0.05f);
        /// <summary>Exhaust tip heat glow: zero off-nitro, capped subtle
        /// on nitro. The old pink/cyan halo orbs are deleted, not dimmed.</summary>
        public static float ExhaustHeatAlpha(bool nitroActive, float blend) =>
            nitroActive ? 0.32f * Mathf.Clamp01(blend) : 0f;
        public const float ExhaustTipGlowSize = 0.11f; // inside the tip bore
        /// <summary>Nitro point-light cap (was 10): a wash, not a floodlight.</summary>
        public const float NitroGlowMaxIntensity = 2.2f;
        public const float NitroGlowRange = 4.5f;

        // ---- speed lines / motion feel -----------------------------------
        /// <summary>Radial streak overlay alpha, deliberately restrained
        /// so the HUD and the road ahead stay clean (concept frame has
        /// almost no streaks). Zero on Low / reduced motion, onsets at
        /// 140 kph, full by 230 kph, small nitro floor, cap 0.32.</summary>
        public static float SpeedLineAlpha(float speedKph, bool nitroActive, int tier, bool reducedMotion)
        {
            if (reducedMotion || ClampTier(tier) == TierLow) return 0f;
            var speed = Mathf.Clamp01((Mathf.Abs(speedKph) - 140f) / 90f);
            var eased = speed * speed * (3f - 2f * speed);
            var floor = nitroActive ? 0.22f : 0f;
            var cap = ClampTier(tier) == TierMid ? 0.24f : 0.32f;
            return Mathf.Max(eased, floor) * cap;
        }

        /// <summary>Streak scroll speed multiplier for the overlay shader.</summary>
        public static float SpeedLineScroll(float speedKph) =>
            0.6f + Mathf.Clamp01(Mathf.Abs(speedKph) / 240f) * 1.8f;
    }
}
