using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// UAUD-002: drift/nitro/collision SFX with intensity-scaled gains
    /// from AudioMixPolicy, deterministic filtered-noise procedural clips
    /// (seamless loops, no copyrighted samples), persisted volume
    /// settings, shared pause truth, rival voice culling, and music
    /// ducking requests on impacts and nitro bursts.
    /// </summary>
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class VehicleDrivingSfxPresentation : MonoBehaviour
    {
        private static AudioClip driftClip;
        private static AudioClip nitroLoopClip;
        private static AudioClip nitroBurstClip;
        private static AudioClip impactClip;
        private static AudioClip scrapeClip;

        private ArcadeCarController car;
        private AudioSource driftSource;
        private AudioSource nitroSource;
        private AudioSource oneShotSource;
        private bool isPlayer;
        private bool nitroWasActive;
        private bool sourcesPaused;
        private bool voicesCulled;
        private float nextImpactTime;
        private float nextScrapeTime;
        private float nextPriorityScan;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            driftClip ??= BuildNoiseLoop("3Fareet Drift Squeal", 1.0f, 1400f, .55f, 12345u);
            nitroLoopClip ??= BuildNoiseLoop("3Fareet Nitro Rush", 1.0f, 420f, .30f, 67890u);
            nitroBurstClip ??= BuildBurst("3Fareet Nitro Burst", .28f, 180f, 880f);
            impactClip ??= BuildImpact();
            scrapeClip ??= BuildNoiseLoop("3Fareet Scrape", .30f, 900f, .45f, 24680u);

            isPlayer = gameObject.name.Contains("PLAYER HERO");
            driftSource = CreateLoop("Drift SFX", driftClip);
            nitroSource = CreateLoop("Nitro SFX", nitroLoopClip);
            oneShotSource = CreateSource("Driving One Shots");
            driftSource.Play();
            nitroSource.Play();
        }

        private void Update()
        {
            if (car == null || driftSource == null) return;

            if (AudioSettings.IsPaused)
            {
                SetSourcesPaused(true);
                return;
            }
            SetSourcesPaused(false);
            UpdateVoiceBudget();
            if (voicesCulled) return;

            var settingsGain = AudioSettings.SfxGain;
            var dt = Time.unscaledDeltaTime;
            var driftTarget = AudioMixPolicy.DriftGain(
                car.IsDrifting, car.SpeedKph, car.CurrentSteerInput, isPlayer) * settingsGain;
            var nitroActive = car.NitroActive && car.NitroEnergy > .01f;
            var nitroTarget = AudioMixPolicy.NitroGain(nitroActive, car.SpeedKph, isPlayer) * settingsGain;

            driftSource.volume = Mathf.MoveTowards(driftSource.volume, driftTarget, dt * .9f);
            nitroSource.volume = Mathf.MoveTowards(nitroSource.volume, nitroTarget, dt * 1.4f);
            driftSource.pitch = AudioMixPolicy.DriftPitch(car.SpeedKph);
            nitroSource.pitch = Mathf.Clamp(.92f + Mathf.Abs(car.SpeedKph) / 360f, .92f, 1.35f);

            if (nitroActive && !nitroWasActive)
            {
                oneShotSource.pitch = 1f;
                oneShotSource.PlayOneShot(nitroBurstClip, .26f * settingsGain * (isPlayer ? 1f : .5f));
                if (isPlayer) AudioSettings.RequestMusicDuck(.35f, .30f);
            }
            nitroWasActive = nitroActive;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (oneShotSource == null || collision == null || AudioSettings.IsPaused) return;
            if (Time.unscaledTime < nextImpactTime) return;

            var impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < 4f) return;

            var mix = AudioMixPolicy.Impact(impactSpeed);
            nextImpactTime = Time.unscaledTime + mix.CooldownSeconds;
            oneShotSource.pitch = mix.Pitch;
            oneShotSource.PlayOneShot(
                impactClip, mix.Gain * AudioSettings.SfxGain * (isPlayer ? 1f : .55f));
            if (isPlayer) AudioSettings.RequestMusicDuck(mix.Duck01, mix.DuckSeconds);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained wall scrape: short throttled noise, far quieter
            // than an impact, only while actually sliding along contact.
            if (oneShotSource == null || collision == null || AudioSettings.IsPaused) return;
            if (Time.unscaledTime < nextScrapeTime) return;
            var slideSpeed = collision.relativeVelocity.magnitude;
            if (slideSpeed < 6f) return;

            nextScrapeTime = Time.unscaledTime + .22f;
            var intensity = Mathf.Clamp01((slideSpeed - 6f) / 24f);
            oneShotSource.pitch = .9f + intensity * .3f;
            oneShotSource.PlayOneShot(
                scrapeClip, (.05f + intensity * .10f) * AudioSettings.SfxGain * (isPlayer ? 1f : .5f));
        }

        private void OnDisable()
        {
            SetSourcesPaused(true);
        }

        private void UpdateVoiceBudget()
        {
            if (isPlayer || Time.unscaledTime < nextPriorityScan) return;
            nextPriorityScan = Time.unscaledTime + .25f;

            var listener = Camera.main;
            if (listener == null) return;
            var distance = Vector3.Distance(listener.transform.position, transform.position);
            var priority = AudioMixPolicy.SourcePriority(false, distance);
            driftSource.priority = priority;
            nitroSource.priority = priority;
            oneShotSource.priority = priority;

            var culled = !AudioMixPolicy.RivalVoiceAudible(distance);
            if (culled == voicesCulled) return;
            voicesCulled = culled;
            if (culled)
            {
                driftSource.Pause();
                nitroSource.Pause();
            }
            else if (!sourcesPaused)
            {
                driftSource.UnPause();
                nitroSource.UnPause();
            }
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused || driftSource == null) return;
            sourcesPaused = paused;
            if (paused)
            {
                driftSource.Pause();
                nitroSource.Pause();
            }
            else if (!voicesCulled)
            {
                driftSource.UnPause();
                nitroSource.UnPause();
            }
        }

        private AudioSource CreateLoop(string sourceName, AudioClip clip)
        {
            var source = CreateSource(sourceName);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            return source;
        }

        private AudioSource CreateSource(string sourceName)
        {
            var host = new GameObject(sourceName);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = isPlayer ? .12f : 1f;
            source.minDistance = 3f;
            source.maxDistance = AudioMixPolicy.RivalAudibleDistanceMeters;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.priority = AudioMixPolicy.SourcePriority(isPlayer, 0f);
            return source;
        }

        /// <summary>
        /// Deterministic filtered noise (seeded LCG, one-pole lowpass)
        /// with a resonant band emphasis and an equal-power head/tail
        /// crossfade, so loops are seamless and click-free. Original
        /// generated audio only; no samples.
        /// </summary>
        private static AudioClip BuildNoiseLoop(string name, float duration, float resonanceHz, float resonance, uint seed)
        {
            const int sampleRate = 22050;
            var count = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[count];
            var state = seed == 0u ? 1u : seed;
            var lowpass = 0f;
            var coefficient = Mathf.Clamp01(2f * Mathf.PI * resonanceHz / sampleRate * .16f);

            for (var i = 0; i < count; i++)
            {
                state = state * 1664525u + 1013904223u;
                var white = ((state >> 9) & 0x7FFFFF) / 4194303.5f - 1f;
                lowpass += coefficient * (white - lowpass);
                var band = white - lowpass;
                data[i] = Mathf.Clamp(lowpass * .55f + band * resonance, -.8f, .8f);
            }

            // Crossfade the tail into the head for a seamless loop point.
            var fade = Mathf.Min(count / 4, Mathf.RoundToInt(sampleRate * .05f));
            for (var i = 0; i < fade; i++)
            {
                var t = i / (float)fade;
                var head = data[i];
                var tail = data[count - fade + i];
                data[i] = tail * (1f - t) + head * t;
            }

            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBurst(string name, float duration, float lowHz, float highHz)
        {
            const int sampleRate = 22050;
            var count = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[count];
            var phase = 0f;
            for (var i = 0; i < count; i++)
            {
                var normalized = i / (float)count;
                var frequency = Mathf.Lerp(lowHz, highHz, normalized);
                phase += 2f * Mathf.PI * frequency / sampleRate;
                var envelope = Mathf.Sin(Mathf.PI * normalized) * (1f - normalized * .35f);
                data[i] = Mathf.Sin(phase) * envelope * .55f;
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildImpact()
        {
            const int sampleRate = 22050;
            const float duration = .26f;
            var count = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[count];
            var state = 987654321u;
            var lowpass = 0f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)sampleRate;
                var normalized = i / (float)count;
                var envelope = Mathf.Exp(-normalized * 6.5f);
                state = state * 1664525u + 1013904223u;
                var white = ((state >> 9) & 0x7FFFFF) / 4194303.5f - 1f;
                lowpass += .22f * (white - lowpass);
                var body = Mathf.Sin(2f * Mathf.PI * 82f * t) * .55f;
                var crunch = lowpass * .65f * Mathf.Exp(-normalized * 10f);
                var metal = Mathf.Sin(2f * Mathf.PI * 730f * t) * .16f +
                            Mathf.Sin(2f * Mathf.PI * 1180f * t) * .08f;
                var raw = (body + crunch + metal) * envelope;
                data[i] = raw / (1f + Mathf.Abs(raw) * .3f);
            }
            var clip = AudioClip.Create("3Fareet Collision Impact", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
