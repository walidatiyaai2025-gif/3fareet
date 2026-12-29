using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure, allocation-free mix mathematics for UAUD-001/002/003 plus the AAA audio wave.
    /// No UnityEngine dependency: every value here is unit-testable in
    /// EditMode and mirrorable outside Unity. Presentation components own
    /// AudioSources; this policy only decides pitch, gain, ducking and
    /// voice priority so the mix stays bounded no matter how many cars
    /// are audible at once.
    /// </summary>
    public static class AudioMixPolicy
    {
        public const float ReferenceTopSpeedKph = 220f;
        public const int GearCount = 6;

        /// <summary>Rival engine/SFX voices are culled beyond this range.</summary>
        public const float RivalAudibleDistanceMeters = 55f;

        /// <summary>Hard ceiling for one car's summed engine layers.</summary>
        public const float MaxEngineGainSum = 0.52f;

        // Top speed (kph) of gears 1..6. Bands overlap the reference top
        // speed so the final gear still has headroom under nitro.
        private static readonly float[] GearTopKph = { 45f, 75f, 110f, 150f, 190f, 240f };

        public struct EngineMix
        {
            public int Gear;
            public float Rpm01;
            public float Load01;
            public float IdlePitch;
            public float LowPitch;
            public float MidPitch;
            public float HighPitch;
            public float LoadPitch;
            public float NitroPitch;
            public float IdleGain;
            public float LowGain;
            public float MidGain;
            public float HighGain;
            public float LoadGain;
            public float NitroGain;

            /// <summary>Summed layer gain; contract-bound by MaxEngineGainSum.</summary>
            public float TotalGain =>
                IdleGain + LowGain + MidGain + HighGain + LoadGain + NitroGain;
        }

        /// <summary>Per-stage ambience identity (AAA audio wave).</summary>
        public enum StageAmbienceKind
        {
            Generic = 0,
            NileCorniche = 1,
            Downtown = 2,
            Giza = 3,
            RingRoad = 4,
        }

        public struct AmbienceMix
        {
            public StageAmbienceKind Kind;
            /// <summary>Continuous bed loop gain (water / traffic / desert wind / highway wash).</summary>
            public float BedGain;
            /// <summary>Sparse detail loop gain (birds / distant horns / gusts / pass swells).</summary>
            public float DetailGain;
            public float BedPitch;
        }

        public struct MusicLayerMix
        {
            public float CalmGain;
            public float RaceGain;
            public float FinalGain;
            public float TotalGain => CalmGain + RaceGain + FinalGain;
        }

        public struct ScrapeMix
        {
            public float Severity01;
            public float Gain;
            public float Pitch;
        }

        public struct PassByMix
        {
            public bool Trigger;
            public float Gain;
            public float Pitch;
            /// <summary>-1 = rival passes on the left, +1 = on the right.</summary>
            public float Pan;
        }

        public struct ImpactMix
        {
            public float Severity01;
            public float Gain;
            public float Pitch;
            public float CooldownSeconds;
            public float Duck01;
            public float DuckSeconds;
        }

        /// <summary>
        /// RPM/gear/load engine model. Unlike a raw speed mapping, RPM
        /// climbs inside each gear band and drops on upshift, throttle
        /// load brightens the mix at low speed, lifting off thins it,
        /// reverse is capped, and a stationary car can still rev.
        /// </summary>
        public static EngineMix Engine(float speedKph, float throttle01, bool nitroActive, bool isPlayer)
        {
            var speed = Finite(speedKph);
            var throttle = Clamp01(Finite(throttle01));
            var reverse = speed < -0.5f;
            var absSpeed = Math.Abs(speed);
            var speed01 = Clamp01(absSpeed / ReferenceTopSpeedKph);

            var gear = GearForSpeed(absSpeed);
            var bandLow = gear <= 1 ? 0f : GearTopKph[gear - 2] * 0.72f;
            var bandHigh = GearTopKph[gear - 1];
            var band01 = Clamp01((absSpeed - bandLow) / Math.Max(1f, bandHigh - bandLow));

            float rpm;
            if (absSpeed < 2f)
            {
                // Idle lope plus free-rev response before the car moves.
                rpm = 0.16f + throttle * 0.42f;
            }
            else
            {
                rpm = 0.34f + band01 * 0.62f;
                // Load pulls RPM up slightly; coasting lets it sag.
                rpm += (throttle - 0.35f) * 0.07f;
            }
            if (nitroActive) rpm += 0.05f;
            rpm = Clamp(rpm, 0.10f, reverse ? 0.55f : 1f);

            var load = Clamp01(throttle * (0.45f + 0.55f * (1f - speed01)) + (nitroActive ? 0.25f : 0f));
            var voiceBudget = isPlayer ? 1f : 0.55f;

            // Six crossfaded layers (AAA wave): idle lope owns the bottom,
            // low/mid/high track RPM, the load layer is pure throttle
            // growl (silent on coast), and the nitro layer only exists
            // while boosting. Every layer is a function of RPM *and*
            // load, so the same speed sounds different accelerating,
            // cruising and lifting off.
            var idleGain = 0.16f * (1f - SmoothStep(0.18f, 0.45f, rpm)) *
                           (0.78f + 0.22f * (1f - throttle)) * voiceBudget;
            var lowGain = (0.16f * (1f - rpm * 0.5f) + load * 0.03f) * voiceBudget;
            var midGain = (0.13f * (float)Math.Sin(Math.PI * Clamp01(rpm)) + load * 0.018f) * voiceBudget;
            var highGain = (0.19f * SmoothStep(0.45f, 1f, rpm) + load * 0.025f) * voiceBudget;
            var loadGain = load * (0.035f + 0.10f * SmoothStep(0.15f, 0.8f, rpm)) * voiceBudget;
            var nitroGain = (nitroActive ? 0.05f + 0.05f * rpm : 0f) * voiceBudget;

            var sum = idleGain + lowGain + midGain + highGain + loadGain + nitroGain;
            if (sum > MaxEngineGainSum)
            {
                var scale = MaxEngineGainSum / sum;
                idleGain *= scale;
                lowGain *= scale;
                midGain *= scale;
                highGain *= scale;
                loadGain *= scale;
                nitroGain *= scale;
            }

            return new EngineMix
            {
                Gear = gear,
                Rpm01 = rpm,
                Load01 = load,
                IdlePitch = 0.90f + rpm * 0.5f,
                LowPitch = 0.68f + rpm * 0.75f,
                MidPitch = 0.85f + rpm * 1.05f,
                HighPitch = 1.00f + rpm * 1.25f,
                LoadPitch = 0.75f + rpm * 0.9f,
                NitroPitch = 1.10f + rpm * 0.6f,
                IdleGain = idleGain,
                LowGain = lowGain,
                MidGain = midGain,
                HighGain = highGain,
                LoadGain = loadGain,
                NitroGain = nitroGain,
            };
        }

        public static int GearForSpeed(float absSpeedKph)
        {
            var speed = Math.Abs(Finite(absSpeedKph));
            for (var i = 0; i < GearTopKph.Length; i++)
                if (speed <= GearTopKph[i]) return i + 1;
            return GearCount;
        }

        /// <summary>Drift loop intensity from speed and steering, not a binary switch.</summary>
        public static float DriftGain(bool drifting, float speedKph, float steer01, bool isPlayer)
        {
            if (!drifting) return 0f;
            var speed01 = Clamp01(Math.Abs(Finite(speedKph)) / 150f);
            var steer = Clamp01(Math.Abs(Finite(steer01)));
            var intensity = Clamp01(0.35f + speed01 * 0.45f + steer * 0.35f);
            return (0.05f + intensity * 0.15f) * (isPlayer ? 1f : 0.5f);
        }

        public static float DriftPitch(float speedKph)
        {
            return 0.85f + Clamp01(Math.Abs(Finite(speedKph)) / 180f) * 0.55f;
        }

        public static float NitroGain(bool active, float speedKph, bool isPlayer)
        {
            if (!active) return 0f;
            var speed01 = Clamp01(Math.Abs(Finite(speedKph)) / ReferenceTopSpeedKph);
            return (0.10f + speed01 * 0.09f) * (isPlayer ? 1f : 0.5f);
        }

        /// <summary>Severity-scaled impact one-shot plus its music-duck request.</summary>
        public static ImpactMix Impact(float relativeSpeedMetersPerSecond)
        {
            var severity = Clamp01((Finite(relativeSpeedMetersPerSecond) - 4f) / 26f);
            return new ImpactMix
            {
                Severity01 = severity,
                Gain = 0.12f + 0.42f * (float)Math.Pow(severity, 1.3),
                Pitch = 1.12f - severity * 0.34f,
                CooldownSeconds = 0.09f + severity * 0.08f,
                Duck01 = 0.25f + severity * 0.55f,
                DuckSeconds = 0.25f + severity * 0.45f,
            };
        }

        /// <summary>
        /// Ducking envelope step: fast attack so impacts punch through,
        /// slow release so the music breathes back instead of pumping.
        /// </summary>
        public static float StepDuck(float current01, float target01, float deltaSeconds)
        {
            var current = Clamp01(Finite(current01));
            var target = Clamp01(Finite(target01));
            var dt = Math.Max(0f, Finite(deltaSeconds));
            var rate = target > current ? 14f : 2.2f;
            var step = rate * dt;
            if (target > current) return Math.Min(target, current + step);
            return Math.Max(target, current - step);
        }

        /// <summary>Music gain after settings and ducking are applied.</summary>
        public static float MusicGain(float baseGain, float master01, float music01, float duck01)
        {
            return Clamp01(Finite(baseGain)) * Clamp01(Finite(master01)) *
                   Clamp01(Finite(music01)) * (1f - 0.65f * Clamp01(Finite(duck01)));
        }

        /// <summary>Settings volumes are always finite and inside [0,1].</summary>
        public static float ClampVolume(float volume, float fallback)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume)) return Clamp01(Finite(fallback));
            return Clamp01(volume);
        }

        public static float VolumeToDecibels(float volume01)
        {
            var volume = Clamp01(Finite(volume01));
            return volume <= 0.0001f ? -80f : 20f * (float)Math.Log10(volume);
        }

        /// <summary>
        /// Unity AudioSource priority (lower wins). The player always
        /// outranks rivals; nearer rivals outrank farther ones so the
        /// voice budget is spent where it is heard.
        /// </summary>
        public static int SourcePriority(bool isPlayer, float distanceMeters)
        {
            if (isPlayer) return 32;
            var distance01 = Clamp01(Finite(distanceMeters) / RivalAudibleDistanceMeters);
            return 96 + (int)Math.Round(distance01 * 96f);
        }

        public static bool RivalVoiceAudible(float distanceMeters)
        {
            return Finite(distanceMeters) <= RivalAudibleDistanceMeters;
        }


        // ----------------------------------------------------------------
        // AAA audio wave: wind, skid/scrape, pass-by, dynamic music,
        // per-stage ambience, crowd and stinger policy. All pure math;
        // presentation components own the AudioSources.
        // ----------------------------------------------------------------

        /// <summary>Hard ceiling for summed dynamic-music layers (pre-duck).</summary>
        public const float MaxMusicLayerSum = 0.55f;

        /// <summary>Race progress (0..1 of the one lap) where the final-push music layer takes over.</summary>
        public const float FinalPushProgress = 0.78f;

        /// <summary>
        /// Exponential smoothing step for gains/pitches. Unlike linear
        /// MoveTowards this is frame-rate independent and settles like a
        /// real mixer fader instead of stopping abruptly.
        /// </summary>
        public static float Smooth(float current, float target, float deltaSeconds, float ratePerSecond)
        {
            var dt = Math.Max(0f, Finite(deltaSeconds));
            var rate = Math.Max(0f, Finite(ratePerSecond));
            var factor = 1f - (float)Math.Exp(-rate * dt);
            return Finite(current) + (Finite(target) - Finite(current)) * factor;
        }

        /// <summary>
        /// Listener wind rush. Silent in town speeds, dominant at top
        /// speed; player-only because wind is relative to the listener,
        /// not to a rival car.
        /// </summary>
        public static float WindGain(float speedKph, bool nitroActive, bool isPlayer)
        {
            if (!isPlayer) return 0f;
            var speed01 = Clamp01((Math.Abs(Finite(speedKph)) - 35f) / (ReferenceTopSpeedKph - 35f));
            var gain = 0.20f * (float)Math.Pow(speed01, 1.6);
            if (nitroActive) gain += 0.04f * speed01;
            return gain;
        }

        public static float WindPitch(float speedKph)
        {
            var speed01 = Clamp01((Math.Abs(Finite(speedKph)) - 35f) / (ReferenceTopSpeedKph - 35f));
            return 0.8f + speed01 * 0.7f;
        }

        /// <summary>
        /// Tire skid superset of drift: drifting is loudest, but hard
        /// braking and loaded cornering at speed also scrub audibly.
        /// </summary>
        public static float SkidGain(
            bool drifting, float speedKph, float steer01, bool braking, bool isPlayer)
        {
            var drift = DriftGain(drifting, speedKph, steer01, isPlayer);
            var speed = Math.Abs(Finite(speedKph));
            var steer = Clamp01(Math.Abs(Finite(steer01)));
            var budget = isPlayer ? 1f : 0.5f;
            var brakeScrub = braking && speed > 50f
                ? (0.03f + 0.07f * Clamp01((speed - 50f) / 130f)) * budget
                : 0f;
            var cornerScrub = steer > 0.72f && speed > 70f
                ? 0.05f * Clamp01((speed - 70f) / 110f) * Clamp01((steer - 0.72f) / 0.28f) * budget
                : 0f;
            return Math.Max(drift, Math.Max(brakeScrub, cornerScrub));
        }

        /// <summary>Sustained wall-scrape loop target from slide speed.</summary>
        public static ScrapeMix Scrape(float slideSpeedMetersPerSecond, bool isPlayer)
        {
            var severity = Clamp01((Finite(slideSpeedMetersPerSecond) - 5f) / 22f);
            return new ScrapeMix
            {
                Severity01 = severity,
                Gain = severity <= 0f
                    ? 0f
                    : (0.035f + 0.15f * (float)Math.Pow(severity, 1.2)) * (isPlayer ? 1f : 0.5f),
                Pitch = 0.85f + severity * 0.45f,
            };
        }

        /// <summary>
        /// Rival pass-by whoosh decision: fires once when a rival crosses
        /// the player's longitudinal plane close alongside at a real
        /// relative speed (either direction of overtake). Longitudinal
        /// is signed metres ahead of the player, lateral is signed metres
        /// to the player's right.
        /// </summary>
        public static PassByMix PassBy(
            float previousLongitudinalMeters,
            float longitudinalMeters,
            float lateralMeters,
            float relativeSpeedKph)
        {
            var prev = Finite(previousLongitudinalMeters);
            var current = Finite(longitudinalMeters);
            var lateral = Finite(lateralMeters);
            var relative = Math.Abs(Finite(relativeSpeedKph));
            var crossed = (prev > 0f && current <= 0f) || (prev < 0f && current >= 0f);
            var lateralAbs = Math.Abs(lateral);
            if (!crossed || lateralAbs > 14f || relative < 25f)
                return new PassByMix { Trigger = false, Gain = 0f, Pitch = 1f, Pan = 0f };

            var speed01 = Clamp01((relative - 25f) / 115f);
            var proximity = 1f - 0.55f * Clamp01(lateralAbs / 14f);
            return new PassByMix
            {
                Trigger = true,
                Gain = (0.10f + 0.26f * speed01) * proximity,
                Pitch = 0.92f + speed01 * 0.38f,
                Pan = lateral < 0f ? -0.8f : 0.8f,
            };
        }

        /// <summary>
        /// Dynamic music intensity target from race state: menu calm,
        /// countdown tension, race drive, final-push lift in the last
        /// sector (one-lap races: progress, not lap count), and a
        /// settle-back at results. Chasing (not leading) adds urgency.
        /// </summary>
        public static float MusicIntensity(
            bool racing, bool countdown, bool finished, float progress01, int position)
        {
            if (finished) return 0.25f;
            if (countdown) return 0.45f;
            if (!racing) return 0.12f;
            var progress = Clamp01(Finite(progress01));
            var intensity = 0.55f + 0.32f * SmoothStep(0.55f, 0.9f, progress);
            if (position > 1) intensity += 0.07f;
            return Clamp01(intensity);
        }

        /// <summary>Slow musical intensity glide; rises faster than it falls.</summary>
        public static float StepMusicIntensity(float current01, float target01, float deltaSeconds)
        {
            var current = Clamp01(Finite(current01));
            var target = Clamp01(Finite(target01));
            return Clamp01(Smooth(current, target, deltaSeconds, target > current ? 0.55f : 0.3f));
        }

        /// <summary>
        /// Calm / race / final-push layer gains for one intensity value.
        /// Layers are phase-aligned loops of identical length and tempo,
        /// so this crossfade never drifts or double-triggers a beat.
        /// </summary>
        public static MusicLayerMix MusicLayers(float intensity01)
        {
            var intensity = Clamp01(Finite(intensity01));
            var calm = 1f - SmoothStep(0f, 0.45f, intensity);
            var race = SmoothStep(0.15f, 0.55f, intensity) *
                       (1f - 0.55f * SmoothStep(0.7f, 1f, intensity));
            var final = SmoothStep(0.68f, 1f, intensity);
            var mix = new MusicLayerMix
            {
                CalmGain = 0.30f * calm,
                RaceGain = 0.34f * race,
                FinalGain = 0.38f * final,
            };
            if (mix.TotalGain > MaxMusicLayerSum)
            {
                var scale = MaxMusicLayerSum / mix.TotalGain;
                mix.CalmGain *= scale;
                mix.RaceGain *= scale;
                mix.FinalGain *= scale;
            }
            return mix;
        }

        /// <summary>
        /// Continuous sidechain-lite: music sits under a working engine
        /// even between impact/nitro duck events.
        /// </summary>
        public static float EngineDuck(float rpm01, float load01, bool nitroActive)
        {
            var duck = 0.18f * Clamp01(Finite(rpm01)) + 0.22f * Clamp01(Finite(load01));
            if (nitroActive) duck += 0.25f;
            return Clamp(duck, 0f, 0.55f);
        }

        /// <summary>Music gain with event ducking and engine sidechain combined.</summary>
        public static float MusicGainLayered(
            float layerGain, float master01, float music01, float eventDuck01, float engineDuck01)
        {
            return MusicGain(layerGain, master01, music01, eventDuck01) *
                   (1f - 0.45f * Clamp01(Finite(engineDuck01)));
        }

        /// <summary>Stage id (StageRegistry ids) to ambience identity.</summary>
        public static StageAmbienceKind AmbienceForStageId(string stageId)
        {
            if (string.IsNullOrWhiteSpace(stageId)) return StageAmbienceKind.Generic;
            var id = stageId.Trim().ToLowerInvariant();
            if (id.Contains("corniche")) return StageAmbienceKind.NileCorniche;
            if (id.Contains("downtown")) return StageAmbienceKind.Downtown;
            if (id.Contains("giza") || id.Contains("pyramid")) return StageAmbienceKind.Giza;
            if (id.Contains("ring")) return StageAmbienceKind.RingRoad;
            return StageAmbienceKind.Generic;
        }

        /// <summary>
        /// Ambience bed/detail gains. Speed masks ambience (wind and
        /// engine take over) but never fully silences the place identity.
        /// </summary>
        public static AmbienceMix Ambience(StageAmbienceKind kind, float speedKph)
        {
            float bed;
            float detail;
            float pitch;
            switch (kind)
            {
                case StageAmbienceKind.NileCorniche: bed = 0.16f; detail = 0.10f; pitch = 1f; break;
                case StageAmbienceKind.Downtown: bed = 0.18f; detail = 0.12f; pitch = 1f; break;
                case StageAmbienceKind.Giza: bed = 0.15f; detail = 0.08f; pitch = 0.94f; break;
                case StageAmbienceKind.RingRoad: bed = 0.17f; detail = 0.11f; pitch = 1.03f; break;
                default: bed = 0.12f; detail = 0.06f; pitch = 1f; break;
            }
            var masking = 1f - 0.55f * Clamp01(Math.Abs(Finite(speedKph)) / 180f);
            return new AmbienceMix
            {
                Kind = kind,
                BedGain = bed * masking,
                DetailGain = detail * masking,
                BedPitch = pitch,
            };
        }

        /// <summary>
        /// Crowd murmur: present at the start/finish area, swelling in
        /// the final sector and at results, quiet mid-course.
        /// </summary>
        public static float CrowdGain(bool racing, bool finished, float progress01)
        {
            if (finished) return 0.20f;
            if (!racing) return 0.05f;
            var progress = Clamp01(Finite(progress01));
            var startFinish = Math.Max(
                1f - SmoothStep(0f, 0.12f, progress),
                SmoothStep(0.78f, 1f, progress));
            return 0.025f + 0.15f * startFinish;
        }

        /// <summary>Checkpoint stinger rises in pitch as the lap progresses.</summary>
        public static float CheckpointStingerPitch(float progress01)
        {
            return 1f + 0.35f * Clamp01(Finite(progress01));
        }

        public const float CheckpointStingerGain = 0.30f;

        /// <summary>Contract guard for the AAA wave; mirrors ValidateContract.</summary>
        public static bool ValidateAaaContract()
        {
            for (var intensity = 0f; intensity <= 1.001f; intensity += 0.05f)
            {
                var layers = MusicLayers(intensity);
                if (layers.TotalGain > MaxMusicLayerSum + 0.0001f) return false;
                if (layers.CalmGain < 0f || layers.RaceGain < 0f || layers.FinalGain < 0f) return false;
            }
            if (MusicLayers(0.1f).CalmGain <= MusicLayers(0.1f).FinalGain) return false;
            if (MusicLayers(1f).FinalGain <= MusicLayers(1f).CalmGain) return false;
            if (WindGain(30f, false, true) != 0f) return false;
            if (WindGain(220f, true, true) <= WindGain(120f, false, true)) return false;
            if (WindGain(220f, true, false) != 0f) return false;
            if (EngineDuck(1f, 1f, true) > 0.55f) return false;
            var kinds = new[]
            {
                StageAmbienceKind.Generic, StageAmbienceKind.NileCorniche,
                StageAmbienceKind.Downtown, StageAmbienceKind.Giza,
                StageAmbienceKind.RingRoad,
            };
            foreach (var kind in kinds)
            {
                var slow = Ambience(kind, 0f);
                var fast = Ambience(kind, 220f);
                if (slow.BedGain <= 0f || fast.BedGain <= 0f) return false;
                if (fast.BedGain >= slow.BedGain) return false;
            }
            return true;
        }

        public struct HornMix
        {
            public bool Trigger;
            public float Gain;
            /// <summary>-1 = honking rival on the left, +1 = on the right.</summary>
            public float Pan;
            public float Duck01;
        }

        /// <summary>
        /// Rival horn decision (Q5 section 11): only a rival closing
        /// from directly behind in roughly the player's lane honks.
        /// Behind/lateral are signed metres in player space (behind is
        /// negative longitudinal), closing is rival-minus-player kph.
        /// Gain attenuates with distance so a far tailgater never
        /// sounds as loud as one on the bumper; the duck lets the
        /// horn read over music without masking the engine.
        /// </summary>
        public static HornMix Horn(
            float longitudinalMeters, float lateralMeters, float closingKph)
        {
            var longitudinal = Finite(longitudinalMeters);
            var lateral = Finite(lateralMeters);
            var closing = Finite(closingKph);
            var distance = (float)Math.Sqrt(
                longitudinal * longitudinal + lateral * lateral);
            if (longitudinal >= -4f || longitudinal <= -16f ||
                Math.Abs(lateral) > 3.5f || distance >= 18f || closing <= 8f)
                return new HornMix { Trigger = false, Gain = 0f, Pan = 0f, Duck01 = 0f };
            var proximity = 1f - Clamp01((distance - 4f) / 14f);
            return new HornMix
            {
                Trigger = true,
                Gain = 0.18f + 0.34f * proximity,
                Pan = Clamp(lateral / 3.5f, -0.7f, 0.7f),
                Duck01 = 0.10f + 0.10f * proximity,
            };
        }

        /// <summary>
        /// Music duck for a countdown step (3/2/1, 0 = GO). Invalid
        /// steps duck nothing: callers must not invent a placeholder
        /// beep for a step that has no SoundBank clip.
        /// </summary>
        public static float CountdownDuck01(int step)
        {
            if (step == 0) return 0.45f;
            return step >= 1 && step <= 3 ? 0.30f : 0f;
        }

        /// <summary>
        /// Q5 mix contract: ducking always lowers music but never
        /// silences it, the envelope attacks faster than it releases,
        /// near-miss/horn decisions are bounded, and settings volumes
        /// stay finite in [0,1].
        /// </summary>
        public static bool ValidateQ5MixContract()
        {
            var unducked = MusicGainLayered(0.4f, 0.9f, 0.85f, 0f, 0f);
            var ducked = MusicGainLayered(0.4f, 0.9f, 0.85f, 1f, 0.55f);
            if (!(ducked > 0f && ducked < unducked)) return false;
            if (StepDuck(0f, 1f, 0.05f) <= 1f - StepDuck(1f, 0f, 0.05f))
                return false;
            if (CountdownDuck01(0) <= CountdownDuck01(3)) return false;
            if (CountdownDuck01(4) != 0f || CountdownDuck01(-1) != 0f)
                return false;
            var horn = Horn(-6f, 0f, 20f);
            var farHorn = Horn(-15f, 0f, 20f);
            if (!horn.Trigger || horn.Gain <= farHorn.Gain) return false;
            if (Horn(-6f, 6f, 20f).Trigger) return false;   // next lane
            if (Horn(6f, 0f, 20f).Trigger) return false;    // ahead
            if (Horn(-6f, 0f, 4f).Trigger) return false;    // not closing
            if (Horn(float.NaN, float.NaN, float.NaN).Trigger) return false;
            if (PassBy(2f, -2f, 0f, 10f).Trigger) return false;
            if (!PassBy(2f, -2f, 3f, 60f).Trigger) return false;
            if (ClampVolume(float.NaN, 0.5f) != 0.5f) return false;
            if (ClampVolume(2f, 0.5f) != 1f || ClampVolume(-1f, 0.5f) != 0f)
                return false;
            return ValidateAaaContract();
        }

        /// <summary>Contract guard used by tests; true when budgets hold across the range.</summary>
        public static bool ValidateContract()
        {
            for (var speed = -30f; speed <= 260f; speed += 10f)
            {
                for (var throttle = 0f; throttle <= 1.001f; throttle += 0.25f)
                {
                    var mix = Engine(speed, throttle, throttle > 0.9f, true);
                    if (mix.Gear < 1 || mix.Gear > GearCount) return false;
                    if (mix.Rpm01 < 0.10f || mix.Rpm01 > 1f) return false;
                    if (mix.TotalGain > MaxEngineGainSum + 0.0001f) return false;
                    if (mix.IdleGain < 0f || mix.LoadGain < 0f || mix.NitroGain < 0f) return false;
                    if (mix.LowPitch <= 0f || mix.HighPitch > 2.26f) return false;
                }
            }
            var soft = Impact(5f);
            var hard = Impact(30f);
            return hard.Gain > soft.Gain && hard.Pitch < soft.Pitch && hard.Duck01 > soft.Duck01;
        }

        private static float Finite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static float Clamp(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        private static float Clamp01(float value)
        {
            return Clamp(value, 0f, 1f);
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            var t = Clamp01((value - edge0) / Math.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
