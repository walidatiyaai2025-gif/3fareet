using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure, allocation-free mix mathematics for UAUD-001/002/003.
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
            public float LowPitch;
            public float MidPitch;
            public float HighPitch;
            public float LowGain;
            public float MidGain;
            public float HighGain;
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

            var lowGain = (0.22f * (1f - rpm * 0.55f) + load * 0.035f) * voiceBudget;
            var midGain = (0.15f * (float)Math.Sin(Math.PI * Clamp01(rpm)) + load * 0.02f) * voiceBudget;
            var highGain = (0.20f * SmoothStep(0.45f, 1f, rpm) + load * 0.03f) * voiceBudget;

            var sum = lowGain + midGain + highGain;
            if (sum > MaxEngineGainSum)
            {
                var scale = MaxEngineGainSum / sum;
                lowGain *= scale;
                midGain *= scale;
                highGain *= scale;
            }

            return new EngineMix
            {
                Gear = gear,
                Rpm01 = rpm,
                Load01 = load,
                LowPitch = 0.68f + rpm * 0.75f,
                MidPitch = 0.85f + rpm * 1.05f,
                HighPitch = 1.00f + rpm * 1.25f,
                LowGain = lowGain,
                MidGain = midGain,
                HighGain = highGain,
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
                    if (mix.LowGain + mix.MidGain + mix.HighGain > MaxEngineGainSum + 0.0001f) return false;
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
