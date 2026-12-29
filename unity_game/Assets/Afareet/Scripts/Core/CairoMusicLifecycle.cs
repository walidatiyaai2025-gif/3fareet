using Afareet.Vehicle;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>
    /// AAA audio wave music: three phase-aligned procedural layers
    /// (calm / race / final push, identical tempo/key/length from
    /// ProceduralAudioSynth) crossfaded by the dynamic intensity that
    /// RaceAudioDirector publishes through AudioSettings. Mixer ducking
    /// combines event ducks (impact/nitro/countdown/finish) with the
    /// continuous engine sidechain, so music always sits under gameplay.
    /// Persisted master/music volumes and one shared pause truth are
    /// unchanged from UAUD-003. Also hosts countdown/checkpoint/finish/
    /// UI one-shots so race and UI code has a stable audio API.
    /// All audio is original synthesis; no copyrighted material.
    /// </summary>
    public sealed class CairoMusicLifecycle : MonoBehaviour
    {
        private const float FadeInSeconds = 1.6f;

        private static CairoMusicLifecycle instance;

        private readonly AudioSource[] layerSources = new AudioSource[3];
        private AudioSource oneShotSource;
        private float fade01;
        private float duck01;
        private float intensity01 = .12f;
        private bool sourcesPaused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (instance != null || FindFirstObjectByType<CairoMusicLifecycle>() != null) return;
            var host = new GameObject("3FAREET CAIRO MUSIC");
            DontDestroyOnLoad(host);
            host.AddComponent<CairoMusicLifecycle>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            // Start all layers on the same DSP tick so their beats stay
            // sample-aligned for the whole session; intensity only ever
            // moves faders, never restarts a loop.
            var startTime = AudioSettings_DspTime() + .1;
            for (var layer = 0; layer < layerSources.Length; layer++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.clip = ProceduralAudioSynth.MusicLayer(layer);
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.priority = 64;
                source.volume = 0f;
                source.PlayScheduled(startTime);
                layerSources[layer] = source;
            }

            oneShotSource = gameObject.AddComponent<AudioSource>();
            oneShotSource.playOnAwake = false;
            oneShotSource.spatialBlend = 0f;
            oneShotSource.priority = 16;
        }

        // AudioSettings is aliased to the Vehicle settings class in this
        // file, so Unity's DSP clock needs its full name.
        private static double AudioSettings_DspTime() => UnityEngine.AudioSettings.dspTime;

        private void Update()
        {
            if (layerSources[0] == null) return;

            // UI click requests arrive via AudioSettings (UI cannot
            // reference Core). Played even while game-paused: the one-shot
            // source is never paused, only the music layers are.
            while (AudioSettings.TryConsumeUiClick())
                PlayUiClick();

            if (AudioSettings.IsPaused)
            {
                SetSourcesPaused(true);
                return;
            }
            SetSourcesPaused(false);

            var dt = Time.unscaledDeltaTime;
            fade01 = Mathf.Clamp01(fade01 + dt / FadeInSeconds);
            duck01 = AudioMixPolicy.StepDuck(duck01, AudioSettings.CurrentDuckTarget(), dt);
            intensity01 = AudioMixPolicy.StepMusicIntensity(
                intensity01, AudioSettings.MusicIntensityTarget01, dt);

            var layers = AudioMixPolicy.MusicLayers(intensity01);
            var gains = new[] { layers.CalmGain, layers.RaceGain, layers.FinalGain };
            for (var layer = 0; layer < layerSources.Length; layer++)
            {
                layerSources[layer].volume = AudioMixPolicy.MusicGainLayered(
                    gains[layer] * fade01,
                    AudioSettings.MasterVolume,
                    AudioSettings.MusicVolume,
                    duck01,
                    AudioSettings.EngineDuck01);
            }
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused) return;
            sourcesPaused = paused;
            foreach (var source in layerSources)
            {
                if (source == null) continue;
                if (paused) source.Pause();
                else source.UnPause();
            }
        }

        /// <summary>Pause-menu entry point; also pauses engine and SFX.</summary>
        public static void SetGamePaused(bool paused)
        {
            AudioSettings.SetGamePaused(paused);
        }

        /// <summary>Legacy API: now persists through AudioSettings.</summary>
        public static void SetVolume(float volume)
        {
            AudioSettings.SetMusicVolume(volume);
        }

        public static void SetMasterVolume(float volume) => AudioSettings.SetMasterVolume(volume);
        public static void SetSfxVolume(float volume) => AudioSettings.SetSfxVolume(volume);
        public static void SetAmbienceVolume(float volume) => AudioSettings.SetAmbienceVolume(volume);
        public static void SetMuted(bool muted) => AudioSettings.SetMuted(muted);

        /// <summary>Countdown beep; pass final=true for the GO chord.</summary>
        public static void PlayCountdown(bool final)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(final ? .45f : .30f, .25f);
            instance.oneShotSource.pitch = 1f;
            instance.oneShotSource.PlayOneShot(
                final ? ProceduralAudioSynth.GoTone() : ProceduralAudioSynth.CountdownBeep(),
                .5f * AudioSettings.SfxGain);
        }

        /// <summary>Checkpoint confirmation; pitch rises with lap progress.</summary>
        public static void PlayCheckpoint(float progress01)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(.22f, .22f);
            instance.oneShotSource.pitch = AudioMixPolicy.CheckpointStingerPitch(progress01);
            instance.oneShotSource.PlayOneShot(
                ProceduralAudioSynth.CheckpointStinger(),
                AudioMixPolicy.CheckpointStingerGain * AudioSettings.SfxGain);
        }

        public static void PlayFinish(bool won)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(.55f, .8f);
            instance.oneShotSource.pitch = 1f;
            instance.oneShotSource.PlayOneShot(
                won ? ProceduralAudioSynth.FinishWin() : ProceduralAudioSynth.FinishLose(),
                .55f * AudioSettings.SfxGain);
        }

        public static void PlayUiClick()
        {
            if (instance == null || instance.oneShotSource == null) return;
            instance.oneShotSource.pitch = 1f;
            instance.oneShotSource.PlayOneShot(
                ProceduralAudioSynth.UiClick(), .35f * AudioSettings.SfxGain);
        }

        private void OnApplicationPause(bool paused)
        {
            AudioSettings.SetApplicationPaused(paused);
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
