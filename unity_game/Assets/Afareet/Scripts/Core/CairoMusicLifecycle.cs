using System;
using Afareet.CareerRuntime;
using Afareet.Race;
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
    ///
    /// Sound-wiring wave: when the generated SoundBank clips are in
    /// the build they take over music (menu / garage / per-stage race
    /// loops crossfaded by context, final-lap intensity layer on top)
    /// and every one-shot below. Q5 (section 11, no placeholder
    /// beeps): with bank music present the synth layers are not even
    /// created, and one-shot synth fallbacks are built lazily only
    /// when their bank clip is actually missing -- never doubled,
    /// never pre-built behind a real clip.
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

        // Bank music: menu / garage / two alternating race slots (stage
        // crossfade) / final-lap overlay. Created only when the menu
        // clip exists; otherwise the synth layers above carry music.
        private AudioSource menuMusicSource;
        private AudioSource garageMusicSource;
        private readonly AudioSource[] raceMusicSources = new AudioSource[2];
        private AudioSource finalLapSource;
        private int activeRaceSlot;
        private string activeRaceMusicId;
        private bool bankMusic;
        private RaceDirector race;
        private float nextRaceScan;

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
            oneShotSource = gameObject.AddComponent<AudioSource>();
            oneShotSource.playOnAwake = false;
            oneShotSource.spatialBlend = 0f;
            oneShotSource.priority = 16;

            bankMusic = SoundBank.Has(SoundBank.Id.MusicMainMenu);
            if (bankMusic)
            {
                menuMusicSource = CreateMusicSource(
                    SoundBank.Id.MusicMainMenu);
                garageMusicSource = CreateMusicSource(
                    SoundBank.Id.MusicGarage);
                finalLapSource = CreateMusicSource(
                    SoundBank.Id.MusicFinalLap);
                return;
            }

            // No bank music in this build: synth layers are the music.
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
        }

        private AudioSource CreateMusicSource(string soundId)
        {
            var clip = SoundBank.Load(soundId);
            if (clip == null) return null;
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 64;
            source.volume = 0f;
            source.Play();
            return source;
        }

        // AudioSettings is aliased to the Vehicle settings class in this
        // file, so Unity's DSP clock needs its full name.
        private static double AudioSettings_DspTime() => UnityEngine.AudioSettings.dspTime;

        private void Update()
        {
            if (oneShotSource == null) return;
            if (!bankMusic && layerSources[0] == null) return;

            // UI sound requests arrive via AudioSettings (UI cannot
            // reference Core). Played even while game-paused: the one-shot
            // source is never paused, only the music layers are.
            string uiSoundId;
            while (AudioSettings.TryConsumeUiSound(out uiSoundId))
                PlayUiSound(uiSoundId);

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

            if (bankMusic)
            {
                UpdateBankMusic(dt);
                return;
            }

            var layers = AudioMixPolicy.MusicLayers(intensity01);
            SetLayerVolume(0, layers.CalmGain);
            SetLayerVolume(1, layers.RaceGain);
            SetLayerVolume(2, layers.FinalGain);
        }

        private void SetLayerVolume(int layer, float layerGain)
        {
            if (layerSources[layer] == null) return;
            layerSources[layer].volume = AudioMixPolicy.MusicGainLayered(
                layerGain * fade01,
                AudioSettings.MasterVolume,
                AudioSettings.MusicVolume,
                duck01,
                AudioSettings.EngineDuck01);
        }

        /// <summary>
        /// Bank clip if present, otherwise the lazily built synth
        /// fallback. The fallback factory is only invoked on a real
        /// miss, so no placeholder tone is ever built (or heard)
        /// behind a shipped clip. Trim applies to bank clips only;
        /// synth gains were tuned without it.
        /// </summary>
        private static AudioClip BankOrSynth(
            string soundId, Func<AudioClip> synthFallback, out float trim)
        {
            var clip = soundId != null ? SoundBank.Load(soundId) : null;
            if (clip != null)
            {
                trim = SoundBank.TrimFor(soundId);
                return clip;
            }
            trim = 1f;
            return synthFallback != null ? synthFallback() : null;
        }

        /// <summary>
        /// Context crossfade: live race (countdown/racing/results)
        /// plays the selected stage's race loop with the final-lap
        /// layer swelling by intensity; otherwise menu or garage music
        /// per AudioSettings.MusicContext. Stage change crossfades
        /// between the two race slots. Ducking/settings/fade-in match
        /// the synth path exactly.
        /// </summary>
        private void UpdateBankMusic(float dt)
        {
            if (Time.unscaledTime >= nextRaceScan)
            {
                nextRaceScan = Time.unscaledTime + .5f;
                race = FindFirstObjectByType<RaceDirector>();
            }
            var phase = race != null ? race.Phase : RaceRoundPhase.Ready;
            var inRace = race != null && phase != RaceRoundPhase.Ready;
            var garage = !inRace &&
                AudioSettings.MusicContext == AudioSettings.MusicContextGarage;

            if (inRace)
            {
                var wantedId = SoundBank.Id.RaceMusicForStage(
                    StageCareerStore.SelectedStage.Id);
                if (wantedId != activeRaceMusicId)
                {
                    activeRaceMusicId = wantedId;
                    activeRaceSlot = 1 - activeRaceSlot;
                    if (raceMusicSources[activeRaceSlot] != null)
                        Destroy(raceMusicSources[activeRaceSlot]);
                    raceMusicSources[activeRaceSlot] =
                        CreateMusicSource(wantedId);
                }
            }

            var musicGain = AudioMixPolicy.MusicGainLayered(
                fade01,
                AudioSettings.MasterVolume,
                AudioSettings.MusicVolume,
                duck01,
                AudioSettings.EngineDuck01) *
                SoundBank.TrimFor(SoundBank.Id.MusicMainMenu);
            var raceGain = musicGain * SoundEventPolicy.RaceMusicPhaseGain(
                phase == RaceRoundPhase.Countdown,
                phase == RaceRoundPhase.Results);

            // Missing garage/race clip falls back to menu music,
            // never silence.
            var menuFallback = (garage && garageMusicSource == null) ||
                (inRace && raceMusicSources[activeRaceSlot] == null);
            SmoothMusic(menuMusicSource,
                !inRace && !garage || menuFallback ? musicGain : 0f, dt);
            SmoothMusic(garageMusicSource,
                garage ? musicGain : 0f, dt);
            for (var slot = 0; slot < raceMusicSources.Length; slot++)
                SmoothMusic(raceMusicSources[slot],
                    inRace && slot == activeRaceSlot ? raceGain : 0f, dt);
            SmoothMusic(finalLapSource,
                inRace && phase == RaceRoundPhase.Racing
                    ? raceGain * SoundEventPolicy.FinalLapGain(intensity01)
                    : 0f, dt);
        }

        private static void SmoothMusic(AudioSource source, float target, float dt)
        {
            if (source == null) return;
            source.volume = AudioMixPolicy.Smooth(source.volume, target, dt, 1.6f);
            if (target <= 0f && source.volume < .001f && source.isPlaying)
                source.Pause();
            else if (target > 0f && !source.isPlaying)
                source.UnPause();
            if (target > 0f && !source.isPlaying) source.Play();
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused) return;
            sourcesPaused = paused;
            foreach (var source in layerSources)
            {
                if (source == null) continue;
                if (paused) source.Pause();
                else if (!bankMusic) source.UnPause();
            }
            // Bank music pauses with the same truth; SmoothMusic
            // re-asserts play state from gains after unpause.
            foreach (var source in new[]
                     {
                         menuMusicSource, garageMusicSource,
                         raceMusicSources[0], raceMusicSources[1],
                         finalLapSource,
                     })
            {
                if (source == null) continue;
                if (paused && source.isPlaying) source.Pause();
                else if (!paused && source.volume > 0f) source.UnPause();
            }
            SoundBank.SetLoopsPaused(paused);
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
        public static void PlayCountdown(bool final) =>
            PlayCountdownStep(final ? 0 : 1);

        /// <summary>Countdown 3/2/1/GO (step 0) with per-step bank clip.</summary>
        public static void PlayCountdownStep(int step)
        {
            if (instance == null || instance.oneShotSource == null) return;
            var bankId = SoundEventPolicy.CountdownId(step);
            // Invalid step: no clip exists for it, so stay silent
            // instead of inventing a placeholder beep.
            if (bankId == null) return;
            var final = step == 0;
            AudioSettings.RequestMusicDuck(
                AudioMixPolicy.CountdownDuck01(step), .25f);
            instance.oneShotSource.pitch = 1f;
            float trim;
            var clip = BankOrSynth(bankId,
                final ? (Func<AudioClip>)ProceduralAudioSynth.GoTone
                      : ProceduralAudioSynth.CountdownBeep,
                out trim);
            if (clip == null) return;
            instance.oneShotSource.PlayOneShot(
                clip, .5f * AudioSettings.SfxGain * trim);
        }

        /// <summary>Checkpoint confirmation; pitch rises with lap progress.</summary>
        public static void PlayCheckpoint(float progress01)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(.22f, .22f);
            instance.oneShotSource.pitch = AudioMixPolicy.CheckpointStingerPitch(progress01);
            float trim;
            var clip = BankOrSynth(SoundBank.Id.Checkpoint,
                ProceduralAudioSynth.CheckpointStinger, out trim);
            if (clip == null) return;
            instance.oneShotSource.PlayOneShot(
                clip,
                AudioMixPolicy.CheckpointStingerGain *
                AudioSettings.SfxGain * trim);
        }

        public static void PlayFinish(bool won)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(.55f, .8f);
            instance.oneShotSource.pitch = 1f;
            float trim;
            var clip = BankOrSynth(
                won ? SoundBank.Id.MusicVictory : SoundBank.Id.MusicDefeat,
                won ? (Func<AudioClip>)ProceduralAudioSynth.FinishWin
                    : ProceduralAudioSynth.FinishLose,
                out trim);
            if (clip != null)
                instance.oneShotSource.PlayOneShot(
                    clip, .55f * AudioSettings.SfxGain * trim);
            if (won)
                SoundBank.Play(SoundBank.Id.CrowdCheer, .8f);
        }

        public static void PlayUiClick() => PlayUiSound(SoundBank.Id.UiClick);

        /// <summary>
        /// Any UI sound by SoundBank id. A missing ui/* clip falls
        /// back to the synth click so tap feedback is never lost; an
        /// unknown/non-UI id stays silent instead of masking a wiring
        /// bug behind a placeholder click. Plays while paused
        /// (pause/resume/back feedback).
        /// </summary>
        public static void PlayUiSound(string soundId)
        {
            if (instance == null || instance.oneShotSource == null) return;
            if (string.IsNullOrEmpty(soundId) ||
                !soundId.StartsWith("ui/")) return;
            instance.oneShotSource.pitch = 1f;
            var volume = soundId == SoundBank.Id.UiHover ? .18f : .5f;
            float trim;
            var clip = BankOrSynth(
                soundId, ProceduralAudioSynth.UiClick, out trim);
            if (clip == null) return;
            instance.oneShotSource.PlayOneShot(
                clip, volume * AudioSettings.SfxGain * trim);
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
