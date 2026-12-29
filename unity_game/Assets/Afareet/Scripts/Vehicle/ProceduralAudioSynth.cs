using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// AAA audio wave: every clip in the game is synthesized here, in
    /// code, from deterministic seeded recipes. No recorded samples, no
    /// copyrighted music, no binary WAV assets to ship or regenerate —
    /// the generator IS this file, so provenance is the source itself
    /// (see docs/AUDIO_PIPELINE.md). Loops are seamless by construction:
    /// integer-Hz partials complete whole cycles, and noise loops get an
    /// equal-power head/tail crossfade. Clips are built lazily once and
    /// cached; total footprint is a few MB at 22.05 kHz.
    /// </summary>
    public static class ProceduralAudioSynth
    {
        public const int SampleRate = 22050;

        private static AudioClip engineIdle;
        private static AudioClip engineLow;
        private static AudioClip engineMid;
        private static AudioClip engineHigh;
        private static AudioClip engineLoad;
        private static AudioClip engineNitro;
        private static AudioClip wind;
        private static AudioClip skid;
        private static AudioClip scrape;
        private static AudioClip nitroRush;
        private static AudioClip nitroBurst;
        private static AudioClip impactSoft;
        private static AudioClip impactHard;
        private static AudioClip whoosh;
        private static AudioClip checkpointStinger;
        private static AudioClip countdownBeep;
        private static AudioClip goTone;
        private static AudioClip finishWin;
        private static AudioClip finishLose;
        private static AudioClip uiClick;
        private static AudioClip crowd;
        private static readonly AudioClip[] AmbienceBeds = new AudioClip[5];
        private static readonly AudioClip[] AmbienceDetails = new AudioClip[5];
        private static readonly AudioClip[] MusicLayers = new AudioClip[3];

        // ---------------------------------------------------------------
        // Engine layers
        // ---------------------------------------------------------------

        /// <summary>Idle lope: low fundamental, strong firing pulse, uneven AM.</summary>
        public static AudioClip EngineIdleLoop() => engineIdle ??= BuildEngineLoop(
            "3Fareet Engine Idle", 46f, new[] { .46f, .26f, .14f, .07f, .04f },
            pulseHz: 23f, pulseDepth: .34f, lopeHz: 12f, lopeDepth: .16f, grit: .05f);

        public static AudioClip EngineLowLoop() => engineLow ??= BuildEngineLoop(
            "3Fareet Engine Low", 58f, new[] { .42f, .25f, .14f, .08f, .05f },
            pulseHz: 29f, pulseDepth: .18f, lopeHz: 0f, lopeDepth: 0f, grit: .10f);

        public static AudioClip EngineMidLoop() => engineMid ??= BuildEngineLoop(
            "3Fareet Engine Mid", 74f, new[] { .38f, .26f, .16f, .09f, .06f, .04f },
            pulseHz: 37f, pulseDepth: .14f, lopeHz: 0f, lopeDepth: 0f, grit: .14f);

        /// <summary>High-RPM scream: brighter harmonic stack, less pulse.</summary>
        public static AudioClip EngineHighLoop() => engineHigh ??= BuildEngineLoop(
            "3Fareet Engine High", 92f, new[] { .34f, .24f, .17f, .11f, .08f, .06f, .045f, .03f },
            pulseHz: 46f, pulseDepth: .10f, lopeHz: 0f, lopeDepth: 0f, grit: .18f);

        /// <summary>
        /// Throttle-load growl: formant-weighted harmonics (3rd/5th
        /// emphasized) plus intake noise. Silent on coast via policy.
        /// </summary>
        public static AudioClip EngineLoadLoop()
        {
            if (engineLoad != null) return engineLoad;
            var count = LoopSamples(1f, .05f);
            var data = new float[count];
            var state = 424242u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var tone =
                    Math.Sin(2 * Math.PI * 66 * t) * .30 +
                    Math.Sin(2 * Math.PI * 132 * t) * .18 +
                    Math.Sin(2 * Math.PI * 198 * t) * .24 +
                    Math.Sin(2 * Math.PI * 264 * t) * .10 +
                    Math.Sin(2 * Math.PI * 330 * t) * .14 +
                    Math.Sin(2 * Math.PI * 462 * t) * .06;
                var pulse = .82 + .18 * Math.Sin(2 * Math.PI * 33 * t);
                var white = NextWhite(ref state);
                lowpass += .10f * (white - lowpass);
                data[i] = SoftClip((float)(tone * pulse) * .62f + lowpass * .30f);
            }
            engineLoad = MakeMono("3Fareet Engine Load", CrossfadeLoop(data, .05f));
            return engineLoad;
        }

        /// <summary>Nitro layer: FM whine (integer sidebands) over pressure hiss.</summary>
        public static AudioClip EngineNitroLoop()
        {
            if (engineNitro != null) return engineNitro;
            var count = LoopSamples(1f, .05f);
            var data = new float[count];
            var state = 777001u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                // Carrier 990 Hz modulated at 110 Hz: all sidebands land
                // on integer Hz, so the 1 s loop cannot click.
                var whine = Math.Sin(2 * Math.PI * 990 * t +
                                     1.6 * Math.Sin(2 * Math.PI * 110 * t)) * .20;
                var white = NextWhite(ref state);
                lowpass += .35f * (white - lowpass);
                var hiss = (white - lowpass) * .30f;
                data[i] = SoftClip((float)whine + hiss);
            }
            engineNitro = MakeMono("3Fareet Engine Nitro", CrossfadeLoop(data, .05f));
            return engineNitro;
        }

        private static AudioClip BuildEngineLoop(
            string name, float baseHz, float[] harmonicWeights,
            float pulseHz, float pulseDepth, float lopeHz, float lopeDepth, float grit)
        {
            const int count = SampleRate; // 1 s; integer partials loop exactly.
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var tone = 0.0;
                for (var h = 0; h < harmonicWeights.Length; h++)
                    tone += Math.Sin(2 * Math.PI * baseHz * (h + 1) * t) * harmonicWeights[h];
                var pulse = 1.0 - pulseDepth + pulseDepth * Math.Sin(2 * Math.PI * pulseHz * t);
                var lope = lopeHz > 0f
                    ? 1.0 - lopeDepth + lopeDepth * Math.Sin(2 * Math.PI * lopeHz * t)
                    : 1.0;
                var texture = Math.Sin(2 * Math.PI * baseHz * (harmonicWeights.Length + 2) * t) * grit;
                data[i] = SoftClip((float)((tone + texture) * pulse * lope) * .72f);
            }
            return MakeMono(name, data);
        }

        // ---------------------------------------------------------------
        // Wind / tires / scrape / nitro
        // ---------------------------------------------------------------

        /// <summary>Listener wind: breathing filtered noise, 2 s loop.</summary>
        public static AudioClip WindLoop()
        {
            if (wind != null) return wind;
            var count = LoopSamples(2f, .12f);
            var data = new float[count];
            var state = 13579u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                // One full LFO cycle per loop keeps the seam exact.
                var breath = .72f + .28f * (float)Math.Sin(2 * Math.PI * .5 * t);
                var coefficient = .05f + .05f * breath;
                var white = NextWhite(ref state);
                lowpass += coefficient * (white - lowpass);
                var body = lowpass * 1.5f;
                var edge = (white - lowpass) * .10f * breath;
                data[i] = SoftClip((body + edge) * breath * .8f);
            }
            wind = MakeMono("3Fareet Wind", CrossfadeLoop(data, .12f));
            return wind;
        }

        /// <summary>Tire skid: resonant band noise plus squeal partials.</summary>
        public static AudioClip SkidLoop()
        {
            if (skid != null) return skid;
            var count = LoopSamples(1f, .05f);
            var data = new float[count];
            var state = 12345u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .42f * (white - lowpass);
                var band = white - lowpass;
                var squeal =
                    Math.Sin(2 * Math.PI * 1250 * t) * .10 +
                    Math.Sin(2 * Math.PI * 1875 * t) * .05;
                var flutter = .86 + .14 * Math.Sin(2 * Math.PI * 25 * t);
                data[i] = SoftClip((float)((band * .62 + squeal) * flutter));
            }
            skid = MakeMono("3Fareet Tire Skid", CrossfadeLoop(data, .05f));
            return skid;
        }

        /// <summary>Sustained metal scrape loop; gain follows slide severity.</summary>
        public static AudioClip ScrapeLoop()
        {
            if (scrape != null) return scrape;
            var count = LoopSamples(1f, .05f);
            var data = new float[count];
            var state = 24680u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .26f * (white - lowpass);
                var band = white - lowpass;
                var metal =
                    Math.Sin(2 * Math.PI * 730 * t) * .07 +
                    Math.Sin(2 * Math.PI * 1180 * t) * .045 +
                    Math.Sin(2 * Math.PI * 1730 * t) * .03;
                var judder = .8 + .2 * Math.Sin(2 * Math.PI * 31 * t);
                data[i] = SoftClip((float)((band * .55 + metal) * judder));
            }
            scrape = MakeMono("3Fareet Scrape Loop", CrossfadeLoop(data, .05f));
            return scrape;
        }

        public static AudioClip NitroRushLoop() =>
            nitroRush ??= BuildNoiseLoop("3Fareet Nitro Rush", 1f, .30f, .34f, 67890u);

        /// <summary>Nitro activation burst: rising pressure sweep with sub thump.</summary>
        public static AudioClip NitroBurst()
        {
            if (nitroBurst != null) return nitroBurst;
            var count = Mathf.RoundToInt(SampleRate * .34f);
            var data = new float[count];
            var state = 97531u;
            var lowpass = 0f;
            var phase = 0.0;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var n = i / (float)count;
                var frequency = 180f + 720f * n * n;
                phase += 2 * Math.PI * frequency / SampleRate;
                var envelope = Math.Sin(Math.PI * Math.Min(1f, n * 1.12f));
                var white = NextWhite(ref state);
                lowpass += (.08f + .3f * n) * (white - lowpass);
                var sub = Math.Sin(2 * Math.PI * 58 * t) * Math.Exp(-n * 7f) * .34;
                data[i] = SoftClip((float)(Math.Sin(phase) * envelope * .42 + sub) +
                                   lowpass * (float)envelope * .38f);
            }
            nitroBurst = MakeMono("3Fareet Nitro Burst", data);
            return nitroBurst;
        }

        // ---------------------------------------------------------------
        // Impacts / whoosh / stingers
        // ---------------------------------------------------------------

        /// <summary>Light contact thud: short body knock, little crunch.</summary>
        public static AudioClip ImpactSoft() => impactSoft ??= BuildImpact(
            "3Fareet Impact Soft", .18f, 96f, .40f, .30f, 111213u);

        /// <summary>Heavy crash: deep body, long crunch, metal ring.</summary>
        public static AudioClip ImpactHard() => impactHard ??= BuildImpact(
            "3Fareet Impact Hard", .42f, 54f, .62f, .72f, 987654u);

        private static AudioClip BuildImpact(
            string name, float duration, float bodyHz, float bodyGain, float crunchGain, uint seed)
        {
            var count = Mathf.RoundToInt(SampleRate * duration);
            var data = new float[count];
            var state = seed;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var n = i / (float)count;
                var envelope = Math.Exp(-n * 5.2f);
                var white = NextWhite(ref state);
                lowpass += .20f * (white - lowpass);
                // Body pitch drops as the panel deforms.
                var body = Math.Sin(2 * Math.PI * bodyHz * (1f - .35f * n) * t) * bodyGain;
                var crunch = lowpass * crunchGain * Math.Exp(-n * 8f);
                var metal = (Math.Sin(2 * Math.PI * 730 * t) * .13 +
                             Math.Sin(2 * Math.PI * 1180 * t) * .07) * Math.Exp(-n * 6f);
                data[i] = SoftClip((float)((body + crunch + metal) * envelope));
            }
            return MakeMono(name, data);
        }

        /// <summary>
        /// Rival pass-by whoosh: band noise swelling through a rising
        /// then falling filter, the classic doppler pass shape. Stereo
        /// placement is done with source pan at trigger time.
        /// </summary>
        public static AudioClip Whoosh()
        {
            if (whoosh != null) return whoosh;
            var count = Mathf.RoundToInt(SampleRate * .55f);
            var data = new float[count];
            var state = 555111u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var n = i / (float)count;
                var envelope = Math.Pow(Math.Sin(Math.PI * n), 1.6);
                var coefficient = .06f + .5f * (float)Math.Sin(Math.PI * n);
                var white = NextWhite(ref state);
                lowpass += coefficient * (white - lowpass);
                var band = white - lowpass;
                data[i] = SoftClip((lowpass * 1.1f + band * .55f) * (float)envelope * .9f);
            }
            whoosh = MakeMono("3Fareet Rival Pass By", data);
            return whoosh;
        }

        /// <summary>Checkpoint chime: bright two-note confirmation.</summary>
        public static AudioClip CheckpointStinger()
        {
            if (checkpointStinger != null) return checkpointStinger;
            var count = Mathf.RoundToInt(SampleRate * .36f);
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var first = Tone(880f, t, 0f, .20f) * .42;
                var second = Tone(1318.5f, t, .09f, .27f) * .40;
                var sparkle = Tone(2637f, t, .09f, .18f) * .10;
                data[i] = SoftClip((float)(first + second + sparkle));
            }
            checkpointStinger = MakeMono("3Fareet Checkpoint", data);
            return checkpointStinger;
        }

        /// <summary>
        /// Countdown cue fallback (bank clip is primary): layered
        /// struck tone -- fundamental + octave + fifth partials, a
        /// sub thump and a filtered noise tick on the attack -- so
        /// even the synth path is never a placeholder beep (s11).
        /// </summary>
        public static AudioClip CountdownBeep()
        {
            if (countdownBeep != null) return countdownBeep;
            var count = Mathf.RoundToInt(SampleRate * .28f);
            var data = new float[count];
            var state = 246813579u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .30f * (white - lowpass);
                var tick = (white - lowpass) * (float)Math.Exp(-t * 90f) * .22f;
                data[i] = SoftClip((float)(
                    Tone(440f, t, 0f, .24f) * .42 +
                    Tone(660f, t, 0f, .18f) * .18 +
                    Tone(880f, t, 0f, .16f) * .16 +
                    Tone(110f, t, 0f, .24f) * .26) + tick);
            }
            countdownBeep = MakeMono("3Fareet Countdown Cue", data);
            return countdownBeep;
        }

        /// <summary>GO: major chord stab over a sub thump.</summary>
        public static AudioClip GoTone()
        {
            if (goTone != null) return goTone;
            var count = Mathf.RoundToInt(SampleRate * .55f);
            var data = new float[count];
            var state = 135792468u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .22f * (white - lowpass);
                var swell = lowpass * (float)Math.Exp(-t * 7f) * .30f;
                data[i] = SoftClip((float)(
                    Tone(880f, t, 0f, .55f) * .34 +
                    Tone(1108.7f, t, 0f, .55f) * .26 +
                    Tone(1318.5f, t, 0f, .55f) * .26 +
                    Tone(220f, t, 0f, .40f) * .30) + swell);
            }
            goTone = MakeMono("3Fareet Go", data);
            return goTone;
        }

        public static AudioClip FinishWin() => finishWin ??= BuildFinish(
            "3Fareet Finish Win", new[] { 0, 4, 7, 12, 16, 19, 24 }, true);

        public static AudioClip FinishLose() => finishLose ??= BuildFinish(
            "3Fareet Finish Lose", new[] { 7, 4, 0, -5 }, false);

        private static AudioClip BuildFinish(string name, int[] semitones, bool celebratory)
        {
            var noteSeconds = celebratory ? .15f : .20f;
            var tailSeconds = celebratory ? .7f : .5f;
            var count = Mathf.RoundToInt(SampleRate * (noteSeconds * semitones.Length + tailSeconds));
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var sample = 0.0;
                for (var n = 0; n < semitones.Length; n++)
                {
                    var hz = 440f * Math.Pow(2, semitones[n] / 12.0);
                    sample += Tone((float)hz, t, n * noteSeconds, .55f) * .30;
                    sample += Tone((float)(hz * 2), t, n * noteSeconds, .35f) * .10;
                }
                if (celebratory)
                {
                    // Final chord pad under the last notes.
                    var start = noteSeconds * (semitones.Length - 2);
                    sample += Tone(440f, t, start, 1.0f) * .14;
                    sample += Tone(659.3f, t, start, 1.0f) * .12;
                    sample += Tone(880f, t, start, 1.0f) * .10;
                }
                data[i] = SoftClip((float)sample);
            }
            return MakeMono(name, data);
        }

        public static AudioClip UiClick()
        {
            if (uiClick != null) return uiClick;
            var count = Mathf.RoundToInt(SampleRate * .06f);
            var data = new float[count];
            var state = 975318642u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .45f * (white - lowpass);
                var tick = (white - lowpass) * (float)Math.Exp(-t * 160f) * .30f;
                data[i] = SoftClip((float)(Tone(1250f, t, 0f, .06f) * .38 +
                                           Tone(2500f, t, 0f, .04f) * .12) + tick);
            }
            uiClick = MakeMono("3Fareet UI Click", data);
            return uiClick;
        }

        /// <summary>Decaying sine partial starting at an offset; zero before it.</summary>
        private static double Tone(float hz, float t, float start, float decaySeconds)
        {
            var local = t - start;
            if (local < 0f) return 0.0;
            var envelope = Math.Exp(-local / Math.Max(.01f, decaySeconds) * 3f);
            var attack = Math.Min(1.0, local / .004);
            return Math.Sin(2 * Math.PI * hz * local) * envelope * attack;
        }

        // ---------------------------------------------------------------
        // Stage ambience (stereo beds + sparse detail, 6 s loops)
        // ---------------------------------------------------------------

        public static AudioClip AmbienceBed(AudioMixPolicy.StageAmbienceKind kind)
        {
            var index = Mathf.Clamp((int)kind, 0, AmbienceBeds.Length - 1);
            if (AmbienceBeds[index] != null) return AmbienceBeds[index];
            AmbienceBeds[index] = BuildAmbienceBed(kind);
            return AmbienceBeds[index];
        }

        public static AudioClip AmbienceDetail(AudioMixPolicy.StageAmbienceKind kind)
        {
            var index = Mathf.Clamp((int)kind, 0, AmbienceDetails.Length - 1);
            if (AmbienceDetails[index] != null) return AmbienceDetails[index];
            AmbienceDetails[index] = BuildAmbienceDetail(kind);
            return AmbienceDetails[index];
        }

        private static AudioClip BuildAmbienceBed(AudioMixPolicy.StageAmbienceKind kind)
        {
            const float duration = 6f;
            var count = LoopSamples(duration, .25f);
            var left = new float[count];
            var right = new float[count];
            // Bed recipe per place: filter openness, swell rate/depth,
            // and a low rumble component. Corniche = soft water lap,
            // Downtown = traffic rumble, Giza = open desert wind,
            // Ring Road = broad highway wash.
            float coefficient, swellCycles, swellDepth, rumbleGain, gain;
            uint seed;
            string name;
            switch (kind)
            {
                case AudioMixPolicy.StageAmbienceKind.NileCorniche:
                    coefficient = .045f; swellCycles = 3f; swellDepth = .38f;
                    rumbleGain = .25f; gain = .85f; seed = 10101u;
                    name = "3Fareet Ambience Corniche Water"; break;
                case AudioMixPolicy.StageAmbienceKind.Downtown:
                    coefficient = .07f; swellCycles = 2f; swellDepth = .22f;
                    rumbleGain = .85f; gain = .8f; seed = 20202u;
                    name = "3Fareet Ambience Downtown Traffic"; break;
                case AudioMixPolicy.StageAmbienceKind.Giza:
                    coefficient = .11f; swellCycles = 2f; swellDepth = .45f;
                    rumbleGain = .15f; gain = .75f; seed = 30303u;
                    name = "3Fareet Ambience Giza Wind"; break;
                case AudioMixPolicy.StageAmbienceKind.RingRoad:
                    coefficient = .16f; swellCycles = 4f; swellDepth = .30f;
                    rumbleGain = .55f; gain = .8f; seed = 40404u;
                    name = "3Fareet Ambience Ring Highway"; break;
                default:
                    coefficient = .06f; swellCycles = 2f; swellDepth = .25f;
                    rumbleGain = .45f; gain = .7f; seed = 50505u;
                    name = "3Fareet Ambience City Night"; break;
            }

            FillBedChannel(left, seed, coefficient, swellCycles, swellDepth, rumbleGain, gain, duration);
            FillBedChannel(right, seed * 7u + 13u, coefficient * 1.08f,
                swellCycles, swellDepth, rumbleGain, gain, duration);
            return MakeStereo(name, CrossfadeLoop(left, .25f), CrossfadeLoop(right, .25f));
        }

        private static void FillBedChannel(
            float[] data, uint seed, float coefficient, float swellCycles,
            float swellDepth, float rumbleGain, float gain, float duration)
        {
            var state = seed == 0u ? 1u : seed;
            var lowpass = 0f;
            var rumble = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = i / (float)SampleRate;
                // Integer swell cycles per loop keep the seam exact.
                var swell = 1f - swellDepth +
                            swellDepth * (float)Math.Sin(2 * Math.PI * swellCycles * t / duration);
                var white = NextWhite(ref state);
                lowpass += coefficient * (white - lowpass);
                rumble += .012f * (white - rumble);
                var wash = lowpass * 1.6f + (white - lowpass) * .05f;
                data[i] = SoftClip((wash * swell + rumble * rumbleGain * 1.4f) * gain);
            }
        }

        private static AudioClip BuildAmbienceDetail(AudioMixPolicy.StageAmbienceKind kind)
        {
            const float duration = 6f;
            var count = LoopSamples(duration, .2f);
            var left = new float[count];
            var right = new float[count];
            string name;
            switch (kind)
            {
                case AudioMixPolicy.StageAmbienceKind.NileCorniche:
                    name = "3Fareet Ambience Corniche Birds";
                    // Sparse dawn-chorus chirps, alternating sides.
                    AddChirp(left, right, .7f, 2400f, 3300f, -.6f, .16f);
                    AddChirp(left, right, 2.3f, 2900f, 2200f, .55f, .13f);
                    AddChirp(left, right, 4.1f, 2600f, 3500f, -.35f, .18f);
                    AddChirp(left, right, 5.25f, 3100f, 2600f, .7f, .11f);
                    break;
                case AudioMixPolicy.StageAmbienceKind.Downtown:
                    name = "3Fareet Ambience Downtown Horns";
                    // Distant two-tone horns, soft and low-passed by gain.
                    AddHorn(left, right, 1.2f, 370f, 466f, -.5f, .14f);
                    AddHorn(left, right, 3.8f, 392f, 494f, .6f, .11f);
                    AddHorn(left, right, 5.1f, 349f, 440f, .2f, .09f);
                    break;
                case AudioMixPolicy.StageAmbienceKind.Giza:
                    name = "3Fareet Ambience Giza Gusts";
                    AddGust(left, right, .9f, 1.6f, -.4f, .5f, 60606u);
                    AddGust(left, right, 3.6f, 2.0f, .45f, .62f, 70707u);
                    break;
                case AudioMixPolicy.StageAmbienceKind.RingRoad:
                    name = "3Fareet Ambience Ring Passes";
                    // Traffic passing on the adjacent carriageway.
                    AddGust(left, right, 1.0f, 1.1f, -1f, .55f, 80808u);
                    AddGust(left, right, 4.0f, 1.3f, 1f, .48f, 90909u);
                    break;
                default:
                    name = "3Fareet Ambience City Detail";
                    AddHorn(left, right, 2.0f, 370f, 466f, -.3f, .08f);
                    AddChirp(left, right, 4.4f, 2500f, 3200f, .4f, .09f);
                    break;
            }
            return MakeStereo(name, CrossfadeLoop(left, .2f), CrossfadeLoop(right, .2f));
        }

        private static void AddChirp(
            float[] left, float[] right, float start, float fromHz, float toHz, float pan, float gain)
        {
            const float chirpSeconds = .16f;
            var startSample = Mathf.RoundToInt(start * SampleRate);
            var length = Mathf.RoundToInt(chirpSeconds * SampleRate);
            var phase = 0.0;
            for (var i = 0; i < length && startSample + i < left.Length; i++)
            {
                var n = i / (float)length;
                var hz = fromHz + (toHz - fromHz) * n;
                phase += 2 * Math.PI * hz / SampleRate;
                var envelope = Math.Sin(Math.PI * n);
                var sample = (float)(Math.Sin(phase) * envelope) * gain;
                AddPanned(left, right, startSample + i, sample, pan);
            }
        }

        private static void AddHorn(
            float[] left, float[] right, float start, float hzA, float hzB, float pan, float gain)
        {
            const float hornSeconds = .55f;
            var startSample = Mathf.RoundToInt(start * SampleRate);
            var length = Mathf.RoundToInt(hornSeconds * SampleRate);
            for (var i = 0; i < length && startSample + i < left.Length; i++)
            {
                var t = i / (float)SampleRate;
                var n = i / (float)length;
                var envelope = Math.Sin(Math.PI * Math.Min(1f, n * 1.15f));
                var sample = (float)((Math.Sin(2 * Math.PI * hzA * t) +
                                      Math.Sin(2 * Math.PI * hzB * t)) * .5 * envelope) * gain;
                AddPanned(left, right, startSample + i, sample, pan);
            }
        }

        /// <summary>Noise swell that pans across (panFrom -1..1 sweeps to the opposite side).</summary>
        private static void AddGust(
            float[] left, float[] right, float start, float seconds, float panFrom, float gain, uint seed)
        {
            var startSample = Mathf.RoundToInt(start * SampleRate);
            var length = Mathf.RoundToInt(seconds * SampleRate);
            var state = seed == 0u ? 1u : seed;
            var lowpass = 0f;
            for (var i = 0; i < length && startSample + i < left.Length; i++)
            {
                var n = i / (float)length;
                var envelope = (float)Math.Pow(Math.Sin(Math.PI * n), 1.5);
                var white = NextWhite(ref state);
                lowpass += (.05f + .16f * envelope) * (white - lowpass);
                var sample = (lowpass * 1.5f + (white - lowpass) * .08f) * envelope * gain;
                AddPanned(left, right, startSample + i, sample, panFrom * (1f - 2f * n));
            }
        }

        private static void AddPanned(float[] left, float[] right, int index, float sample, float pan)
        {
            var clamped = Mathf.Clamp(pan, -1f, 1f);
            left[index] += sample * (1f - Math.Max(0f, clamped)) ;
            right[index] += sample * (1f + Math.Min(0f, clamped));
        }

        /// <summary>Crowd murmur: modulated band noise with sparse claps, stereo.</summary>
        public static AudioClip CrowdLoop()
        {
            if (crowd != null) return crowd;
            const float duration = 4f;
            var count = LoopSamples(duration, .2f);
            var left = new float[count];
            var right = new float[count];
            FillCrowdChannel(left, 112233u, duration);
            FillCrowdChannel(right, 445566u, duration);
            // Sparse hand-claps at deterministic moments.
            AddClaps(left, right, new[] { .4f, 1.15f, 1.9f, 2.65f, 3.3f });
            crowd = MakeStereo("3Fareet Crowd",
                CrossfadeLoop(left, .2f), CrossfadeLoop(right, .2f));
            return crowd;
        }

        private static void FillCrowdChannel(float[] data, uint seed, float duration)
        {
            var state = seed;
            var lowpass = 0f;
            var band = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextWhite(ref state);
                lowpass += .18f * (white - lowpass);
                band += .05f * ((white - lowpass) - band);
                // Voice-like murmur wobble; integer cycles per loop.
                var wobble = .75f +
                             .14f * (float)Math.Sin(2 * Math.PI * 3 * t / duration) +
                             .11f * (float)Math.Sin(2 * Math.PI * 7 * t / duration + 1.3f);
                data[i] = SoftClip(band * 2.4f * wobble);
            }
        }

        private static void AddClaps(float[] left, float[] right, float[] times)
        {
            var state = 778899u;
            foreach (var time in times)
            {
                var startSample = Mathf.RoundToInt(time * SampleRate);
                var length = Mathf.RoundToInt(.05f * SampleRate);
                var pan = NextWhite(ref state) * .7f;
                for (var i = 0; i < length && startSample + i < left.Length; i++)
                {
                    var n = i / (float)length;
                    var sample = NextWhite(ref state) * (float)Math.Exp(-n * 6f) * .10f;
                    AddPanned(left, right, startSample + i, sample, pan);
                }
            }
        }

        // ---------------------------------------------------------------
        // Dynamic music layers (phase-aligned stereo loops)
        // ---------------------------------------------------------------

        public const float MusicBpm = 100f;
        public const int MusicBeats = 16;

        /// <summary>
        /// One of three phase-aligned music layers (0 calm, 1 race,
        /// 2 final push). Identical length, tempo, key and chord
        /// progression — original Rap x Shaabi-flavoured synthesis, no
        /// samples — so intensity crossfades never drift off the beat.
        /// </summary>
        public static AudioClip MusicLayer(int layer)
        {
            var index = Mathf.Clamp(layer, 0, 2);
            if (MusicLayers[index] != null) return MusicLayers[index];
            MusicLayers[index] = BuildMusicLayer(index);
            return MusicLayers[index];
        }

        // Original motif in a hijaz-flavoured scale (semitone offsets).
        private static readonly int[] BassNotes = { 0, 0, 3, 2, 0, 5, 3, 2 };
        private static readonly int[] LeadNotes = { 0, 1, 4, 5, 4, 1, 0, -2 };

        private static AudioClip BuildMusicLayer(int layer)
        {
            var beatSeconds = 60f / MusicBpm;
            var count = LoopSamples(beatSeconds * MusicBeats, .06f);
            var left = new float[count];
            var right = new float[count];
            var state = 314159u;
            var hatLowpass = 0f;

            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var beatPosition = t / beatSeconds;
                var beatIndex = Mathf.FloorToInt(beatPosition) % MusicBeats;
                var withinBeat = (beatPosition - Mathf.Floor(beatPosition)) * beatSeconds;
                var eighth = Mathf.FloorToInt(beatPosition * 2f);
                var withinEighth = (beatPosition * 2f - eighth) * beatSeconds * .5f;
                var sixteenth = Mathf.FloorToInt(beatPosition * 4f);
                var withinSixteenth = (beatPosition * 4f - sixteenth) * beatSeconds * .25f;

                var bassSemitone = BassNotes[beatIndex % BassNotes.Length] - 12;
                var bassHz = 220f * Math.Pow(2, bassSemitone / 12.0);
                var leadSemitone = LeadNotes[eighth % LeadNotes.Length];
                var leadHz = 330f * Math.Pow(2, leadSemitone / 12.0);

                double center = 0, side = 0;

                if (layer == 0)
                {
                    // Calm: warm pad (root+fifth), soft bass pulse, sparse lead.
                    var barPosition = (beatIndex % 4) / 4f + withinBeat / (beatSeconds * 4f);
                    var padEnvelope = Math.Sin(Math.PI * Math.Min(1f, barPosition * 1.08f));
                    var rootHz = 220f * Math.Pow(2, BassNotes[(beatIndex / 4) * 2 % BassNotes.Length] / 12.0);
                    center += (Math.Sin(2 * Math.PI * rootHz * t) * .10 +
                               Math.Sin(2 * Math.PI * rootHz * 1.5 * t) * .07) * padEnvelope;
                    side += Math.Sin(2 * Math.PI * rootHz * 2 * t + .6) * .045 * padEnvelope;
                    if (beatIndex % 2 == 0)
                        center += Math.Sin(2 * Math.PI * bassHz * t) *
                                  Math.Exp(-withinBeat * 5f) * .16;
                    if (eighth % 2 == 0)
                        center += Math.Sin(2 * Math.PI * leadHz * t) *
                                  Math.Exp(-withinEighth * 4f) * .07;
                }
                else
                {
                    // Race / final: kick, clap, hats, 808-style bass,
                    // darbuka-flavoured offbeat blips, lead motif.
                    var kickHz = 58f + 70f * Math.Exp(-withinBeat * 30f);
                    center += Math.Sin(2 * Math.PI * kickHz * withinBeat) *
                              Math.Exp(-withinBeat * 13f) * .42;
                    if (beatIndex % 4 == 1 || beatIndex % 4 == 3)
                    {
                        center += Math.Sin(2 * Math.PI * 1250 * t) *
                                  Math.Exp(-withinBeat * 26f) * .10;
                        center += Math.Sin(2 * Math.PI * 1900 * t) *
                                  Math.Exp(-withinBeat * 34f) * .05;
                    }
                    center += Math.Sin(2 * Math.PI * bassHz * t) * .17;
                    center += Math.Sin(2 * Math.PI * bassHz * 2 * t) * .04;

                    // Hats: high-passed noise ticks. Final layer doubles them.
                    var white = NextWhite(ref state);
                    hatLowpass += .55f * (white - hatLowpass);
                    var hat = (white - hatLowpass);
                    var hatEnvelope = layer == 2
                        ? Math.Exp(-withinSixteenth * 60f)
                        : Math.Exp(-withinEighth * 44f);
                    side += hat * hatEnvelope * (layer == 2 ? .13 : .10);

                    // Darbuka-flavoured tek: short pitch-drop blip offbeat.
                    if (eighth % 2 == 1)
                    {
                        var tekHz = 420f + 260f * Math.Exp(-withinEighth * 60f);
                        center += Math.Sin(2 * Math.PI * tekHz * withinEighth) *
                                  Math.Exp(-withinEighth * 42f) * .09;
                    }

                    var leadGain = eighth % 2 == 0 ? .11 : .075;
                    center += Math.Sin(2 * Math.PI * leadHz * t) * leadGain;
                    side += Math.Sin(2 * Math.PI * leadHz * 2 * t + .4) * leadGain * .35;

                    if (layer == 2)
                    {
                        // Final push: octave lead, sub pulse on every
                        // beat, and a rising shimmer over the last bar.
                        center += Math.Sin(2 * Math.PI * leadHz * 2 * t) * .055;
                        center += Math.Sin(2 * Math.PI * 55 * t) *
                                  Math.Exp(-withinBeat * 9f) * .16;
                        if (beatIndex >= 12)
                        {
                            var rise = (beatIndex - 12 + withinBeat / beatSeconds) / 4f;
                            side += Math.Sin(2 * Math.PI * (660f + 660f * rise) * t) *
                                    .035 * rise;
                        }
                    }
                }

                left[i] = SoftClip((float)(center + side));
                right[i] = SoftClip((float)(center - side));
            }

            var names = new[] { "3Fareet Music Calm", "3Fareet Music Race", "3Fareet Music Final" };
            return MakeStereo(names[layer],
                CrossfadeLoop(left, .06f), CrossfadeLoop(right, .06f));
        }

        // ---------------------------------------------------------------
        // Shared helpers
        // ---------------------------------------------------------------

        private static AudioClip BuildNoiseLoop(
            string name, float duration, float coefficient, float resonance, uint seed)
        {
            var count = LoopSamples(duration, .05f);
            var data = new float[count];
            var state = seed == 0u ? 1u : seed;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var white = NextWhite(ref state);
                lowpass += coefficient * (white - lowpass);
                data[i] = SoftClip(lowpass * .6f + (white - lowpass) * resonance);
            }
            return MakeMono(name, CrossfadeLoop(data, .05f));
        }

        /// <summary>Deterministic LCG white noise in [-1, 1).</summary>
        private static float NextWhite(ref uint state)
        {
            state = state * 1664525u + 1013904223u;
            return ((state >> 9) & 0x7FFFFF) / 4194303.5f - 1f;
        }

        /// <summary>Soft saturation instead of hard clipping.</summary>
        private static float SoftClip(float value)
        {
            return value / (1f + Math.Abs(value) * .35f);
        }

        /// <summary>
        /// Seamless-loop crossfade. Callers render fadeSeconds of extra
        /// continuation past the loop end; that continuation is blended
        /// into the head and trimmed, so the last loop sample flows into
        /// the first exactly as the generator produced them — no click
        /// even on decorrelated noise. Returns the trimmed loop.
        /// </summary>
        private static float[] CrossfadeLoop(float[] data, float fadeSeconds)
        {
            var fade = Math.Min(data.Length / 4, Mathf.RoundToInt(SampleRate * fadeSeconds));
            if (fade <= 0) return data;
            var loopLength = data.Length - fade;
            for (var i = 0; i < fade; i++)
            {
                var t = i / (float)fade;
                data[i] = data[loopLength + i] * (1f - t) + data[i] * t;
            }
            var trimmed = new float[loopLength];
            Array.Copy(data, trimmed, loopLength);
            return trimmed;
        }

        private static int LoopSamples(float durationSeconds, float fadeSeconds)
        {
            return Mathf.RoundToInt(SampleRate * (durationSeconds + fadeSeconds));
        }

        private static AudioClip MakeMono(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeStereo(string name, float[] left, float[] right)
        {
            var interleaved = new float[left.Length * 2];
            for (var i = 0; i < left.Length; i++)
            {
                interleaved[i * 2] = left[i];
                interleaved[i * 2 + 1] = right[i];
            }
            var clip = AudioClip.Create(name, left.Length, 2, SampleRate, false);
            clip.SetData(interleaved, 0);
            return clip;
        }
    }
}
