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
        public static readonly Color HeroPaint = new Color(0.13f, 0.01f, 0.34f);
        public static readonly Color GoldAccent = new Color(0.83f, 0.55f, 0.13f);
        public static readonly Color GoldRim = new Color(0.62f, 0.42f, 0.14f);
        public static readonly Color HeroUnderglow = new Color(0.48f, 0.10f, 1f);

        /// <summary>CarFactory's stock hero paint. The pass swaps exactly
        /// this (or its own fallback) for <see cref="HeroPaint"/> so an
        /// equipped/custom livery is never recoloured.</summary>
        public static readonly Color FactoryHeroPaint = new Color(0.15f, 0.015f, 0.36f);

        public static bool IsDefaultHeroPaint(Color paint) =>
            Mathf.Abs(paint.r - FactoryHeroPaint.r) < 0.03f &&
            Mathf.Abs(paint.g - FactoryHeroPaint.g) < 0.03f &&
            Mathf.Abs(paint.b - FactoryHeroPaint.b) < 0.03f;

        /// <summary>Underglow pool footprint (width, length) in metres.
        /// Concept pool spills well past the sills and trails behind the
        /// rear bumper on the wet road; rivals stay tighter/dimmer so the
        /// hero pool is the one the eye lands on.</summary>
        public static Vector2 UnderglowPoolSize(bool isHero) =>
            isHero ? new Vector2(4.0f, 6.2f) : new Vector2(3.4f, 5.2f);

        public static float UnderglowCarScale(bool isHero) => isHero ? 1f : 0.7f;

        /// <summary>Spoiler edge-light multiplier: a dim gold line on the
        /// concept car, not a neon strip competing with the taillight bar.</summary>
        public static float SpoilerEdgeIntensity(bool braking) => braking ? 0.6f : 0.35f;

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
        /// <summary>Steady concept pool: strong base with only a ±6%
        /// breathing pulse (~0.45 Hz) so the wet-asphalt pool reads as
        /// light, not as a blinking effect. Reduced motion / Low = steady.</summary>
        public static float UnderglowIntensity(float timeSeconds, int tier, bool reducedMotion)
        {
            const float baseIntensity = 1.0f;
            if (reducedMotion || !UnderglowPulses(tier)) return baseIntensity;
            return baseIntensity * (1f + 0.06f * Mathf.Sin(timeSeconds * 2.83f));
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
        public static float TaillightIntensity(bool braking) => braking ? 3.4f : 1.6f;

        /// <summary>Brake glow-quad alpha (additive halo over the bar).</summary>
        public static float BrakeGlowAlpha(bool braking) => braking ? 0.75f : 0.3f;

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
            var speedStretch = Mathf.Clamp01(Mathf.Abs(speedKph) / 220f) * 0.3f;
            return 0.85f + speedStretch;
        }

        /// <summary>Core colour (near-white blue) to outer colour (orange)
        /// blend for the layered flame cones; t=0 core, t=1 outer shell.</summary>
        public static Color ExhaustFlameColor(float t)
        {
            var core = new Color(0.55f, 0.8f, 1f);
            var outer = new Color(1f, 0.42f, 0.08f);
            return Color.Lerp(core, outer, Mathf.Clamp01(t));
        }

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
