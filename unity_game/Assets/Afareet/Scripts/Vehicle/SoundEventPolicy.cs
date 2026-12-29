using System;
using Afareet.Vehicle.Handling;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure event -> SoundBank id / gain decisions for the sound-wiring
    /// wave. No Unity state: every rule is EditMode-testable and the
    /// presenters/directors only apply the result. All ids are original
    /// synthesis from tools/audio/generate_sounds.py.
    /// Q5-AUDIO-001 (NFS instructions section 11): per-class engine
    /// voice, gear-shift events, tangential scrape speed and nitro
    /// burst re-arm live here too, so the presenters stay thin and
    /// every rule is EditMode-testable without a device.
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
            var text = countdownText.Trim();
            if (text == "GO!" || text == "GO") return 0;
            int step;
            return int.TryParse(text, out step) && step >= 1 && step <= 3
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


        // ---- Engine voice per car class (Q5 section 11) -----------------
        /// <summary>
        /// How one car class colours the shared RPM-layered engine
        /// (idle/low/mid/high/load/nitro in AudioMixPolicy). Pitch and
        /// per-layer gain scales only: the same original SoundBank
        /// loops serve every class, no extra clips and no placeholder
        /// tones. Scales are bounded (pitch 0.82..1.18, gains
        /// 0.75..1.25) and the presenter re-normalises the summed
        /// layer gain to AudioMixPolicy.MaxEngineGainSum, so a louder
        /// class redistributes the mix instead of breaking the budget.
        /// </summary>
        public struct EngineClassVoice
        {
            public float PitchScale;
            public float IdleGainScale;
            public float LowGainScale;
            public float MidGainScale;
            public float HighGainScale;
            public float LoadGainScale;
            public float NitroGainScale;
            /// <summary>Gear-shift one-shot volume (pre settings gain).</summary>
            public float ShiftGain;
            /// <summary>Gear-shift / backfire one-shot pitch.</summary>
            public float ShiftPitch;
            /// <summary>Throttle-lift backfire volume scale.</summary>
            public float BackfireGainScale;
        }

        /// <summary>Distinct, bounded engine voice for each class.</summary>
        public static EngineClassVoice EngineVoiceForClass(CarClass carClass)
        {
            switch (carClass)
            {
                case CarClass.Sport:
                    // Eager, higher-strung: revs read brighter.
                    return new EngineClassVoice
                    {
                        PitchScale = 1.08f, IdleGainScale = 0.90f,
                        LowGainScale = 0.95f, MidGainScale = 1.05f,
                        HighGainScale = 1.12f, LoadGainScale = 1.05f,
                        NitroGainScale = 1.05f, ShiftGain = 0.55f,
                        ShiftPitch = 1.05f, BackfireGainScale = 0.90f,
                    };
                case CarClass.Super:
                    // Highest pitch, top-end layer owns the mix.
                    return new EngineClassVoice
                    {
                        PitchScale = 1.16f, IdleGainScale = 0.80f,
                        LowGainScale = 0.90f, MidGainScale = 1.00f,
                        HighGainScale = 1.20f, LoadGainScale = 1.10f,
                        NitroGainScale = 1.15f, ShiftGain = 0.60f,
                        ShiftPitch = 1.12f, BackfireGainScale = 0.80f,
                    };
                case CarClass.Muscle:
                    // Low, lopey idle and load growl; lazy top end,
                    // loudest exhaust pops on throttle lift.
                    return new EngineClassVoice
                    {
                        PitchScale = 0.84f, IdleGainScale = 1.20f,
                        LowGainScale = 1.20f, MidGainScale = 1.05f,
                        HighGainScale = 0.82f, LoadGainScale = 1.18f,
                        NitroGainScale = 0.95f, ShiftGain = 0.58f,
                        ShiftPitch = 0.88f, BackfireGainScale = 1.25f,
                    };
                case CarClass.DriftTuned:
                    // Midrange-forward so the engine stays audible
                    // over the skid loop while sliding.
                    return new EngineClassVoice
                    {
                        PitchScale = 0.97f, IdleGainScale = 1.05f,
                        LowGainScale = 1.10f, MidGainScale = 1.12f,
                        HighGainScale = 0.95f, LoadGainScale = 1.08f,
                        NitroGainScale = 1.00f, ShiftGain = 0.52f,
                        ShiftPitch = 0.97f, BackfireGainScale = 1.05f,
                    };
                case CarClass.Hyper:
                    // Highest-strung voice: bright top end, eager shifts.
                    return new EngineClassVoice
                    {
                        PitchScale = 1.18f, IdleGainScale = 0.75f,
                        LowGainScale = 0.88f, MidGainScale = 1.02f,
                        HighGainScale = 1.28f, LoadGainScale = 1.14f,
                        NitroGainScale = 1.20f, ShiftGain = 0.64f,
                        ShiftPitch = 1.18f, BackfireGainScale = 0.75f,
                    };
                default:
                    // Street (and any unknown class): neutral voice.
                    return new EngineClassVoice
                    {
                        PitchScale = 1.00f, IdleGainScale = 1.00f,
                        LowGainScale = 1.00f, MidGainScale = 1.00f,
                        HighGainScale = 1.00f, LoadGainScale = 1.00f,
                        NitroGainScale = 1.00f, ShiftGain = 0.50f,
                        ShiftPitch = 1.00f, BackfireGainScale = 1.00f,
                    };
            }
        }

        /// <summary>
        /// Rival engine class from its 1-based spawn number. Rivals
        /// have no handling adapter (player-only today), so this
        /// mirrors CarFactory's rival silhouette cycle
        /// (coupe / muscle / wedge) to keep rivals audibly distinct
        /// instead of three copies of the player voice. Unknown
        /// numbers fall back to the neutral Street voice.
        /// </summary>
        public static CarClass RivalEngineClass(int rivalNumber)
        {
            if (rivalNumber <= 0) return CarClass.Street;
            switch ((rivalNumber - 1) % 3)
            {
                case 1: return CarClass.Muscle;
                case 2: return CarClass.Super;
                default: return CarClass.Sport;
            }
        }

        // ---- Gear shifts -------------------------------------------------
        /// <summary>Minimum seconds between audible shift events.</summary>
        public const float ShiftCooldownSeconds = 0.35f;

        public struct ShiftEvent
        {
            public bool IsShift;
            public bool IsUpshift;
            /// <summary>One-shot volume scale (downshift is softer).</summary>
            public float GainScale;
            /// <summary>Layer pitch multiplier during the shift:
            /// dip on upshift, rev blip on downshift.</summary>
            public float PitchScale;
        }

        /// <summary>
        /// Audible gear-shift decision. Gear is derived from speed,
        /// so without a cooldown, hovering on a gear boundary would
        /// machine-gun the shift clip; the cooldown plus throttle /
        /// speed gates keep one event per real shift. Upshifts need
        /// throttle (a coast across the boundary is silent),
        /// downshifts need road speed and a lifted/braking throttle,
        /// and reversing never shifts audibly.
        /// </summary>
        public static ShiftEvent Shift(
            int previousGear, int gear, float throttle01,
            float speedKph, float secondsSinceLastShift)
        {
            var none = new ShiftEvent
            {
                IsShift = false, IsUpshift = false,
                GainScale = 0f, PitchScale = 1f,
            };
            if (previousGear < 1 || previousGear > 6 ||
                gear < 1 || gear > 6 || gear == previousGear)
                return none;
            if (Finite(secondsSinceLastShift) < ShiftCooldownSeconds)
                return none;
            var speed = Finite(speedKph);
            if (speed < 8f) return none; // parked / reversing
            var throttle = Clamp01(throttle01);
            if (gear > previousGear)
            {
                if (throttle <= 0.25f) return none;
                return new ShiftEvent
                {
                    IsShift = true, IsUpshift = true,
                    GainScale = 1f, PitchScale = 0.92f,
                };
            }
            if (speed < 25f || throttle > 0.65f) return none;
            return new ShiftEvent
            {
                IsShift = true, IsUpshift = false,
                GainScale = 0.55f, PitchScale = 1.06f,
            };
        }

        // ---- Scrape / nitro burst ---------------------------------------
        /// <summary>
        /// Tangential slide speed along a contact surface: the part
        /// of the relative velocity that is not into the surface.
        /// Pressing head-on into a wall is an impact, not a scrape,
        /// so only the tangential component feeds the scrape loop.
        /// </summary>
        public static float TangentialSlideSpeed(
            float relativeSpeedMps, float normalComponentMps)
        {
            var relative = Math.Abs(Finite(relativeSpeedMps));
            var normal = Math.Abs(Finite(normalComponentMps));
            var tangentialSquared = relative * relative - normal * normal;
            return tangentialSquared <= 0f
                ? 0f
                : (float)Math.Sqrt(tangentialSquared);
        }

        /// <summary>Minimum seconds between nitro activation bursts.</summary>
        public const float NitroBurstCooldownSeconds = 0.6f;

        /// <summary>
        /// Nitro burst re-arm: the sustain loop follows NitroActive
        /// every frame, but the activation burst must not retrigger
        /// when the active flag flickers at the energy threshold.
        /// </summary>
        public static bool NitroBurstReady(float secondsSinceLastBurst) =>
            Finite(secondsSinceLastBurst) >= NitroBurstCooldownSeconds;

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
