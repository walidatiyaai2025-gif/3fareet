using Afareet.Vehicle;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using Afareet.Vehicle.Handling;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>
    /// Sane first-run defaults, written once (marker pref) and only for
    /// keys the player has never set, so upgrading players keep their
    /// existing choices. Everything here defaults ON in its own settings
    /// class already; writing the keys explicitly makes the first-run
    /// state inspectable in prefs/logs and protects against a future
    /// default flip silently changing a fresh install's feel.
    /// </summary>
    public static class FirstRunDefaults
    {
        public const string FirstRunPlayerPrefsKey = "afareet.first_run.v1";

        public static void ApplyIfNeeded()
        {
            if (PlayerPrefs.GetInt(FirstRunPlayerPrefsKey, 0) == 1)
                return;

            SetIntIfAbsent(HandlingActivation.AuthorityPlayerPrefsKey, 1);
            SetIntIfAbsent(HapticsSettings.EnabledKey, 1);
            if (!PlayerPrefs.HasKey(HapticsSettings.IntensityKey))
                PlayerPrefs.SetFloat(HapticsSettings.IntensityKey, 1f);
            SetIntIfAbsent(PostFxPolicy.EnabledKey, 1);
            SetIntIfAbsent(PostFxPolicy.BloomKey, 1);
            SetIntIfAbsent(PostFxPolicy.SpeedLinesKey, 1);
            SetIntIfAbsent(AudioSettings.MutedKey, 0);
            // Volumes/quality/locale keep their class defaults
            // (audio 0.9/0.85/1.0 unmuted, quality Auto, device locale).

            PlayerPrefs.SetInt(FirstRunPlayerPrefsKey, 1);
            PlayerPrefs.Save();
            Debug.Log(
                "AFAREET_FIRST_RUN defaults=handling-authority-on," +
                "haptics-on,post-on,audio-on,quality-auto verified=false");
        }

        private static void SetIntIfAbsent(string key, int value)
        {
            if (!PlayerPrefs.HasKey(key))
                PlayerPrefs.SetInt(key, value);
        }
    }
}
