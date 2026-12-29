using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// U3D-VFX-001/002/003 budget contract.
    ///
    /// Particle / overdraw budget (per car, worst case, all systems live).
    /// Q4-GRAPHICS-001 reallocates (does not raise) the cap so continuous
    /// off-road dust, nitro heat shimmer and vehicle speed streaks are
    /// budgeted instead of unbudgeted add-ons:
    ///   Low : smoke 40 + flame 20 + spray 0 + nitro 12 + impact 20
    ///         + scrape 8 + dust 16 + heat 0 + streaks 0 = 116,  96 skid
    ///   Mid : smoke 80 + flame 32 + spray 40 + nitro 24 + impact 36
    ///         + scrape 14 + dust 28 + heat 10 + streaks 14 = 278, 192 skid
    ///   High: smoke 128 + flame 52 + spray 64 + nitro 36 + impact 58
    ///         + scrape 22 + dust 44 + heat 16 + streaks 24 = 444, 320 skid
    /// Smoke/spray/dust are the continuous alpha-blended emitters and the
    /// dominant overdraw cost; rates are capped here and halved again under
    /// reduced-motion. Flame/heat/streaks are small additive stretched
    /// billboards (cheap fill). Skid marks are one pooled mesh (single draw
    /// call). Nitro burst / impact / scrape are bursts or contact-gated.
    /// Gating keeps the true simultaneous worst case well under the sum:
    /// spray is wet-only, dust off-road-only, flame/heat nitro-only,
    /// streaks high-speed/nitro-only (and zero under reduced motion).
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
            int scrapeSparkParticles = 0,
            int dustParticles = 0,
            int nitroHeatParticles = 0,
            int speedStreakParticles = 0)
        {
            // Sanitise: a negative/NaN budget must never reach maxParticles
            // or an emission rate (Unity throws / silently misbehaves).
            SmokeMaxParticles = Math.Max(0, smokeMaxParticles);
            SmokeRatePerSecond = Finite(smokeRatePerSecond);
            SkidMaxSegments = Math.Max(0, skidMaxSegments);
            SkidLifetimeSeconds = Finite(skidLifetimeSeconds);
            NitroBurstParticles = Math.Max(0, nitroBurstParticles);
            ImpactSparkParticles = Math.Max(0, impactSparkParticles);
            ImpactDustParticles = Math.Max(0, impactDustParticles);
            NitroFlameParticles = Math.Max(0, nitroFlameParticles);
            WetSprayParticles = Math.Max(0, wetSprayParticles);
            ScrapeSparkParticles = Math.Max(0, scrapeSparkParticles);
            DustParticles = Math.Max(0, dustParticles);
            NitroHeatParticles = Math.Max(0, nitroHeatParticles);
            SpeedStreakParticles = Math.Max(0, speedStreakParticles);
        }

        private static float Finite(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? 0f : value;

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
        /// <summary>Continuous off-road/dirt dust (both rear wheels).</summary>
        public int DustParticles { get; }
        /// <summary>Nitro heat-shimmer tail (Mid/High only; 0 on Low).</summary>
        public int NitroHeatParticles { get; }
        /// <summary>Vehicle speed streaks (Mid/High only; 0 on Low).</summary>
        public int SpeedStreakParticles { get; }

        public int WorstCaseParticles =>
            SmokeMaxParticles + NitroBurstParticles + ImpactSparkParticles +
            ImpactDustParticles + NitroFlameParticles + WetSprayParticles +
            ScrapeSparkParticles + DustParticles + NitroHeatParticles +
            SpeedStreakParticles;
    }

    public static class VehicleVfxBudgetPolicy
    {
        public const int TierLow = 0;
        public const int TierMid = 1;
        public const int TierHigh = 2;

        public const float SmokeMinimumSpeedKph = 25f;
        public const float DustMinimumSpeedKph = 15f;
        public const float StreakMinimumSpeedKph = 110f;
        public const float BrakeMarkMinimumSpeedKph = 60f;
        public const float ImpactMinimumSpeed = 7f;
        public const float ImpactFullSpeed = 32f;

        public static VehicleVfxBudget ForTier(int tier, bool reducedMotion)
        {
            var budget = tier switch
            {
                TierLow => new VehicleVfxBudget(40, 22f, 96, 6f, 12, 12, 8, 20, 0, 8, 16, 0, 0),
                TierHigh => new VehicleVfxBudget(128, 60f, 320, 12f, 36, 34, 24, 52, 64, 22, 44, 16, 24),
                _ => new VehicleVfxBudget(80, 40f, 192, 9f, 24, 22, 14, 32, 40, 14, 28, 10, 14),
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
                // Tier-gated systems use /2, not Half(): Half(0) would
                // resurrect a system the tier deliberately disabled.
                budget.WetSprayParticles / 2,
                Half(budget.ScrapeSparkParticles),
                Half(budget.DustParticles),
                budget.NitroHeatParticles / 2,
                budget.SpeedStreakParticles / 2);
        }

        public static int TierFromOverride(string value, int fallbackTier)
        {
            if (string.Equals(value, "low", StringComparison.OrdinalIgnoreCase)) return TierLow;
            if (string.Equals(value, "mid", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "medium", StringComparison.OrdinalIgnoreCase)) return TierMid;
            if (string.Equals(value, "high", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "ultra", StringComparison.OrdinalIgnoreCase)) return TierHigh;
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

        /// <summary>
        /// Smoke/marks also fire for a standing burnout (full throttle,
        /// near-stationary, grounded) and hard braking at speed — both lay
        /// rubber without IsDrifting. Throttle is 0..1 raw input.
        /// </summary>
        public static bool ShouldEmitSmoke(
            bool drifting, bool grounded, float speedKph,
            float throttle01, bool braking) =>
            ShouldEmitSmoke(drifting, grounded, speedKph) ||
            (grounded && Clamp01(throttle01) >= 0.85f &&
             Math.Abs(speedKph) < SmokeMinimumSpeedKph) ||
            (grounded && braking &&
             Math.Abs(speedKph) >= BrakeMarkMinimumSpeedKph);

        /// <summary>Continuous dust: off-road surface only, grounded, moving.</summary>
        public static bool ShouldEmitDust(bool offRoad, bool grounded, float speedKph) =>
            offRoad && grounded && Math.Abs(speedKph) >= DustMinimumSpeedKph;

        /// <summary>Dust rate (both wheels) scaled by speed intensity 0..1.</summary>
        public static float DustRate(VehicleVfxBudget budget, float intensity01) =>
            budget.DustParticles * 0.9f * (0.3f + 0.7f * Clamp01(intensity01));

        /// <summary>
        /// Speed-streak intensity 0..1: fades in above 110 kph, nitro adds
        /// a floor from 60 kph so the kick reads; zero under reduced motion
        /// (mirrors PostFxPolicy.SpeedLineIntensity gating).
        /// </summary>
        public static float SpeedStreakIntensity(
            float speedKph, bool nitroActive, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var speed = Clamp01((Math.Abs(speedKph) - StreakMinimumSpeedKph) / 80f);
            var floor = nitroActive && Math.Abs(speedKph) >= 60f ? 0.45f : 0f;
            return Math.Max(speed * speed * (3f - 2f * speed), floor);
        }

        /// <summary>
        /// Nitro flame emission rate (both exhausts). Capped so
        /// rate x mean lifetime stays under the particle cap: the previous
        /// 2.4x factor over-emitted ~30% past maxParticles at top speed,
        /// wasting simulation on particles Unity silently dropped.
        /// Flicker is clamped so a sine peak cannot break the cap either.
        /// </summary>
        public static float FlameRate(
            VehicleVfxBudget budget, float speed01, float flicker)
        {
            var speed = Clamp01(speed01);
            var clampedFlicker = Math.Max(0.7f, Math.Min(1.1f,
                float.IsNaN(flicker) ? 1f : flicker));
            return budget.NitroFlameParticles * (1.5f + 0.7f * speed) * clampedFlicker;
        }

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
            if (ageSeconds <= 0f) return peakAlpha;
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
            if (low.WetSprayParticles != 0 || low.NitroHeatParticles != 0 ||
                low.SpeedStreakParticles != 0)
                throw new InvalidOperationException(
                    "Low tier must not pay spray/heat/streak overdraw.");
            if (!(low.DustParticles < mid.DustParticles &&
                  mid.DustParticles < high.DustParticles &&
                  low.NitroHeatParticles < mid.NitroHeatParticles &&
                  mid.NitroHeatParticles < high.NitroHeatParticles &&
                  low.SpeedStreakParticles < mid.SpeedStreakParticles &&
                  mid.SpeedStreakParticles < high.SpeedStreakParticles))
                throw new InvalidOperationException(
                    "Dust/heat/streak budgets must grow Low < Mid < High.");

            // Unrolled (no array allocation): ValidateContract may run at boot.
            ValidateReduced(TierLow);
            ValidateReduced(TierMid);
            ValidateReduced(TierHigh);
        }

        private static void ValidateReduced(int tier)
        {
            var reduced = ForTier(tier, true);
            var normal = ForTier(tier, false);
            if (reduced.WorstCaseParticles >= normal.WorstCaseParticles)
                throw new InvalidOperationException("Reduced-motion VFX budget must be smaller.");
            if ((normal.WetSprayParticles == 0 && reduced.WetSprayParticles != 0) ||
                (normal.NitroHeatParticles == 0 && reduced.NitroHeatParticles != 0) ||
                (normal.SpeedStreakParticles == 0 && reduced.SpeedStreakParticles != 0))
                throw new InvalidOperationException(
                    "Reduced motion must not resurrect a tier-disabled VFX system.");
        }

        private static int Half(int value) => Math.Max(1, value / 2);

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            return Math.Max(0f, Math.Min(1f, value));
        }
    }
}
