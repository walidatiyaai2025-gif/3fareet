using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-VFX-001/002/003 budget contract.
    ///
    /// Particle / overdraw budget (per car, worst case, all systems live):
    ///   Low : smoke 48 + flame 24 + spray 0 + nitro 16 + impact 24
    ///         + scrape 10 = 122 particles,  96 skid quads
    ///   Mid : smoke 96 + flame 40 + spray 48 + nitro 28 + impact 44
    ///         + scrape 18 = 274 particles, 192 skid quads
    ///   High: smoke 160 + flame 64 + spray 80 + nitro 44 + impact 72
    ///         + scrape 28 = 448 particles, 320 skid quads
    /// Smoke and wet spray are the continuous alpha-blended emitters and the
    /// dominant overdraw cost; their rates are capped here and halved again
    /// under reduced-motion. Nitro flames are small additive stretched
    /// billboards (cheap fill). Skid marks are one pooled mesh (single draw
    /// call). Nitro burst / impact / scrape are bursts or contact-gated.
    /// Spray only emits on wet/rain stages, flames only while nitro burns,
    /// so the true simultaneous worst case is well under the sum.
    /// Tier is an int (0=Low, 1=Mid, 2=High) so this policy stays free of a
    /// Rendering-assembly dependency; the runtime pass maps the render tier /
    /// PlayerPrefs override onto it.
    /// </summary>
    public readonly struct VehicleVfxBudget
    {
        public VehicleVfxBudget(
            int smokeMaxParticles,
            float smokeRatePerSecond,
            int skidMaxSegments,
            float skidLifetimeSeconds,
            int nitroBurstParticles,
            int impactSparkParticles,
            int impactDustParticles,
            int nitroFlameParticles = 0,
            int wetSprayParticles = 0,
            int scrapeSparkParticles = 0)
        {
            SmokeMaxParticles = smokeMaxParticles;
            SmokeRatePerSecond = smokeRatePerSecond;
            SkidMaxSegments = skidMaxSegments;
            SkidLifetimeSeconds = skidLifetimeSeconds;
            NitroBurstParticles = nitroBurstParticles;
            ImpactSparkParticles = impactSparkParticles;
            ImpactDustParticles = impactDustParticles;
            NitroFlameParticles = nitroFlameParticles;
            WetSprayParticles = wetSprayParticles;
            ScrapeSparkParticles = scrapeSparkParticles;
        }

        public int SmokeMaxParticles { get; }
        public float SmokeRatePerSecond { get; }
        public int SkidMaxSegments { get; }
        public float SkidLifetimeSeconds { get; }
        public int NitroBurstParticles { get; }
        public int ImpactSparkParticles { get; }
        public int ImpactDustParticles { get; }
        /// <summary>Continuous nitro exhaust flames (both exhausts combined).</summary>
        public int NitroFlameParticles { get; }
        /// <summary>Wet-road tire spray (wet/rain stages only).</summary>
        public int WetSprayParticles { get; }
        /// <summary>Sustained scrape sparks while grinding a surface.</summary>
        public int ScrapeSparkParticles { get; }

        public int WorstCaseParticles =>
            SmokeMaxParticles + NitroBurstParticles + ImpactSparkParticles +
            ImpactDustParticles + NitroFlameParticles + WetSprayParticles +
            ScrapeSparkParticles;
    }

    public static class VehicleVfxBudgetPolicy
    {
        public const int TierLow = 0;
        public const int TierMid = 1;
        public const int TierHigh = 2;

        public const float SmokeMinimumSpeedKph = 25f;
        public const float ImpactMinimumSpeed = 7f;
        public const float ImpactFullSpeed = 32f;

        public static VehicleVfxBudget ForTier(int tier, bool reducedMotion)
        {
            var budget = tier switch
            {
                TierLow => new VehicleVfxBudget(48, 26f, 96, 6f, 16, 14, 10, 24, 0, 10),
                TierHigh => new VehicleVfxBudget(160, 72f, 320, 12f, 44, 42, 30, 64, 80, 28),
                _ => new VehicleVfxBudget(96, 46f, 192, 9f, 28, 26, 18, 40, 48, 18),
            };

            if (!reducedMotion) return budget;

            // Reduced motion: fewer, calmer particles; skid marks stay (they
            // are ground decals, not flashing motion) but fade sooner.
            return new VehicleVfxBudget(
                Half(budget.SmokeMaxParticles),
                budget.SmokeRatePerSecond * 0.5f,
                budget.SkidMaxSegments,
                budget.SkidLifetimeSeconds * 0.6f,
                Half(budget.NitroBurstParticles),
                Half(budget.ImpactSparkParticles),
                Half(budget.ImpactDustParticles),
                Half(budget.NitroFlameParticles),
                budget.WetSprayParticles / 2,
                Half(budget.ScrapeSparkParticles));
        }

        public static int TierFromOverride(string value, int fallbackTier)
        {
            if (string.Equals(value, "low", StringComparison.OrdinalIgnoreCase)) return TierLow;
            if (string.Equals(value, "mid", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "medium", StringComparison.OrdinalIgnoreCase)) return TierMid;
            if (string.Equals(value, "high", StringComparison.OrdinalIgnoreCase)) return TierHigh;
            return ClampTier(fallbackTier);
        }

        public static int TierFromSystemMemoryMb(int systemMemoryMb)
        {
            if (systemMemoryMb > 0 && systemMemoryMb < 3072) return TierLow;
            if (systemMemoryMb >= 8192) return TierHigh;
            return TierMid;
        }

        public static int ClampTier(int tier) => Math.Max(TierLow, Math.Min(TierHigh, tier));

        public static bool ShouldEmitSmoke(bool drifting, bool grounded, float speedKph) =>
            drifting && grounded && Math.Abs(speedKph) >= SmokeMinimumSpeedKph;

        /// <summary>Smoke emission rate scaled by drift intensity 0..1.</summary>
        public static float SmokeRate(VehicleVfxBudget budget, float driftIntensity01)
        {
            var intensity = Clamp01(driftIntensity01);
            return budget.SmokeRatePerSecond * (0.35f + 0.65f * intensity);
        }

        /// <summary>Drift intensity from speed, saturating at 120 kph.</summary>
        public static float DriftIntensity(float speedKph) =>
            Clamp01((Math.Abs(speedKph) - SmokeMinimumSpeedKph) / 95f);

        public static int ImpactBurstCount(int maxParticles, float impactSpeed)
        {
            if (maxParticles <= 0 || !(impactSpeed >= ImpactMinimumSpeed)) return 0;
            var t = Clamp01((impactSpeed - ImpactMinimumSpeed) / (ImpactFullSpeed - ImpactMinimumSpeed));
            return Math.Max(1, (int)Math.Round(maxParticles * (0.3f + 0.7f * t)));
        }

        /// <summary>Skid quad alpha: full for the first half of life, then linear fade.</summary>
        public static float SkidAlpha(float ageSeconds, float lifetimeSeconds, float peakAlpha)
        {
            if (!(lifetimeSeconds > 0f) || ageSeconds >= lifetimeSeconds) return 0f;
            if (ageSeconds <= lifetimeSeconds * 0.5f) return peakAlpha;
            return peakAlpha * (1f - (ageSeconds - lifetimeSeconds * 0.5f) / (lifetimeSeconds * 0.5f));
        }

        public static void ValidateContract()
        {
            var low = ForTier(TierLow, false);
            var mid = ForTier(TierMid, false);
            var high = ForTier(TierHigh, false);
            if (!(low.WorstCaseParticles < mid.WorstCaseParticles &&
                  mid.WorstCaseParticles < high.WorstCaseParticles))
                throw new InvalidOperationException("VFX particle budget must grow Low < Mid < High.");
            if (!(low.SkidMaxSegments < mid.SkidMaxSegments &&
                  mid.SkidMaxSegments < high.SkidMaxSegments))
                throw new InvalidOperationException("VFX skid segment budget must grow Low < Mid < High.");
            if (high.WorstCaseParticles > 460)
                throw new InvalidOperationException("VFX worst-case particle budget exceeds 460 per car.");
            if (low.WetSprayParticles != 0)
                throw new InvalidOperationException("Low tier must not pay wet-spray overdraw.");

            foreach (var tier in new[] { TierLow, TierMid, TierHigh })
            {
                var reduced = ForTier(tier, true);
                var normal = ForTier(tier, false);
                if (reduced.WorstCaseParticles >= normal.WorstCaseParticles)
                    throw new InvalidOperationException("Reduced-motion VFX budget must be smaller.");
            }
        }

        private static int Half(int value) => Math.Max(1, value / 2);

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            return Math.Max(0f, Math.Min(1f, value));
        }
    }
}
