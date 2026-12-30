using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure event -> SoundBank id / gain decisions for the sound-wiring
    /// wave. No Unity state: every rule is EditMode-testable and the
    /// presenters/directors only apply the result. All ids are original
    /// synthesis from tools/audio/generate_sounds.py.
    /// </summary>
    public static class SoundEventPolicy
    {
        private static float Finite(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        private static float Clamp01(float value) =>
            Math.Max(0f, Math.Min(1f, Finite(value)));

        // ---- Impacts ----------------------------------------------------
        // Below KerbMaxSpeed a contact is a kerb/bump thump, not a crash.
        public const float KerbMinSpeedMps = 1.2f;
        public const float KerbMaxSpeedMps = 3.5f;

        /// <summary>Crash tier id for an impact speed; null = kerb/bump.</summary>
        public static string CrashId(float impactSpeedMps)
        {
            var speed = Math.Abs(Finite(impactSpeedMps));
            if (speed < KerbMaxSpeedMps) return null;
            if (speed < 8f) return SoundBank.Id.CrashLight;
            if (speed < 16f) return SoundBank.Id.CrashMedium;
            return SoundBank.Id.CrashHeavy;
        }

        /// <summary>Kerb vs speed-bump thump for low-speed contacts.</summary>
        public static string KerbId(float impactSpeedMps) =>
            Math.Abs(Finite(impactSpeedMps)) < 2.2f
                ? SoundBank.Id.Bump
                : SoundBank.Id.KerbBump;

        /// <summary>Layered metal crunch rides medium+ crashes.</summary>
        public static bool LayerMetal(float impactSpeedMps) =>
            Math.Abs(Finite(impactSpeedMps)) >= 8f;

        /// <summary>Layered glass shatter rides heavy crashes only.</summary>
        public static bool LayerGlass(float impactSpeedMps) =>
            Math.Abs(Finite(impactSpeedMps)) >= 16f;

        // ---- Countdown --------------------------------------------------
        /// <summary>3/2/1 beeps, 0 (or negative) = GO. Null outside 0..3.</summary>
        public static string CountdownId(int step)
        {
            switch (step)
            {
                case 3: return SoundBank.Id.Countdown3;
                case 2: return SoundBank.Id.Countdown2;
                case 1: return SoundBank.Id.Countdown1;
                case 0: return SoundBank.Id.CountdownGo;
                default: return null;
            }
        }

        /// <summary>Parse the HUD countdown text ("3"/"2"/"1"/"GO!").</summary>
        public static int CountdownStep(string countdownText)
        {
            if (string.IsNullOrEmpty(countdownText)) return -1;
            if (countdownText == "GO!") return 0;
            int step;
            return int.TryParse(countdownText, out step) && step >= 1 && step <= 3
                ? step
                : -1;
        }

        // ---- Surfaces ---------------------------------------------------
        /// <summary>
        /// Rolling surface loop for the player's ground kind. Off-road is
        /// sand on Giza, gravel elsewhere; slippery reads as wet. Asphalt
        /// and boost pads have no surface loop (engine/road noise covers).
        /// </summary>
        public static string SurfaceLoopId(ArcadeSurfaceKind surface, string stageId)
        {
            switch (surface)
            {
                case ArcadeSurfaceKind.OffRoad:
                    return stageId == "giza"
                        ? SoundBank.Id.SurfaceSand
                        : SoundBank.Id.SurfaceGravel;
                case ArcadeSurfaceKind.Slippery:
                    return SoundBank.Id.SurfaceWet;
                default:
                    return null;
            }
        }

        /// <summary>Surface loop gain scales with speed, silent parked.</summary>
        public static float SurfaceGain(float speedKph) =>
            0.30f * Clamp01((Math.Abs(Finite(speedKph)) - 8f) / 90f);

        // ---- Wind -------------------------------------------------------
        /// <summary>0 = all wind_low, 1 = all wind_high (equal-power-ish).</summary>
        public static float WindHighBlend(float speedKph) =>
            Clamp01((Math.Abs(Finite(speedKph)) - 70f) / 110f);

        // ---- Engine one-shots -------------------------------------------
        /// <summary>
        /// Backfire on a hard throttle lift at speed (exhaust pops),
        /// never while nitro is feeding the engine.
        /// </summary>
        public static bool ShouldBackfire(
            float previousThrottle, float throttle, float speedKph, bool nitroActive) =>
            !nitroActive &&
            Finite(previousThrottle) > 0.7f &&
            Finite(throttle) < 0.2f &&
            Math.Abs(Finite(speedKph)) > 60f;

        // ---- Music ------------------------------------------------------
        /// <summary>
        /// Final-lap intensity layer gain from the published music
        /// intensity (RaceAudioDirector drives it to 1 in the final
        /// sector): fades in above 0.75, full at 1.
        /// </summary>
        public static float FinalLapGain(float intensity01) =>
            0.55f * Clamp01((Finite(intensity01) - 0.75f) / 0.25f);

        /// <summary>Bank music base gain per race phase (menu = 1).</summary>
        public static float RaceMusicPhaseGain(bool countdown, bool results) =>
            results ? 0.45f : countdown ? 0.75f : 1f;

        // ---- Elimination ------------------------------------------------
        /// <summary>
        /// Whole seconds at which the elimination warning beeps
        /// (5..1); -1 = no beep this tick. Caller de-dupes repeats.
        /// </summary>
        public static int EliminationWarningSecond(float timerSeconds)
        {
            var timer = Finite(timerSeconds);
            if (timer <= 0f || timer > 5f) return -1;
            return (int)Math.Ceiling(timer);
        }
    }
}
