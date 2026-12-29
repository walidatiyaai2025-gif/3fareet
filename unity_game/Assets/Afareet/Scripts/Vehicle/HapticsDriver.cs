using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Afareet.Vehicle
{
    /// <summary>
    /// Public haptics facade + platform driver.
    ///
    /// Android: VibrationEffect waveform (API 26+) via AndroidJavaObject
    /// for true amplitude/duration patterns; older devices fall back to
    /// the deprecated timed-pattern vibrate, and any JNI failure falls
    /// back to Handheld.Vibrate for strong impacts only.
    /// iOS: Taptic Engine via the AfareetHaptics native plugin
    /// (Plugins/iOS/AfareetHaptics.mm), guarded so a missing plugin is a
    /// silent no-op rather than a crash. Patterns map to impact styles
    /// by peak amplitude; iOS has no waveform API pre-CoreHaptics, so
    /// multi-thump patterns play their strongest beat.
    /// Editor/desktop: no-op.
    ///
    /// All entry points are safe to call from any assembly that can see
    /// Afareet.Vehicle (Race, UI, Core all reference it).
    ///
    /// Android permission: the merged manifest must declare
    /// android.permission.VIBRATE or every call below is a silent
    /// no-op on device. This repo carries no custom AndroidManifest
    /// (Unity generates it), so the permission can only be verified
    /// in the built APK's merged manifest -- a build-time check, not
    /// something this file can assert. Do not claim haptics verified
    /// until that merged manifest has been inspected.
    /// </summary>
    public static class Haptics
    {
        private static readonly Dictionary<HapticEventKind, float> LastPlayByKind =
            new Dictionary<HapticEventKind, float>();
        private static float lastAnyPlay = -10f;
        private static int lastAnyPriority;

        // ---- Semantic entry points (UI / race flow hooks) ------------------

        public static void UiTap() => Play(HapticEventKind.UiTap, HapticsPolicy.UiTap());
        public static void Checkpoint() => Play(HapticEventKind.Checkpoint, HapticsPolicy.Checkpoint());
        public static void CountdownTick() => Play(HapticEventKind.CountdownTick, HapticsPolicy.CountdownTick());
        public static void CountdownGo() => Play(HapticEventKind.CountdownGo, HapticsPolicy.CountdownGo());
        public static void NearMiss(float clearanceMeters, float relativeSpeedMps) =>
            Play(HapticEventKind.NearMiss, HapticsPolicy.NearMiss(clearanceMeters, relativeSpeedMps));
        public static void NitroPulse(bool activationEdge) =>
            Play(HapticEventKind.NitroPulse, HapticsPolicy.NitroPulse(activationEdge));
        public static void DriftScrub(float lateralSlipMps, float speedKph) =>
            Play(HapticEventKind.DriftScrub, HapticsPolicy.DriftScrub(lateralSlipMps, speedKph));
        public static void SurfaceRumble(ArcadeSurfaceKind surface, float speedKph) =>
            Play(HapticEventKind.SurfaceRumble, HapticsPolicy.SurfaceRumble(surface, speedKph));
        public static void Bump(float verticalAccelMps2, float speedKph) =>
            Play(HapticEventKind.Bump, HapticsPolicy.Bump(verticalAccelMps2, speedKph));
        public static void KerbStrike(float lateralImpulseMps) =>
            Play(HapticEventKind.KerbStrike, HapticsPolicy.KerbStrike(lateralImpulseMps));
        public static void WallScrape(float tangentialSpeedMps) =>
            Play(HapticEventKind.WallScrape, HapticsPolicy.WallScrape(tangentialSpeedMps));
        public static void Crash(float impactSpeedMps) =>
            Play(HapticEventKind.Crash, HapticsPolicy.Crash(impactSpeedMps));
        public static void Landing(float fallSpeedMps, float airTimeSeconds) =>
            Play(HapticEventKind.Landing, HapticsPolicy.Landing(fallSpeedMps, airTimeSeconds));

        // ---- Core play path -------------------------------------------------

        public static void Play(HapticEventKind kind, HapticPattern pattern)
        {
            // Driving feedback must not buzz behind the pause menu;
            // UI taps and the countdown still read while paused.
            if (AudioSettings.IsPaused &&
                kind != HapticEventKind.UiTap &&
                kind != HapticEventKind.CountdownTick &&
                kind != HapticEventKind.CountdownGo)
                return;
            var scaled = HapticsPolicy.Scale(
                pattern, HapticsSettings.Enabled, HapticsSettings.Intensity,
                HapticsSettings.ReducedMotion);
            if (scaled.IsEmpty) return;

            var now = Time.unscaledTime;
            LastPlayByKind.TryGetValue(kind, out var lastOfKind);
            if (!LastPlayByKind.ContainsKey(kind)) lastOfKind = -10f;
            if (!HapticsPolicy.ShouldPlay(
                    kind, scaled.Priority, now, lastOfKind, lastAnyPlay, lastAnyPriority))
                return;

            LastPlayByKind[kind] = now;
            lastAnyPlay = now;
            lastAnyPriority = scaled.Priority;
            PlayPlatform(scaled);
        }

        public static void Cancel()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { Vibrator?.Call("cancel"); }
            catch (Exception) { /* motor already idle */ }
#endif
        }

        // ---- Platform backends ----------------------------------------------

        private static void PlayPlatform(HapticPattern pattern)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroid(pattern);
#elif UNITY_IOS && !UNITY_EDITOR
            PlayIos(pattern);
#else
            _ = pattern;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject vibrator;
        private static int sdkInt = -1;
        private static bool androidUnavailable;

        private static AndroidJavaObject Vibrator
        {
            get
            {
                if (vibrator != null || androidUnavailable) return vibrator;
                try
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        vibrator = activity.Call<AndroidJavaObject>(
                            "getSystemService", "vibrator");
                    }
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        sdkInt = version.GetStatic<int>("SDK_INT");
                    if (vibrator == null || !vibrator.Call<bool>("hasVibrator"))
                        androidUnavailable = true;
                }
                catch (Exception)
                {
                    androidUnavailable = true;
                }
                return vibrator;
            }
        }

        private static void PlayAndroid(HapticPattern pattern)
        {
            var v = Vibrator;
            if (v == null)
            {
                if (pattern.PeakAmplitude >= 200) Handheld.Vibrate();
                return;
            }

            try
            {
                if (sdkInt >= 26)
                {
                    using (var effectClass = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effectClass.CallStatic<AndroidJavaObject>(
                               "createWaveform", pattern.Timings, pattern.Amplitudes, -1))
                    {
                        v.Call("vibrate", effect);
                    }
                }
                else
                {
                    // Pre-Oreo: timed pattern only, amplitudes ignored by OS.
                    v.Call("vibrate", pattern.Timings, -1);
                }
            }
            catch (Exception)
            {
                if (pattern.PeakAmplitude >= 200) Handheld.Vibrate();
            }
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void AfareetHapticsImpact(int style);

        [DllImport("__Internal")]
        private static extern void AfareetHapticsNotification(int type);

        private static bool iosUnavailable;

        private static void PlayIos(HapticPattern pattern)
        {
            if (iosUnavailable) return;
            try
            {
                // UIImpactFeedbackStyle: 0 light, 1 medium, 2 heavy,
                // 3 soft, 4 rigid. Crash/landing-grade peaks use rigid.
                var peak = pattern.PeakAmplitude;
                var style = peak >= 230 ? 4 : peak >= 180 ? 2 : peak >= 120 ? 1 : 0;
                AfareetHapticsImpact(style);
            }
            catch (EntryPointNotFoundException)
            {
                iosUnavailable = true;
            }
            catch (DllNotFoundException)
            {
                iosUnavailable = true;
            }
        }
#endif
    }
}
