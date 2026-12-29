using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure-logic haptics policy: maps gameplay events to vibration
    /// patterns (Android VibrationEffect waveform timings/amplitudes).
    /// No UnityEngine dependency so EditMode tests cover it directly.
    /// Timings alternate wait/vibrate starting with a wait, matching
    /// VibrationEffect.createWaveform(long[], int[], -1). Amplitudes are
    /// 0..255 with 0 = motor off during wait segments (-1 would mean
    /// default amplitude and is never emitted); scaled patterns that
    /// fall below the perception floor are dropped instead. Every
    /// entry point sanitises non-finite input to silence: a NaN
    /// physics value must never become a full-strength buzz.
    /// </summary>
    public enum HapticEventKind
    {
        UiTap,
        Checkpoint,
        CountdownTick,
        CountdownGo,
        NearMiss,
        NitroPulse,
        DriftScrub,
        SurfaceRumble,
        Bump,
        KerbStrike,
        WallScrape,
        Crash,
        Landing
    }

    public readonly struct HapticPattern
    {
        public HapticPattern(long[] timings, int[] amplitudes, int priority)
        {
            Timings = timings;
            Amplitudes = amplitudes;
            Priority = priority;
        }

        public long[] Timings { get; }
        public int[] Amplitudes { get; }

        /// <summary>Higher wins when events collide inside the coalesce window.</summary>
        public int Priority { get; }

        public bool IsEmpty => Timings == null || Timings.Length == 0;

        public long TotalDurationMs
        {
            get
            {
                if (IsEmpty) return 0;
                long total = 0;
                for (var i = 0; i < Timings.Length; i++) total += Timings[i];
                return total;
            }
        }

        public int PeakAmplitude
        {
            get
            {
                if (Amplitudes == null) return 0;
                var peak = 0;
                for (var i = 0; i < Amplitudes.Length; i++)
                    if (Amplitudes[i] > peak) peak = Amplitudes[i];
                return peak;
            }
        }
    }

    public static class HapticsPolicy
    {
        /// <summary>Below this scaled amplitude a pattern is imperceptible; drop it.</summary>
        public const int PerceptionFloorAmplitude = 24;

        /// <summary>Reduced-motion users still get safety-critical feedback, softer.</summary>
        public const float ReducedMotionScale = 0.35f;

        // ---- Event -> pattern mapping -------------------------------------

        public static HapticPattern UiTap() =>
            new HapticPattern(new long[] { 0, 12 }, new[] { 0, 90 }, 10);

        public static HapticPattern Checkpoint() =>
            new HapticPattern(new long[] { 0, 25, 40, 35 }, new[] { 0, 140, 0, 180 }, 40);

        public static HapticPattern CountdownTick() =>
            new HapticPattern(new long[] { 0, 30 }, new[] { 0, 150 }, 50);

        public static HapticPattern CountdownGo() =>
            new HapticPattern(new long[] { 0, 60, 30, 90 }, new[] { 0, 220, 0, 255 }, 60);

        /// <summary>Short whoosh tick; stronger when the pass is closer/faster.</summary>
        public static HapticPattern NearMiss(float clearanceMeters, float relativeSpeedMps)
        {
            if (float.IsNaN(clearanceMeters) || float.IsNaN(relativeSpeedMps))
                return default;
            clearanceMeters = Finite(clearanceMeters);
            relativeSpeedMps = Finite(relativeSpeedMps);
            var closeness = Clamp01(1f - (clearanceMeters - 1.6f) / 3.2f);
            var speed = Clamp01(relativeSpeedMps / 22f);
            var amp = (int)Math.Round(70 + 130 * (0.55f * closeness + 0.45f * speed));
            return new HapticPattern(new long[] { 0, 18, 25, 14 }, new[] { 0, amp, 0, amp * 2 / 3 }, 45);
        }

        public static HapticPattern NitroPulse(bool activationEdge) =>
            activationEdge
                ? new HapticPattern(new long[] { 0, 45, 20, 45 }, new[] { 0, 200, 0, 160 }, 55)
                : new HapticPattern(new long[] { 0, 22 }, new[] { 0, 80 }, 20);

        /// <summary>Tyre scrub while drifting; call repeatedly, driver coalesces.</summary>
        public static HapticPattern DriftScrub(float lateralSlipMps, float speedKph)
        {
            if (float.IsNaN(lateralSlipMps) || float.IsNaN(speedKph))
                return default;
            lateralSlipMps = Finite(lateralSlipMps);
            speedKph = Finite(speedKph);
            var strength = Clamp01(Math.Abs(lateralSlipMps) / 9f) * Clamp01(speedKph / 90f);
            var amp = (int)Math.Round(45 + 95 * strength);
            return new HapticPattern(new long[] { 0, 30 }, new[] { 0, amp }, 25);
        }

        /// <summary>
        /// Continuous surface feel. Asphalt is silent; off-road/sand rumbles
        /// harder with speed, slippery stays faint, boost pads thump once
        /// (the relay only calls Boost on surface entry).
        /// </summary>
        public static HapticPattern SurfaceRumble(ArcadeSurfaceKind surface, float speedKph)
        {
            speedKph = Finite(speedKph);
            var speed = Clamp01(speedKph / 110f);
            switch (surface)
            {
                case ArcadeSurfaceKind.OffRoad:
                    if (speedKph < 12f) return default;
                    var amp = (int)Math.Round(60 + 120 * speed);
                    return new HapticPattern(
                        new long[] { 0, 35, 25, 30 }, new[] { 0, amp, 0, amp * 3 / 4 }, 22);
                case ArcadeSurfaceKind.Slippery:
                    if (speedKph < 20f) return default;
                    return new HapticPattern(new long[] { 0, 20 }, new[] { 0, 55 }, 18);
                case ArcadeSurfaceKind.Boost:
                    return new HapticPattern(new long[] { 0, 40, 20, 40 }, new[] { 0, 190, 0, 150 }, 48);
                default:
                    return default;
            }
        }

        /// <summary>Speed bump / road undulation from vertical acceleration.</summary>
        public static HapticPattern Bump(float verticalAccelMps2, float speedKph)
        {
            verticalAccelMps2 = Finite(verticalAccelMps2);
            speedKph = Finite(speedKph);
            var strength = Clamp01((Math.Abs(verticalAccelMps2) - 6f) / 26f);
            if (strength <= 0f || speedKph < 15f) return default;
            var amp = (int)Math.Round(80 + 160 * strength);
            var ms = (long)Math.Round(25 + 55 * strength);
            return new HapticPattern(new long[] { 0, ms }, new[] { 0, amp }, 65);
        }

        /// <summary>Kerb strike: sharp lateral jolt, distinct from a bump.</summary>
        public static HapticPattern KerbStrike(float lateralImpulseMps)
        {
            lateralImpulseMps = Finite(lateralImpulseMps);
            var strength = Clamp01((Math.Abs(lateralImpulseMps) - 1.2f) / 5f);
            if (strength <= 0f) return default;
            var amp = (int)Math.Round(110 + 145 * strength);
            return new HapticPattern(
                new long[] { 0, 22, 18, 30 }, new[] { 0, amp, 0, amp * 2 / 3 }, 70);
        }

        /// <summary>Sustained wall scrape; low buzz scaled by tangential speed.</summary>
        public static HapticPattern WallScrape(float tangentialSpeedMps)
        {
            tangentialSpeedMps = Finite(tangentialSpeedMps);
            var strength = Clamp01(tangentialSpeedMps / 26f);
            if (tangentialSpeedMps < 3f) return default;
            var amp = (int)Math.Round(50 + 90 * strength);
            return new HapticPattern(new long[] { 0, 40 }, new[] { 0, amp }, 30);
        }

        /// <summary>
        /// Crash impact scaled by closing speed. Light taps stay a tick;
        /// hard hits get a double-thump so they read through a case/gloves.
        /// </summary>
        public static HapticPattern Crash(float impactSpeedMps)
        {
            impactSpeedMps = Finite(impactSpeedMps);
            if (impactSpeedMps < 2.2f) return default;
            var strength = Clamp01((impactSpeedMps - 2.2f) / 17f);
            var amp = (int)Math.Round(120 + 135 * strength);
            if (strength < 0.35f)
                return new HapticPattern(new long[] { 0, 35 }, new[] { 0, amp }, 80);
            var first = (long)Math.Round(55 + 85 * strength);
            return new HapticPattern(
                new long[] { 0, first, 35, 70 },
                new[] { 0, amp, 0, Math.Max(90, amp * 3 / 4) }, 90);
        }

        /// <summary>Landing after airborne time, scaled by fall speed.</summary>
        public static HapticPattern Landing(float fallSpeedMps, float airTimeSeconds)
        {
            fallSpeedMps = Finite(fallSpeedMps);
            airTimeSeconds = Finite(airTimeSeconds);
            if (airTimeSeconds < 0.16f && fallSpeedMps < 3.5f) return default;
            var strength = Clamp01((fallSpeedMps - 2f) / 11f) * 0.7f
                           + Clamp01(airTimeSeconds / 1.1f) * 0.3f;
            var amp = (int)Math.Round(100 + 155 * Clamp01(strength));
            var ms = (long)Math.Round(40 + 70 * Clamp01(strength));
            return new HapticPattern(
                new long[] { 0, ms, 30, 40 }, new[] { 0, amp, 0, amp / 2 }, 75);
        }

        // ---- Scaling / accessibility --------------------------------------

        /// <summary>
        /// Applies the user's intensity slider and reduced-motion softening.
        /// Returns an empty pattern when disabled or below perception floor.
        /// </summary>
        public static HapticPattern Scale(
            HapticPattern pattern, bool enabled, float intensity01, bool reducedMotion)
        {
            if (!enabled || pattern.IsEmpty) return default;
            var scale = Clamp01(intensity01) * (reducedMotion ? ReducedMotionScale : 1f);
            if (scale <= 0.01f) return default;

            var amplitudes = new int[pattern.Amplitudes.Length];
            var peak = 0;
            for (var i = 0; i < amplitudes.Length; i++)
            {
                amplitudes[i] = pattern.Amplitudes[i] == 0
                    ? 0
                    : Math.Max(1, Math.Min(255, (int)Math.Round(pattern.Amplitudes[i] * scale)));
                if (amplitudes[i] > peak) peak = amplitudes[i];
            }

            if (peak < PerceptionFloorAmplitude) return default;
            return new HapticPattern(pattern.Timings, amplitudes, pattern.Priority);
        }

        // ---- Throttling / coalescing (battery + motor sanity) -------------

        /// <summary>Minimum seconds between plays of the same event kind.</summary>
        public static float MinIntervalSeconds(HapticEventKind kind)
        {
            switch (kind)
            {
                case HapticEventKind.SurfaceRumble: return 0.16f;
                case HapticEventKind.DriftScrub: return 0.14f;
                case HapticEventKind.WallScrape: return 0.12f;
                case HapticEventKind.NitroPulse: return 0.30f;
                case HapticEventKind.Bump: return 0.18f;
                case HapticEventKind.KerbStrike: return 0.15f;
                case HapticEventKind.NearMiss: return 0.80f;
                case HapticEventKind.UiTap: return 0.05f;
                default: return 0.05f;
            }
        }

        /// <summary>
        /// Decides whether a new pattern may play now. A strictly higher
        /// priority event preempts the global coalesce window (a crash must
        /// never be swallowed by surface rumble); equal/lower priority
        /// events inside the window are dropped, not queued, so the motor
        /// is never driven back-to-back by low-value buzz.
        /// </summary>
        public static bool ShouldPlay(
            HapticEventKind kind,
            int priority,
            float nowSeconds,
            float lastPlayOfKindSeconds,
            float lastAnyPlaySeconds,
            int lastAnyPriority)
        {
            if (nowSeconds - lastPlayOfKindSeconds < MinIntervalSeconds(kind))
                return false;
            const float globalCoalesceSeconds = 0.045f;
            if (nowSeconds - lastAnyPlaySeconds < globalCoalesceSeconds
                && priority <= lastAnyPriority)
                return false;
            return true;
        }

        public static float Clamp01(float value) =>
            float.IsNaN(value) || value < 0f ? 0f : value > 1f ? 1f : value;

        public static float Finite(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        // ---- Intensity tiers (section 11: subtle, tiered, toggleable) ----

        /// <summary>
        /// Named intensity tiers over the persisted slider, so a
        /// settings screen can offer Off/Low/Medium/High presets that
        /// map onto the same 0..1 intensity the driver already uses.
        /// The toggle (HapticsSettings.Enabled) still wins over every
        /// tier, and reduced motion still softens within a tier.
        /// </summary>
        public enum HapticTier
        {
            Off = 0,
            Low = 1,
            Medium = 2,
            High = 3,
        }

        public static HapticTier TierForIntensity(float intensity01)
        {
            var intensity = Clamp01(intensity01);
            if (intensity <= 0.01f) return HapticTier.Off;
            if (intensity < 0.45f) return HapticTier.Low;
            if (intensity < 0.8f) return HapticTier.Medium;
            return HapticTier.High;
        }

        /// <summary>Slider value a tier preset writes when selected.</summary>
        public static float IntensityForTier(HapticTier tier)
        {
            switch (tier)
            {
                case HapticTier.Low: return 0.35f;
                case HapticTier.Medium: return 0.65f;
                case HapticTier.High: return 1f;
                default: return 0f;
            }
        }
    }
}
