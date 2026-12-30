using UnityEngine;

namespace Afareet.Vehicle.Polish
{
    /// <summary>
    /// Pure accumulated-damage model: impacts add damage with diminishing
    /// returns near the cap, light taps below the threshold are free (kerb
    /// kisses must not smoke), and the visual readouts (smoke rate, paint
    /// darkening, scratch-decal count, headlight flicker) are monotone
    /// functions of the same 0..1 value so they can never disagree.
    /// Repair is a full reset — restart/repair returns a clean car.
    /// </summary>
    public static class VehicleDamagePolicy
    {
        public const float FreeImpactSpeedMps = 5f;
        public const float HeavyImpactSpeedMps = 18f;
        public const int MaxScratches = 6;

        private static float Clean(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        /// <summary>Damage added by one impact at the current damage level.
        /// A heavy hit from clean adds ~0.34; the same hit at 90% damage
        /// adds almost nothing (already wrecked).</summary>
        public static float DamageForImpact(float impactSpeedMps, float currentDamage01)
        {
            var speed = Clean(impactSpeedMps);
            if (speed < FreeImpactSpeedMps) return 0f;
            var severity = Mathf.Clamp01(
                (speed - FreeImpactSpeedMps) / (HeavyImpactSpeedMps - FreeImpactSpeedMps));
            var headroom = 1f - Mathf.Clamp01(Clean(currentDamage01));
            return (0.05f + 0.32f * severity * severity) * headroom;
        }

        public static float Accumulate(float currentDamage01, float impactSpeedMps) =>
            Mathf.Clamp01(Mathf.Clamp01(Clean(currentDamage01)) +
                          DamageForImpact(impactSpeedMps, currentDamage01));

        /// <summary>Engine smoke emission (particles/sec). Silent below 35%
        /// damage, wispy grey mid-range, dense dark plume near wrecked.</summary>
        public static float SmokeRatePerSecond(float damage01)
        {
            var d = Mathf.Clamp01(Clean(damage01));
            if (d < 0.35f) return 0f;
            var t = (d - 0.35f) / 0.65f;
            return 4f + 30f * t * t;
        }

        /// <summary>Smoke darkness 0 (light grey) .. 1 (near black).</summary>
        public static float SmokeDarkness(float damage01)
        {
            var d = Mathf.Clamp01(Clean(damage01));
            return Mathf.Clamp01((d - 0.35f) / 0.65f);
        }

        /// <summary>Paint darkening multiplier applied via material property
        /// block colour (1 = factory paint, 0.55 = scorched/dulled).</summary>
        public static float PaintDarkening(float damage01) =>
            1f - 0.45f * Mathf.Clamp01(Clean(damage01));

        /// <summary>How many scratch decals are visible at this damage.</summary>
        public static int ScratchCount(float damage01)
        {
            var d = Mathf.Clamp01(Clean(damage01));
            if (d < 0.12f) return 0;
            return Mathf.Min(MaxScratches,
                1 + Mathf.FloorToInt((d - 0.12f) / 0.88f * MaxScratches));
        }

        /// <summary>Headlight flicker depth 0..1 at high damage (the pool /
        /// cone intensity dips irregularly when the car is nearly wrecked).</summary>
        public static float HeadlightFlicker(float damage01) =>
            Mathf.Clamp01((Mathf.Clamp01(Clean(damage01)) - 0.7f) / 0.3f) * 0.55f;

        /// <summary>Night-stage headlight pool strength by stage id. All
        /// current stages run at night/dusk; Giza is the brightest (dusk
        /// desert) so pools are subtler there. Unknown ids default to a
        /// mid night value rather than disappearing.</summary>
        public static float HeadlightPoolStrength(string stageId)
        {
            switch (stageId)
            {
                case "cairo_night": return 1f;
                case "downtown": return 0.95f;
                case "nile_corniche": return 0.9f;
                case "ring_road": return 0.85f;
                case "giza": return 0.55f;
                default: return 0.8f;
            }
        }

        /// <summary>Pool length grows slightly with speed (aim further ahead
        /// at pace), width stays road-lane sized.</summary>
        public static float HeadlightPoolLength(float speedKph) =>
            9f + Mathf.Clamp01(Mathf.Abs(Clean(speedKph)) / 170f) * 5f;
    }
}
