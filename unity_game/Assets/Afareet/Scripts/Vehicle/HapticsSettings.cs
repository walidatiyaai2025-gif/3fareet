using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Persisted haptics preferences, mirroring AudioSettings' pattern so a
    /// settings screen can bind toggle + intensity slider with no wiring.
    /// Reduced motion reuses the existing camera accessibility key: users
    /// who asked for less motion get softer haptics, not none, because
    /// impact feedback is also a safety/driving cue.
    /// </summary>
    public static class HapticsSettings
    {
        public const string EnabledKey = "afareet.haptics.enabled";
        public const string IntensityKey = "afareet.haptics.intensity";
        public const string ReducedMotionKey = "afareet.camera.reduced_motion";

        private static bool loaded;
        private static bool enabled = true;
        private static float intensity = 1f;

        public static bool Enabled { get { EnsureLoaded(); return enabled; } }
        public static float Intensity { get { EnsureLoaded(); return intensity; } }
        public static bool ReducedMotion =>
            PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        public static void SetEnabled(bool value)
        {
            EnsureLoaded();
            enabled = value;
            PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
            PlayerPrefs.Save();
            if (!value) Haptics.Cancel();
        }

        public static void SetIntensity(float value01)
        {
            EnsureLoaded();
            intensity = float.IsNaN(value01) ? intensity : Mathf.Clamp01(value01);
            PlayerPrefs.SetFloat(IntensityKey, intensity);
            PlayerPrefs.Save();
        }

        /// <summary>Current named tier over the persisted intensity.</summary>
        public static HapticsPolicy.HapticTier Tier =>
            Enabled
                ? HapticsPolicy.TierForIntensity(Intensity)
                : HapticsPolicy.HapticTier.Off;

        /// <summary>
        /// Apply a tier preset: Off disables (and cancels any live
        /// pattern), any other tier enables at its preset intensity.
        /// Both halves persist through the existing keys.
        /// </summary>
        public static void SetTier(HapticsPolicy.HapticTier tier)
        {
            if (tier == HapticsPolicy.HapticTier.Off)
            {
                SetEnabled(false);
                return;
            }
            SetIntensity(HapticsPolicy.IntensityForTier(tier));
            SetEnabled(true);
        }

        /// <summary>Re-read persisted values (settings reset, tests).</summary>
        public static void Reload()
        {
            loaded = false;
            EnsureLoaded();
        }

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            enabled = PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            var storedIntensity = PlayerPrefs.GetFloat(IntensityKey, 1f);
            intensity = float.IsNaN(storedIntensity)
                ? 1f
                : Mathf.Clamp01(storedIntensity);
        }
    }
}
