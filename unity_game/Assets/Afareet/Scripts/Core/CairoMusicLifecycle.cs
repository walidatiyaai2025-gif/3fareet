using Afareet.Vehicle;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>
    /// UAUD-003: single duplicate-safe music player with fade-in,
    /// persisted master/music volume settings, impact/nitro ducking,
    /// and one shared pause truth (game pause, app pause and frozen
    /// timeScale all silence music, engine and SFX together).
    /// Also hosts procedural countdown/finish/UI one-shots so race and
    /// UI code has a stable audio API without owning AudioSources.
    /// The loop is original generated audio; no copyrighted material.
    /// </summary>
    public sealed class CairoMusicLifecycle : MonoBehaviour
    {
        private const float BaseMusicGain = .34f;
        private const float FadeInSeconds = 1.6f;

        private static readonly int[] BassNotes = { 0, 0, 3, 2, 0, 5, 3, 2 };
        private static readonly int[] LeadNotes = { 0, 1, 4, 5, 4, 1, 0, -2 };
        private static CairoMusicLifecycle instance;

        private AudioSource source;
        private AudioSource oneShotSource;
        private AudioClip countdownClip;
        private AudioClip goClip;
        private AudioClip finishWinClip;
        private AudioClip finishLoseClip;
        private AudioClip uiClickClip;
        private float fade01;
        private float duck01;
        private bool sourcePaused;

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
            source = gameObject.AddComponent<AudioSource>();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 64;
            source.volume = 0f;
            source.clip = BuildLoop();
            source.Play();

            oneShotSource = gameObject.AddComponent<AudioSource>();
            oneShotSource.playOnAwake = false;
            oneShotSource.spatialBlend = 0f;
            oneShotSource.priority = 16;

            countdownClip = BuildTone("3Fareet Countdown", 440f, .16f);
            goClip = BuildTone("3Fareet Go", 880f, .38f);
            finishWinClip = BuildArpeggio("3Fareet Finish Win", new[] { 0, 4, 7, 12 });
            finishLoseClip = BuildArpeggio("3Fareet Finish Lose", new[] { 7, 4, 0, -5 });
            uiClickClip = BuildTone("3Fareet UI Click", 1250f, .05f);
        }

        private void Update()
        {
            if (source == null) return;

            // UI click requests arrive via AudioSettings (UI cannot
            // reference Core). Played even while game-paused: the one-shot
            // source is never paused, only the music loop is.
            while (AudioSettings.TryConsumeUiClick())
                PlayUiClick();

            if (AudioSettings.IsPaused)
            {
                if (!sourcePaused)
                {
                    sourcePaused = true;
                    source.Pause();
                }
                return;
            }
            if (sourcePaused)
            {
                sourcePaused = false;
                source.UnPause();
            }

            var dt = Time.unscaledDeltaTime;
            fade01 = Mathf.Clamp01(fade01 + dt / FadeInSeconds);
            duck01 = AudioMixPolicy.StepDuck(duck01, AudioSettings.CurrentDuckTarget(), dt);
            source.volume = AudioMixPolicy.MusicGain(
                BaseMusicGain * fade01, AudioSettings.MasterVolume, AudioSettings.MusicVolume, duck01);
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
        public static void SetMuted(bool muted) => AudioSettings.SetMuted(muted);

        /// <summary>Countdown beep; pass final=true for the GO tone.</summary>
        public static void PlayCountdown(bool final)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(final ? .45f : .30f, .25f);
            instance.oneShotSource.PlayOneShot(
                final ? instance.goClip : instance.countdownClip,
                .5f * AudioSettings.SfxGain);
        }

        public static void PlayFinish(bool won)
        {
            if (instance == null || instance.oneShotSource == null) return;
            AudioSettings.RequestMusicDuck(.55f, .8f);
            instance.oneShotSource.PlayOneShot(
                won ? instance.finishWinClip : instance.finishLoseClip,
                .55f * AudioSettings.SfxGain);
        }

        public static void PlayUiClick()
        {
            if (instance == null || instance.oneShotSource == null) return;
            instance.oneShotSource.PlayOneShot(instance.uiClickClip, .35f * AudioSettings.SfxGain);
        }

        private void OnApplicationPause(bool paused)
        {
            AudioSettings.SetApplicationPaused(paused);
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private static AudioClip BuildTone(string name, float hz, float duration)
        {
            const int sampleRate = 22050;
            var count = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)sampleRate;
                var normalized = i / (float)count;
                var envelope = Mathf.Sin(Mathf.PI * Mathf.Clamp01(normalized * 1.15f));
                data[i] = (Mathf.Sin(2f * Mathf.PI * hz * t) * .6f +
                           Mathf.Sin(2f * Mathf.PI * hz * 2f * t) * .2f) * envelope * .7f;
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildArpeggio(string name, int[] semitones)
        {
            const int sampleRate = 22050;
            const float noteSeconds = .16f;
            var count = Mathf.RoundToInt(sampleRate * noteSeconds * semitones.Length);
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)sampleRate;
                var note = Mathf.Min(semitones.Length - 1, Mathf.FloorToInt(t / noteSeconds));
                var within = t - note * noteSeconds;
                var hz = 440f * Mathf.Pow(2f, semitones[note] / 12f);
                var envelope = Mathf.Exp(-within * 7f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * hz * t) * .55f +
                           Mathf.Sin(2f * Mathf.PI * hz * 2f * t) * .18f) * envelope;
            }
            var clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildLoop()
        {
            const int sampleRate = 22050;
            const float bpm = 100f;
            const int beats = 16;
            var beatSeconds = 60f / bpm;
            var sampleCount = Mathf.CeilToInt(beatSeconds * beats * sampleRate);
            var data = new float[sampleCount];

            for (var i = 0; i < sampleCount; i++)
            {
                var t = i / (float)sampleRate;
                var beatPosition = t / beatSeconds;
                var beatIndex = Mathf.FloorToInt(beatPosition);
                var withinBeat = (beatPosition - beatIndex) * beatSeconds;

                var kick = Mathf.Sin(2f * Mathf.PI * 58f * t) * Mathf.Exp(-withinBeat * 18f) * .38f;
                var clapOn = beatIndex % 4 == 1 || beatIndex % 4 == 3;
                var clap = clapOn ? Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-withinBeat * 30f) * .09f : 0f;

                var bassSemitone = BassNotes[beatIndex % BassNotes.Length] - 12;
                var bassHz = 220f * Mathf.Pow(2f, bassSemitone / 12f);
                var bass = Mathf.Sin(2f * Mathf.PI * bassHz * t) * .18f;

                var eighth = Mathf.FloorToInt(beatPosition * 2f);
                var leadSemitone = LeadNotes[eighth % LeadNotes.Length];
                var leadHz = 330f * Mathf.Pow(2f, leadSemitone / 12f);
                var lead = Mathf.Sin(2f * Mathf.PI * leadHz * t) * (eighth % 2 == 0 ? .11f : .07f);

                var raw = kick + clap + bass + lead;
                data[i] = raw / (1f + Mathf.Abs(raw) * .3f);
            }

            var clip = AudioClip.Create("3Fareet Cairo Rap Shaabi Loop", sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
