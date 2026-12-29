using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// AAA audio wave driving SFX: tire skid (drift / hard braking /
    /// loaded cornering), nitro rush + activation burst, continuous
    /// wall scrape that follows slide severity, and soft/hard collision
    /// thuds selected by impact severity — all intensity-scaled by
    /// AudioMixPolicy, synthesized by ProceduralAudioSynth (no samples),
    /// with persisted volumes, shared pause truth, rival voice culling
    /// and music ducking on impacts and nitro bursts.
    /// </summary>
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class VehicleDrivingSfxPresentation : MonoBehaviour
    {
        private ArcadeCarController car;
        private AudioSource skidSource;
        private AudioSource nitroSource;
        private AudioSource scrapeSource;
        private AudioSource oneShotSource;
        private bool isPlayer;
        private bool nitroWasActive;
        private bool sourcesPaused;
        private bool voicesCulled;
        private float nextImpactTime;
        private float nextPriorityScan;
        private float scrapeTargetGain;
        private float scrapeTargetPitch = 1f;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            isPlayer = gameObject.name.Contains("PLAYER HERO");
            skidSource = CreateLoop("Tire Skid SFX", ProceduralAudioSynth.SkidLoop());
            nitroSource = CreateLoop("Nitro SFX", ProceduralAudioSynth.NitroRushLoop());
            scrapeSource = CreateLoop("Scrape SFX", ProceduralAudioSynth.ScrapeLoop());
            oneShotSource = CreateSource("Driving One Shots");
            skidSource.Play();
            nitroSource.Play();
            scrapeSource.Play();
        }

        private void Update()
        {
            if (car == null || skidSource == null) return;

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
            var skidTarget = AudioMixPolicy.SkidGain(
                car.IsDrifting, car.SpeedKph, car.CurrentSteerInput,
                car.CurrentBrakeInput, isPlayer) * settingsGain;
            var nitroActive = car.NitroActive && car.NitroEnergy > .01f;
            var nitroTarget = AudioMixPolicy.NitroGain(nitroActive, car.SpeedKph, isPlayer) * settingsGain;

            skidSource.volume = AudioMixPolicy.Smooth(skidSource.volume, skidTarget, dt, 8f);
            nitroSource.volume = AudioMixPolicy.Smooth(nitroSource.volume, nitroTarget, dt, 6f);
            skidSource.pitch = AudioMixPolicy.Smooth(
                skidSource.pitch, AudioMixPolicy.DriftPitch(car.SpeedKph), dt, 5f);
            nitroSource.pitch = Mathf.Clamp(.92f + Mathf.Abs(car.SpeedKph) / 360f, .92f, 1.35f);

            // Scrape contact feeds scrapeTargetGain from OnCollisionStay;
            // it decays fast when contact ends so the loop tracks the
            // actual slide instead of droning after it.
            scrapeSource.volume = AudioMixPolicy.Smooth(
                scrapeSource.volume, scrapeTargetGain * settingsGain, dt, 10f);
            scrapeSource.pitch = AudioMixPolicy.Smooth(
                scrapeSource.pitch, scrapeTargetPitch, dt, 8f);
            scrapeTargetGain = AudioMixPolicy.Smooth(scrapeTargetGain, 0f, dt, 7f);

            if (nitroActive && !nitroWasActive)
            {
                oneShotSource.pitch = 1f;
                oneShotSource.PlayOneShot(
                    ProceduralAudioSynth.NitroBurst(),
                    .26f * settingsGain * (isPlayer ? 1f : .5f));
                if (isPlayer) AudioSettings.RequestMusicDuck(.35f, .30f);
            }
            nitroWasActive = nitroActive;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (oneShotSource == null || collision == null || AudioSettings.IsPaused) return;
            if (Time.unscaledTime < nextImpactTime) return;

            var impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < 3.5f) return;

            var mix = AudioMixPolicy.Impact(impactSpeed);
            nextImpactTime = Time.unscaledTime + mix.CooldownSeconds;
            oneShotSource.pitch = mix.Pitch;
            // Severity picks the thud body: light knock vs deep crash.
            var clip = mix.Severity01 >= .45f
                ? ProceduralAudioSynth.ImpactHard()
                : ProceduralAudioSynth.ImpactSoft();
            oneShotSource.PlayOneShot(
                clip, mix.Gain * AudioSettings.SfxGain * (isPlayer ? 1f : .55f));
            if (isPlayer) AudioSettings.RequestMusicDuck(mix.Duck01, mix.DuckSeconds);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained scrape: feed the continuous loop a severity
            // target while actually sliding along contact.
            if (collision == null || AudioSettings.IsPaused) return;
            var mix = AudioMixPolicy.Scrape(collision.relativeVelocity.magnitude, isPlayer);
            if (mix.Gain > scrapeTargetGain)
            {
                scrapeTargetGain = mix.Gain;
                scrapeTargetPitch = mix.Pitch;
            }
        }

        private void OnDisable()
        {
            SetSourcesPaused(true);
            scrapeTargetGain = 0f;
        }

        private void UpdateVoiceBudget()
        {
            if (isPlayer || Time.unscaledTime < nextPriorityScan) return;
            nextPriorityScan = Time.unscaledTime + .25f;

            var listener = Camera.main;
            if (listener == null) return;
            var distance = Vector3.Distance(listener.transform.position, transform.position);
            var priority = AudioMixPolicy.SourcePriority(false, distance);
            skidSource.priority = priority;
            nitroSource.priority = priority;
            scrapeSource.priority = priority;
            oneShotSource.priority = priority;

            var culled = !AudioMixPolicy.RivalVoiceAudible(distance);
            if (culled == voicesCulled) return;
            voicesCulled = culled;
            if (culled)
            {
                skidSource.Pause();
                nitroSource.Pause();
                scrapeSource.Pause();
            }
            else if (!sourcesPaused)
            {
                skidSource.UnPause();
                nitroSource.UnPause();
                scrapeSource.UnPause();
            }
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused || skidSource == null) return;
            sourcesPaused = paused;
            if (paused)
            {
                skidSource.Pause();
                nitroSource.Pause();
                scrapeSource.Pause();
            }
            else if (!voicesCulled)
            {
                skidSource.UnPause();
                nitroSource.UnPause();
                scrapeSource.UnPause();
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
    }
}
