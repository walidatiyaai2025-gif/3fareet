using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Shared audio state for UAUD-003: persisted master/music/SFX volumes,
    /// one pause truth for music + engine + SFX, and a music-ducking
    /// request channel that impact/nitro events write and the music
    /// lifecycle reads. Lives in the Vehicle assembly because Core
    /// already references Vehicle (the reverse would be circular).
    /// UI/settings screens call the setters; presentation polls the
    /// getters each frame, so changes apply immediately with no wiring.
    /// </summary>
    public static class AudioSettings
    {
        public const string MasterVolumeKey = "afareet.audio.master";
        public const string MusicVolumeKey = "afareet.audio.music";
        public const string SfxVolumeKey = "afareet.audio.sfx";
        public const string MutedKey = "afareet.audio.muted";
        public const string AmbienceVolumeKey = "afareet.audio.ambience";

        private static bool loaded;
        private static float masterVolume = 0.9f;
        private static float musicVolume = 0.85f;
        private static float sfxVolume = 1f;
        private static float ambienceVolume = 0.8f;
        private static bool muted;
        private static bool gamePaused;
        private static bool applicationPaused;
        private static float duckTarget01;
        private static float duckHoldUntil;

        public static float MasterVolume { get { EnsureLoaded(); return muted ? 0f : masterVolume; } }
        public static float MusicVolume { get { EnsureLoaded(); return musicVolume; } }
        public static float SfxVolume { get { EnsureLoaded(); return sfxVolume; } }
        public static float AmbienceVolume { get { EnsureLoaded(); return ambienceVolume; } }
        public static bool Muted { get { EnsureLoaded(); return muted; } }

        /// <summary>
        /// Persisted slider values ignoring mute, so a settings screen can
        /// initialise its sliders truthfully while muted (MasterVolume
        /// itself reports 0 when muted).
        /// </summary>
        public static float MasterVolumeSetting { get { EnsureLoaded(); return masterVolume; } }
        public static float MusicVolumeSetting { get { EnsureLoaded(); return musicVolume; } }
        public static float SfxVolumeSetting { get { EnsureLoaded(); return sfxVolume; } }
        public static float AmbienceVolumeSetting { get { EnsureLoaded(); return ambienceVolume; } }

        private static readonly Queue<string> pendingUiSounds =
            new Queue<string>();
        private static int suppressedUiClicks;

        /// <summary>
        /// UI assemblies cannot reference the Core music lifecycle, so
        /// UI sounds are requested here (SoundBank ids) and consumed by
        /// CairoMusicLifecycle, which plays them even while paused.
        /// </summary>
        public static void RequestUiClick() => RequestUiSound(SoundBank.Id.UiClick);

        /// <summary>
        /// Queue a specific UI sound (confirm/back/error/purchase/
        /// equip/hover...). With replaceClick, the generic click the
        /// overlay already queued for this same tap is dropped, so a
        /// specific sound never doubles with the plain click. Safe
        /// because the click is queued and replaced synchronously in
        /// the tap handler, before the lifecycle's next Update.
        /// </summary>
        public static void RequestUiSound(string soundId, bool replaceClick = false)
        {
            if (string.IsNullOrEmpty(soundId)) return;
            // Only suppress a click that is actually queued: a leaked
            // suppression would silently eat the next legitimate click.
            if (replaceClick && pendingUiSounds.Contains(SoundBank.Id.UiClick))
                suppressedUiClicks++;
            var queued = pendingUiSounds.Count < 8;
            if (queued)
                pendingUiSounds.Enqueue(soundId);
            if (queued && soundId != SoundBank.Id.UiHover)
                Haptics.UiTap();
        }

        public static bool TryConsumeUiSound(out string soundId)
        {
            soundId = null;
            while (pendingUiSounds.Count > 0)
            {
                var next = pendingUiSounds.Dequeue();
                if (next == SoundBank.Id.UiClick && suppressedUiClicks > 0)
                {
                    suppressedUiClicks--;
                    continue;
                }
                soundId = next;
                return true;
            }
            suppressedUiClicks = 0;
            return false;
        }

        public static bool TryConsumeUiClick()
        {
            string ignored;
            return TryConsumeUiSound(out ignored);
        }

        // Menu music context (sound-wiring wave): the main menu tells
        // the music lifecycle whether the garage/paint screens are up;
        // a live race overrides this in CairoMusicLifecycle.
        public const int MusicContextMenu = 0;
        public const int MusicContextGarage = 1;
        private static int musicContext = MusicContextMenu;

        public static int MusicContext => musicContext;

        public static void SetMusicContext(int context)
        {
            musicContext = context == MusicContextGarage
                ? MusicContextGarage
                : MusicContextMenu;
        }

        /// <summary>Master x SFX multiplier for engine and driving SFX.</summary>
        public static float SfxGain => MasterVolume * SfxVolume;

        /// <summary>Master x ambience multiplier for stage beds/crowd.</summary>
        public static float AmbienceGain => MasterVolume * AmbienceVolume;

        // Dynamic-music channels (AAA wave). RaceAudioDirector writes
        // the intensity target, the player engine writes the sidechain
        // duck, and CairoMusicLifecycle reads both. Static channels keep
        // the assemblies decoupled exactly like the duck request above.
        private static float musicIntensityTarget01 = 0.12f;
        private static float engineDuck01;

        public static float MusicIntensityTarget01 => musicIntensityTarget01;
        public static float EngineDuck01 => engineDuck01;

        public static void SetMusicIntensityTarget(float intensity01)
        {
            // Non-finite input keeps the current target instead of
            // snapping the music back to menu-calm mid-race.
            musicIntensityTarget01 = AudioMixPolicy.ClampVolume(
                intensity01, musicIntensityTarget01);
        }

        public static void SetEngineDuck(float duck01)
        {
            engineDuck01 = AudioMixPolicy.ClampVolume(duck01, engineDuck01);
        }

        public static bool GamePaused => gamePaused;
        public static bool ApplicationPaused => applicationPaused;

        /// <summary>
        /// One pause truth. A frozen timeScale (pause menu) also counts,
        /// so audio can never keep racing behind a paused game even if a
        /// caller forgets SetGamePaused.
        /// </summary>
        public static bool IsPaused => gamePaused || applicationPaused || Time.timeScale <= 0.0001f;

        public static void SetMasterVolume(float volume)
        {
            EnsureLoaded();
            masterVolume = AudioMixPolicy.ClampVolume(volume, masterVolume);
            PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
            PlayerPrefs.Save();
        }

        public static void SetMusicVolume(float volume)
        {
            EnsureLoaded();
            musicVolume = AudioMixPolicy.ClampVolume(volume, musicVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
            PlayerPrefs.Save();
        }

        public static void SetSfxVolume(float volume)
        {
            EnsureLoaded();
            sfxVolume = AudioMixPolicy.ClampVolume(volume, sfxVolume);
            PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
            PlayerPrefs.Save();
        }

        public static void SetAmbienceVolume(float volume)
        {
            EnsureLoaded();
            ambienceVolume = AudioMixPolicy.ClampVolume(volume, ambienceVolume);
            PlayerPrefs.SetFloat(AmbienceVolumeKey, ambienceVolume);
            PlayerPrefs.Save();
        }

        public static void SetMuted(bool value)
        {
            EnsureLoaded();
            muted = value;
            PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetGamePaused(bool paused)
        {
            gamePaused = paused;
        }

        public static void SetApplicationPaused(bool paused)
        {
            applicationPaused = paused;
        }

        /// <summary>Ask the music to duck (impact, nitro burst, countdown).</summary>
        public static void RequestMusicDuck(float amount01, float holdSeconds)
        {
            var amount = AudioMixPolicy.ClampVolume(amount01, 0f);
            if (amount >= CurrentDuckTarget() || Time.unscaledTime >= duckHoldUntil)
            {
                duckTarget01 = amount;
                // Clamp the hold: a non-finite or absurd hold must
                // never duck the music for the rest of the session.
                var hold = float.IsNaN(holdSeconds) || float.IsInfinity(holdSeconds)
                    ? 0f
                    : Mathf.Clamp(holdSeconds, 0f, 2f);
                duckHoldUntil = Time.unscaledTime + hold;
            }
        }

        /// <summary>Current duck target; expires back to zero after its hold.</summary>
        public static float CurrentDuckTarget()
        {
            return Time.unscaledTime < duckHoldUntil ? duckTarget01 : 0f;
        }

        /// <summary>Re-read persisted values (settings screen reset, tests).</summary>
        public static void Reload()
        {
            loaded = false;
            EnsureLoaded();
        }

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            masterVolume = AudioMixPolicy.ClampVolume(PlayerPrefs.GetFloat(MasterVolumeKey, 0.9f), 0.9f);
            musicVolume = AudioMixPolicy.ClampVolume(PlayerPrefs.GetFloat(MusicVolumeKey, 0.85f), 0.85f);
            sfxVolume = AudioMixPolicy.ClampVolume(PlayerPrefs.GetFloat(SfxVolumeKey, 1f), 1f);
            ambienceVolume = AudioMixPolicy.ClampVolume(PlayerPrefs.GetFloat(AmbienceVolumeKey, 0.8f), 0.8f);
            muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
        }
    }
}
