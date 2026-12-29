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

        private static bool loaded;
        private static float masterVolume = 0.9f;
        private static float musicVolume = 0.85f;
        private static float sfxVolume = 1f;
        private static bool muted;
        private static bool gamePaused;
        private static bool applicationPaused;
        private static float duckTarget01;
        private static float duckHoldUntil;

        public static float MasterVolume { get { EnsureLoaded(); return muted ? 0f : masterVolume; } }
        public static float MusicVolume { get { EnsureLoaded(); return musicVolume; } }
        public static float SfxVolume { get { EnsureLoaded(); return sfxVolume; } }
        public static bool Muted { get { EnsureLoaded(); return muted; } }

        /// <summary>
        /// Persisted slider values ignoring mute, so a settings screen can
        /// initialise its sliders truthfully while muted (MasterVolume
        /// itself reports 0 when muted).
        /// </summary>
        public static float MasterVolumeSetting { get { EnsureLoaded(); return masterVolume; } }
        public static float MusicVolumeSetting { get { EnsureLoaded(); return musicVolume; } }
        public static float SfxVolumeSetting { get { EnsureLoaded(); return sfxVolume; } }

        private static int pendingUiClicks;

        /// <summary>
        /// UI assemblies cannot reference the Core music lifecycle, so
        /// clicks are requested here and consumed by CairoMusicLifecycle.
        /// </summary>
        public static void RequestUiClick()
        {
            if (pendingUiClicks < 4)
                pendingUiClicks++;
            Haptics.UiTap();
        }

        public static bool TryConsumeUiClick()
        {
            if (pendingUiClicks <= 0)
                return false;
            pendingUiClicks--;
            return true;
        }

        /// <summary>Master x SFX multiplier for engine and driving SFX.</summary>
        public static float SfxGain => MasterVolume * SfxVolume;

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
                duckHoldUntil = Time.unscaledTime + Mathf.Max(0f, holdSeconds);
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
            muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
        }
    }
}
