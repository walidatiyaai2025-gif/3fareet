using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// AAA audio wave engine: six crossfaded procedural layers
    /// (idle / low / mid / high / load / nitro) driven by the
    /// RPM+gear+load model in AudioMixPolicy, plus listener wind for
    /// the player. Gear-shift pitch dip, exponential fader smoothing,
    /// persisted volume settings, shared pause truth, and rival voice
    /// culling/priority keep four cars inside the mix budget. The
    /// player also publishes the engine sidechain duck so music sits
    /// under a working engine between impact events.
    /// Sound-wiring wave: layers/wind take generated SoundBank clips
    /// when present (synth fallback, same crossfades); gear-shift and
    /// throttle-lift backfire one-shots fire for the player.
    /// Voice budget: player 7 loops (6 engine + wind), each rival 5
    /// (idle and wind are listener-local and omitted for rivals).
    /// </summary>
    public sealed class VehicleEngineAudioPresentation : MonoBehaviour
    {
        private ArcadeCarController car;
        private AudioSource idleSource;
        private AudioSource lowSource;
        private AudioSource midSource;
        private AudioSource highSource;
        private AudioSource loadSource;
        private AudioSource nitroSource;
        private AudioSource windSource;
        private AudioSource windHighSource;
        private AudioSource oneShotSource;
        private bool bankEngine;
        private float previousThrottle;
        private float nextBackfireTime;
        private bool isPlayer;
        private bool sourcesPaused;
        private bool voicesCulled;
        private int lastGear = 1;
        private float shiftDipRemaining;
        private float nextPriorityScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<VehicleEngineAudioBootstrap>() != null) return;
            var host = new GameObject("3FAREET VEHICLE AUDIO BOOTSTRAP");
            DontDestroyOnLoad(host);
            host.AddComponent<VehicleEngineAudioBootstrap>();
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            if (car == null)
            {
                enabled = false;
                return;
            }

            isPlayer = gameObject.name.Contains("PLAYER HERO");
            bankEngine = SoundBank.Has(SoundBank.Id.EngineLow);
            if (isPlayer)
                idleSource = CreateLoopSource("Engine Idle Layer",
                    SoundBank.ClipOr(SoundBank.Id.EngineIdle, ProceduralAudioSynth.EngineIdleLoop()));
            lowSource = CreateLoopSource("Engine Low Layer",
                SoundBank.ClipOr(SoundBank.Id.EngineLow, ProceduralAudioSynth.EngineLowLoop()));
            midSource = CreateLoopSource("Engine Mid Layer",
                SoundBank.ClipOr(SoundBank.Id.EngineMid, ProceduralAudioSynth.EngineMidLoop()));
            highSource = CreateLoopSource("Engine High Layer",
                SoundBank.ClipOr(SoundBank.Id.EngineHigh, ProceduralAudioSynth.EngineHighLoop()));
            loadSource = CreateLoopSource("Engine Load Layer",
                SoundBank.ClipOr(SoundBank.Id.EngineLoad, ProceduralAudioSynth.EngineLoadLoop()));
            nitroSource = CreateLoopSource("Engine Nitro Layer",
                SoundBank.ClipOr(SoundBank.Id.EngineNitro, ProceduralAudioSynth.EngineNitroLoop()));
            if (isPlayer)
            {
                windSource = CreateLoopSource("Wind Rush",
                    SoundBank.ClipOr(SoundBank.Id.WindLow, ProceduralAudioSynth.WindLoop()));
                windSource.spatialBlend = 0f;
                windSource.priority = 40;
                // High-speed wind layer; null clip = low layer covers.
                var windHighClip = SoundBank.Load(SoundBank.Id.WindHigh);
                if (windHighClip != null)
                {
                    windHighSource = CreateLoopSource("Wind Rush High", windHighClip);
                    windHighSource.spatialBlend = 0f;
                    windHighSource.priority = 40;
                }
                oneShotSource = CreateLoopSource("Engine One Shots", null);
                oneShotSource.loop = false;
                oneShotSource.spatialBlend = 0f;
                oneShotSource.priority = 24;
            }
            ForEachSource(source => source.Play());
        }

        private void Update()
        {
            if (car == null || lowSource == null) return;

            if (AudioSettings.IsPaused)
            {
                SetSourcesPaused(true);
                if (isPlayer) AudioSettings.SetEngineDuck(0f);
                return;
            }
            SetSourcesPaused(false);

            UpdateVoiceBudget();
            if (voicesCulled) return;

            var nitroActive = car.NitroActive && car.NitroEnergy > .01f;
            var mix = AudioMixPolicy.Engine(
                car.SpeedKph, car.CurrentThrottleInput, nitroActive, isPlayer);
            // Generated engine loops run hot vs the synth mix.
            var settingsGain = AudioSettings.SfxGain *
                (bankEngine ? SoundBank.TrimFor(SoundBank.Id.EngineLow) : 1f);
            var dt = Time.unscaledDeltaTime;

            if (mix.Gear > lastGear && car.CurrentThrottleInput > .3f)
            {
                shiftDipRemaining = .12f;
                if (isPlayer && oneShotSource != null)
                {
                    var shiftClip = SoundBank.Load(SoundBank.Id.GearShift);
                    if (shiftClip != null)
                        oneShotSource.PlayOneShot(
                            shiftClip, .5f * AudioSettings.SfxGain);
                }
            }
            if (isPlayer && oneShotSource != null &&
                Time.unscaledTime >= nextBackfireTime &&
                SoundEventPolicy.ShouldBackfire(
                    previousThrottle, car.CurrentThrottleInput,
                    car.SpeedKph, nitroActive))
            {
                nextBackfireTime = Time.unscaledTime + 1.2f;
                var backfireClip = SoundBank.Load(SoundBank.Id.Backfire);
                if (backfireClip != null)
                    oneShotSource.PlayOneShot(
                        backfireClip, .55f * AudioSettings.SfxGain);
            }
            previousThrottle = car.CurrentThrottleInput;
            lastGear = mix.Gear;
            shiftDipRemaining = Mathf.Max(0f, shiftDipRemaining - dt);
            var shiftPitchScale = shiftDipRemaining > 0f ? .92f : 1f;

            // Pitch tracks fast (throttle response), gains glide slower
            // (mixer feel). Both exponential, frame-rate independent.
            ApplyLayer(idleSource, mix.IdlePitch, mix.IdleGain, shiftPitchScale, settingsGain, dt);
            ApplyLayer(lowSource, mix.LowPitch, mix.LowGain, shiftPitchScale, settingsGain, dt);
            ApplyLayer(midSource, mix.MidPitch, mix.MidGain, shiftPitchScale, settingsGain, dt);
            ApplyLayer(highSource, mix.HighPitch, mix.HighGain, shiftPitchScale, settingsGain, dt);
            ApplyLayer(loadSource, mix.LoadPitch, mix.LoadGain, shiftPitchScale, settingsGain, dt);
            ApplyLayer(nitroSource, mix.NitroPitch, mix.NitroGain, 1f, settingsGain, dt);

            if (windSource != null)
            {
                var windGain = AudioMixPolicy.WindGain(
                    car.SpeedKph, nitroActive, true) * AudioSettings.SfxGain;
                var highBlend = windHighSource != null
                    ? SoundEventPolicy.WindHighBlend(car.SpeedKph)
                    : 0f;
                windSource.pitch = AudioMixPolicy.Smooth(
                    windSource.pitch, AudioMixPolicy.WindPitch(car.SpeedKph), dt, 2.5f);
                windSource.volume = AudioMixPolicy.Smooth(
                    windSource.volume, windGain * (1f - highBlend), dt, 3.5f);
                if (windHighSource != null)
                {
                    windHighSource.pitch = windSource.pitch;
                    windHighSource.volume = AudioMixPolicy.Smooth(
                        windHighSource.volume, windGain * highBlend, dt, 3.5f);
                }
            }

            if (isPlayer)
            {
                AudioSettings.SetEngineDuck(
                    AudioMixPolicy.EngineDuck(mix.Rpm01, mix.Load01, nitroActive));
            }
        }

        private static void ApplyLayer(
            AudioSource source, float pitch, float gain,
            float pitchScale, float settingsGain, float dt)
        {
            if (source == null) return;
            source.pitch = AudioMixPolicy.Smooth(source.pitch, pitch * pitchScale, dt, 9f);
            source.volume = AudioMixPolicy.Smooth(source.volume, gain * settingsGain, dt, 7f);
        }

        private void OnDisable()
        {
            SetSourcesPaused(true);
            if (isPlayer) AudioSettings.SetEngineDuck(0f);
        }

        private void UpdateVoiceBudget()
        {
            if (isPlayer || Time.unscaledTime < nextPriorityScan) return;
            nextPriorityScan = Time.unscaledTime + .25f;

            var listener = Camera.main;
            if (listener == null) return;
            var distance = Vector3.Distance(listener.transform.position, transform.position);
            var priority = AudioMixPolicy.SourcePriority(false, distance);
            ForEachSource(source => source.priority = priority);

            var culled = !AudioMixPolicy.RivalVoiceAudible(distance);
            if (culled == voicesCulled) return;
            voicesCulled = culled;
            if (culled)
                ForEachSource(source => source.Pause());
            else if (!sourcesPaused)
                ForEachSource(source => source.UnPause());
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused || lowSource == null) return;
            sourcesPaused = paused;
            if (paused)
                ForEachSource(source => source.Pause());
            else if (!voicesCulled)
                ForEachSource(source => source.UnPause());
        }

        private void ForEachSource(System.Action<AudioSource> action)
        {
            if (idleSource != null) action(idleSource);
            if (lowSource != null) action(lowSource);
            if (midSource != null) action(midSource);
            if (highSource != null) action(highSource);
            if (loadSource != null) action(loadSource);
            if (nitroSource != null) action(nitroSource);
            if (windSource != null) action(windSource);
            if (windHighSource != null) action(windHighSource);
        }

        private AudioSource CreateLoopSource(string sourceName, AudioClip clip)
        {
            var sourceObject = new GameObject(sourceName);
            sourceObject.transform.SetParent(transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = isPlayer ? .15f : 1f;
            source.minDistance = 4f;
            source.maxDistance = AudioMixPolicy.RivalAudibleDistanceMeters;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.priority = AudioMixPolicy.SourcePriority(isPlayer, 0f);
            source.volume = 0f;
            return source;
        }
    }

    internal sealed class VehicleEngineAudioBootstrap : MonoBehaviour
    {
        private float nextScan;

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;

            foreach (var car in FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None))
            {
                if (car.GetComponent<VehicleEngineAudioPresentation>() == null)
                    car.gameObject.AddComponent<VehicleEngineAudioPresentation>();
                if (car.GetComponent<VehicleDrivingSfxPresentation>() == null)
                    car.gameObject.AddComponent<VehicleDrivingSfxPresentation>();
            }
        }
    }
}
