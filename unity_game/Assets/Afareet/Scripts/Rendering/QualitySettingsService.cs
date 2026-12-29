using System;
using UnityEngine;

namespace Afareet.Rendering
{
    /// <summary>
    /// Settings-UI hooks for quality. The settings screen (UI worker) renders
    /// QualityLabels and calls these; persistence + live apply live here so
    /// UI code holds no policy. Manual tier override and the 30/60 FPS
    /// target survive restarts via PlayerPrefs. Choosing Auto clears the
    /// manual override and re-runs device classification.
    /// </summary>
    public static class QualitySettingsService
    {
        public static bool IsAuto =>
            !MobileRenderQualityPolicy.TryParseOverride(
                PlayerPrefs.GetString(MobileRenderQualityPolicy.ModePlayerPrefsKey, "auto"), out _);

        public static MobileRenderTier? ManualTier =>
            MobileRenderQualityPolicy.TryParseOverride(
                PlayerPrefs.GetString(MobileRenderQualityPolicy.ModePlayerPrefsKey, "auto"), out var tier)
                ? tier : null;

        /// <summary>30/60 when the player picked one, else 0 = tier default.</summary>
        public static int FpsTargetOverride
        {
            get
            {
                var fps = PlayerPrefs.GetInt(MobileRenderQualityPolicy.FpsTargetPlayerPrefsKey, 0);
                return fps == 30 || fps == 60 ? fps : 0;
            }
        }

        public static bool QaOverlayEnabled =>
            PlayerPrefs.GetInt(MobileRenderQualityPolicy.QaOverlayPlayerPrefsKey, 0) == 1;

        public static void SetAuto()
        {
            PlayerPrefs.SetString(MobileRenderQualityPolicy.ModePlayerPrefsKey, "auto");
            PlayerPrefs.Save();
            MobileRenderQualityController.ReloadFromSettings();
        }

        public static void SetManualTier(MobileRenderTier tier)
        {
            if (tier < MobileRenderTier.Low || tier > MobileRenderTier.Ultra)
                throw new ArgumentOutOfRangeException(nameof(tier));
            PlayerPrefs.SetString(
                MobileRenderQualityPolicy.ModePlayerPrefsKey, tier.ToString().ToLowerInvariant());
            PlayerPrefs.Save();
            MobileRenderQualityController.ReloadFromSettings();
        }

        /// <summary>fps: 30, 60, or 0 for tier default.</summary>
        public static void SetFpsTarget(int fps)
        {
            if (fps != 0 && fps != 30 && fps != 60)
                throw new ArgumentOutOfRangeException(nameof(fps), "FPS target must be 0, 30 or 60.");
            PlayerPrefs.SetInt(MobileRenderQualityPolicy.FpsTargetPlayerPrefsKey, fps);
            PlayerPrefs.Save();
            MobileRenderQualityController.ReloadFromSettings();
        }

        public static void SetQaOverlay(bool enabled)
        {
            PlayerPrefs.SetInt(MobileRenderQualityPolicy.QaOverlayPlayerPrefsKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            PerfQaOverlay.RefreshVisibility();
        }
    }
}
