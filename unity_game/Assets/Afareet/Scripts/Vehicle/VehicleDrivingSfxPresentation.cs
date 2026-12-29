using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// AAA audio wave driving SFX: tire skid (drift / hard braking /
    /// loaded cornering), nitro rush + activation burst, continuous
    /// wall scrape that follows slide severity, and soft/hard collision
    /// thuds selected by impact severity (light/medium/heavy bank
    /// tiers + metal/glass layers, kerb/bump thumps below crash
    /// speed, handbrake scrub, boost-pad pickup) — intensity-scaled by
    /// AudioMixPolicy, synthesized by ProceduralAudioSynth (no samples),
    /// with persisted volumes, shared pause truth, rival voice culling
    /// and music ducking on impacts and nitro bursts.
    /// Q5-AUDIO-001: skid/handbrake need tyre contact (grounded),
    /// scrape follows tangential slide only, culled rivals cannot
    /// fire collision one-shots past the voice budget, and the nitro
    /// burst has a re-arm cooldown against active-flag flicker.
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
        private bool driftWasActive;
        private float nextNitroBurstTime;
        private ArcadeSurfaceKind previousSurface = ArcadeSurfaceKind.Asphalt;

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            isPlayer = gameObject.name.Contains("PLAYER HERO");
            skidSource = CreateLoop("Tire Skid SFX",
                SoundBank.ClipOr(SoundBank.Id.SkidDrift, ProceduralAudioSynth.SkidLoop()));
            nitroSource = CreateLoop("Nitro SFX",
                SoundBank.ClipOr(SoundBank.Id.NitroLoop, ProceduralAudioSynth.NitroRushLoop()));
            scrapeSource = CreateLoop("Scrape SFX",
                SoundBank.ClipOr(SoundBank.Id.Scrape, ProceduralAudioSynth.ScrapeLoop()));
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
                SyncEdgeState();
                return;
            }
            SetSourcesPaused(false);
            UpdateVoiceBudget();
            if (voicesCulled)
            {
                SyncEdgeState();
                return;
            }

            var settingsGain = AudioSettings.SfxGain;
            var dt = Time.unscaledDeltaTime;
            // No tyre contact, no tyre noise: airborne drift/brake
            // states must not skid through the air.
            var skidTarget = car.IsGrounded
                ? AudioMixPolicy.SkidGain(
                    car.IsDrifting, car.SpeedKph, car.CurrentSteerInput,
                    car.CurrentBrakeInput, isPlayer) * settingsGain
                : 0f;
            var nitroActive = car.NitroActive && car.NitroEnergy > .01f;
            var nitroTarget = AudioMixPolicy.NitroGain(nitroActive, car.SpeedKph, isPlayer) * settingsGain;

            skidSource.volume = AudioMixPolicy.Smooth(skidSource.volume, skidTarget, dt, 8f);
            nitroSource.volume = AudioMixPolicy.Smooth(nitroSource.volume, nitroTarget, dt, 6f);
            skidSource.pitch = AudioMixPolicy.Smooth(
                skidSource.pitch, AudioMixPolicy.DriftPitch(car.SpeedKph), dt, 5f);
            nitroSource.pitch = AudioMixPolicy.Smooth(
                nitroSource.pitch,
                Mathf.Clamp(.92f + Mathf.Abs(car.SpeedKph) / 360f, .92f, 1.35f),
                dt, 6f);

            // Scrape contact feeds scrapeTargetGain from OnCollisionStay;
            // it decays fast when contact ends so the loop tracks the
            // actual slide instead of droning after it.
            scrapeSource.volume = AudioMixPolicy.Smooth(
                scrapeSource.volume, scrapeTargetGain * settingsGain, dt, 10f);
            scrapeSource.pitch = AudioMixPolicy.Smooth(
                scrapeSource.pitch, scrapeTargetPitch, dt, 8f);
            scrapeTargetGain = AudioMixPolicy.Smooth(scrapeTargetGain, 0f, dt, 7f);

            if (nitroActive && !nitroWasActive &&
                SoundEventPolicy.NitroBurstReady(
                    Time.unscaledTime - (nextNitroBurstTime -
                        SoundEventPolicy.NitroBurstCooldownSeconds)))
            {
                nextNitroBurstTime = Time.unscaledTime +
                    SoundEventPolicy.NitroBurstCooldownSeconds;
                oneShotSource.pitch = 1f;
                oneShotSource.PlayOneShot(
                    SoundBank.ClipOr(SoundBank.Id.NitroBoost,
                        ProceduralAudioSynth.NitroBurst()),
                    .26f * settingsGain * (isPlayer ? 1f : .5f));
                if (isPlayer) AudioSettings.RequestMusicDuck(.35f, .30f);
            }
            nitroWasActive = nitroActive;

            // Handbrake/drift scrub on drift-input edge at speed
            // (the skid loop then sustains it).
            var driftActive = car.CurrentDriftInput && car.IsGrounded &&
                Mathf.Abs(car.SpeedKph) > 25f;
            if (driftActive && !driftWasActive)
            {
                var handbrakeClip = SoundBank.Load(SoundBank.Id.Handbrake);
                if (handbrakeClip != null)
                {
                    oneShotSource.pitch = 1f;
                    oneShotSource.PlayOneShot(handbrakeClip,
                        .5f * settingsGain * (isPlayer ? 1f : .5f));
                }
            }
            driftWasActive = driftActive;

            // Boost pad = the game's power-up pickup moment.
            var surface = car.CurrentSurface;
            if (surface == ArcadeSurfaceKind.Boost &&
                previousSurface != ArcadeSurfaceKind.Boost && isPlayer)
                SoundBank.Play(SoundBank.Id.PowerupPickup, .8f);
            previousSurface = surface;
        }

        private void OnCollisionEnter(Collision collision)
        {
            // Culled rivals are outside the voice budget: their loops
            // are paused, so their crash one-shots must not bypass
            // the cull (logarithmic rolloff stays faintly audible
            // past maxDistance).
            if (oneShotSource == null || collision == null ||
                AudioSettings.IsPaused || voicesCulled) return;
            if (Time.unscaledTime < nextImpactTime) return;

            var impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < SoundEventPolicy.KerbMinSpeedMps) return;

            var mix = AudioMixPolicy.Impact(impactSpeed);
            nextImpactTime = Time.unscaledTime + mix.CooldownSeconds;
            oneShotSource.pitch = mix.Pitch;
            var gain = mix.Gain * AudioSettings.SfxGain * (isPlayer ? 1f : .55f);

            // Low-speed contact: kerb / speed-bump thump, no duck.
            var crashId = SoundEventPolicy.CrashId(impactSpeed);
            if (crashId == null)
            {
                var kerbClip = SoundBank.Load(
                    SoundEventPolicy.KerbId(impactSpeed));
                if (kerbClip != null)
                    oneShotSource.PlayOneShot(kerbClip, gain * 1.4f);
                return;
            }

            // Crash tier body (bank) with synth severity fallback,
            // metal crunch layered on medium+, glass on heavy.
            var clip = SoundBank.ClipOr(crashId,
                mix.Severity01 >= .45f
                    ? ProceduralAudioSynth.ImpactHard()
                    : ProceduralAudioSynth.ImpactSoft());
            oneShotSource.PlayOneShot(clip, gain);
            if (SoundEventPolicy.LayerMetal(impactSpeed))
            {
                var metalClip = SoundBank.Load(SoundBank.Id.MetalCrunch);
                if (metalClip != null)
                    oneShotSource.PlayOneShot(metalClip, gain * .7f);
            }
            if (SoundEventPolicy.LayerGlass(impactSpeed))
            {
                var glassClip = SoundBank.Load(SoundBank.Id.Glass);
                if (glassClip != null)
                    oneShotSource.PlayOneShot(glassClip, gain * .8f);
            }
            if (isPlayer) AudioSettings.RequestMusicDuck(mix.Duck01, mix.DuckSeconds);
        }

        private void OnCollisionStay(Collision collision)
        {
            // Sustained scrape: feed the continuous loop a severity
            // target while actually sliding along contact.
            if (collision == null || AudioSettings.IsPaused ||
                voicesCulled) return;
            // Scrape is sliding along the surface, not pressing into
            // it: feed only the tangential component (GetContact is
            // the non-allocating contact read).
            var slideSpeed = collision.relativeVelocity.magnitude;
            if (collision.contactCount > 0)
            {
                var normal = collision.GetContact(0).normal;
                slideSpeed = SoundEventPolicy.TangentialSlideSpeed(
                    slideSpeed,
                    Vector3.Dot(collision.relativeVelocity, normal));
            }
            var mix = AudioMixPolicy.Scrape(slideSpeed, isPlayer);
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
                // A crash tail must not resume when the rival comes
                // back into range; stop it instead of pausing.
                oneShotSource.Stop();
                scrapeTargetGain = 0f;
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
                oneShotSource.Pause();
            }
            else if (!voicesCulled)
            {
                skidSource.UnPause();
                nitroSource.UnPause();
                scrapeSource.UnPause();
                oneShotSource.UnPause();
            }
        }

        /// <summary>
        /// While paused/culled, keep edge detectors in sync with the
        /// car and drop any scrape target, so the first audible
        /// frame back cannot fire a stale nitro/handbrake/boost-pad
        /// edge or drone a scrape that ended silently.
        /// </summary>
        private void SyncEdgeState()
        {
            nitroWasActive = car.NitroActive && car.NitroEnergy > .01f;
            driftWasActive = car.CurrentDriftInput && car.IsGrounded &&
                Mathf.Abs(car.SpeedKph) > 25f;
            previousSurface = car.CurrentSurface;
            scrapeTargetGain = 0f;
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
