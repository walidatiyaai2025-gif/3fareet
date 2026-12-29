using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Complete generated sound set (tools/audio/generate_sounds.py,
    /// 100% original synthesis) loaded from Resources/Audio.
    /// One-shots use a small pooled set of AudioSources; loops get a
    /// dedicated source per id. Volumes respect AudioSettings:
    /// music/* -> master x music, ambience/* -> AmbienceGain,
    /// everything else -> SfxGain. Missing clips fail silent so the
    /// older ProceduralAudioSynth paths remain a safe fallback.
    /// Sound-wiring wave: every gameplay/UI event now routes here.
    /// Presenters take ClipOr(id, synthFallback) into their existing
    /// spatial/pause-managed sources (no double-play, synth remains
    /// the fallback when a clip is missing); one-shots without a
    /// presenter use Play(id). Loop sources owned here pause with the
    /// application via the host component. See docs/audio/SOUND_WIRING.md.
    /// </summary>
    public static class SoundBank
    {
        public const string ResourceRoot = "Audio/";

        private static readonly Dictionary<string, AudioClip> Cache =
            new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, AudioSource> Loops =
            new Dictionary<string, AudioSource>();
        private static AudioSource[] pool;
        private static int poolIndex;
        private static GameObject host;

        public static AudioClip Load(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            AudioClip clip;
            if (Cache.TryGetValue(id, out clip)) return clip;
            clip = Resources.Load<AudioClip>(ResourceRoot + id);
            Cache[id] = clip; // cache misses too: no repeated Resources scans
            return clip;
        }

        /// <summary>
        /// Bank clip for a presenter-owned source, or the caller's
        /// ProceduralAudioSynth fallback when the clip is missing.
        /// The fallback is only built when needed (pass a method group
        /// result lazily via the Func overload in hot paths is overkill:
        /// synth clips are cached statics).
        /// </summary>
        public static AudioClip ClipOr(string id, AudioClip fallback)
        {
            var clip = Load(id);
            return clip != null ? clip : fallback;
        }

        /// <summary>True when the generated clip is present in the build.</summary>
        public static bool Has(string id) => Load(id) != null;

        /// <summary>
        /// Per-category loudness trim vs the synth mix the gains were
        /// tuned for (generated engine loops run hot at ~-7 dB RMS,
        /// music ~-13 dB). Applied by Play; loop presenters multiply
        /// it into their settings gain. Ear-check on device pending.
        /// </summary>
        public static float TrimFor(string id)
        {
            if (id == null) return 1f;
            if (id.StartsWith("engine/")) return 0.55f;
            if (id.StartsWith("music/")) return 0.8f;
            if (id.StartsWith("ambience/")) return 1.15f;
            if (id.StartsWith("ui/")) return 0.85f;
            return 1f;
        }

        public static float GainFor(string id)
        {
            if (id != null && id.StartsWith("music/"))
                return AudioSettings.MasterVolume * AudioSettings.MusicVolume;
            if (id != null && id.StartsWith("ambience/"))
                return AudioSettings.AmbienceGain;
            return AudioSettings.SfxGain;
        }

        /// <summary>Fire-and-forget one-shot. Returns false if clip missing.</summary>
        public static bool Play(string id, float volumeScale = 1f, float pitch = 1f)
        {
            var clip = Load(id);
            if (clip == null) return false;
            var src = NextPoolSource();
            if (src == null) return false;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            src.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * GainFor(id) * TrimFor(id));
            return true;
        }

        /// <summary>Start (or keep) a looping clip; volume follows settings.</summary>
        public static bool PlayLoop(string id, float volumeScale = 1f)
        {
            var clip = Load(id);
            if (clip == null) return false;
            AudioSource src;
            if (!Loops.TryGetValue(id, out src) || src == null)
            {
                src = NewSource("SoundBankLoop:" + id);
                if (src == null) return false;
                src.clip = clip;
                src.loop = true;
                Loops[id] = src;
            }
            src.volume = Mathf.Clamp01(volumeScale) * GainFor(id) * TrimFor(id);
            if (!src.isPlaying) src.Play();
            return true;
        }

        public static void SetLoopVolume(string id, float volumeScale)
        {
            AudioSource src;
            if (Loops.TryGetValue(id, out src) && src != null)
                src.volume = Mathf.Clamp01(volumeScale) * GainFor(id) * TrimFor(id);
        }

        public static void StopLoop(string id)
        {
            AudioSource src;
            if (Loops.TryGetValue(id, out src) && src != null) src.Stop();
        }

        public static void StopAllLoops()
        {
            foreach (var src in Loops.Values)
                if (src != null) src.Stop();
        }

        public static void SetLoopPitch(string id, float pitch)
        {
            AudioSource src;
            if (Loops.TryGetValue(id, out src) && src != null)
                src.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        }

        private static bool loopsPaused;

        /// <summary>
        /// Pause/unpause every bank-owned loop (music/ambience/surface
        /// loops a presenter owns pause through that presenter instead).
        /// Idempotent; directors may assert it every frame so an
        /// application-pause unpause can never restart audio behind
        /// the pause menu. Pool one-shots are never paused: UI
        /// pause/resume/click feedback must sound while paused.
        /// </summary>
        public static void SetLoopsPaused(bool paused)
        {
            if (paused == loopsPaused) return;
            loopsPaused = paused;
            foreach (var src in Loops.Values)
            {
                if (src == null) continue;
                if (paused)
                {
                    if (src.isPlaying) src.Pause();
                }
                else if (src.clip != null && src.volume > 0f)
                {
                    src.UnPause();
                    if (!src.isPlaying) src.Play();
                }
            }
        }

        public static bool LoopsPaused => loopsPaused;

        private static AudioSource NextPoolSource()
        {
            if (pool == null)
            {
                pool = new AudioSource[12];
                for (int i = 0; i < pool.Length; i++)
                    pool[i] = NewSource("SoundBankPool:" + i);
            }
            // Prefer an idle source; otherwise steal round-robin.
            for (int i = 0; i < pool.Length; i++)
            {
                var s = pool[(poolIndex + i) % pool.Length];
                if (s != null && !s.isPlaying)
                {
                    poolIndex = (poolIndex + i + 1) % pool.Length;
                    return s;
                }
            }
            var steal = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            return steal;
        }

        private static AudioSource NewSource(string name)
        {
            if (host == null)
            {
                host = new GameObject("AfareetSoundBank");
                Object.DontDestroyOnLoad(host);
                host.AddComponent<SoundBankHost>();
            }
            var src = host.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            return src;
        }

        // Canonical ids (mirror docs/audio/SOUND_MANIFEST.md).
        public static class Id
        {
            public const string MusicMainMenu = "music/main_menu";
            public const string MusicGarage = "music/garage";
            public const string MusicFinalLap = "music/final_lap";
            public const string MusicVictory = "music/victory";
            public const string MusicDefeat = "music/defeat";
            public const string EngineIdle = "engine/idle";
            public const string EngineLow = "engine/low";
            public const string EngineMid = "engine/mid";
            public const string EngineHigh = "engine/high";
            public const string EngineLoad = "engine/load";
            public const string EngineNitro = "engine/nitro";
            public const string GearShift = "engine/gear_shift";
            public const string Backfire = "engine/backfire";
            public const string SkidDrift = "driving/skid_drift";
            public const string Handbrake = "driving/handbrake";
            public const string WindLow = "driving/wind_low";
            public const string WindHigh = "driving/wind_high";
            public const string KerbBump = "driving/kerb_bump";
            public const string Bump = "driving/bump_single";
            public const string NitroBoost = "driving/nitro_boost";
            public const string NitroLoop = "driving/nitro_loop";
            public const string Scrape = "impact/scrape";
            public const string CrashLight = "impact/crash_light";
            public const string CrashMedium = "impact/crash_medium";
            public const string CrashHeavy = "impact/crash_heavy";
            public const string Glass = "impact/glass";
            public const string MetalCrunch = "impact/metal_crunch";
            public const string Checkpoint = "gameplay/checkpoint";
            public const string NearMiss = "gameplay/near_miss";
            public const string Overtake = "gameplay/overtake";
            public const string PowerupPickup = "gameplay/powerup_pickup";
            public const string PowerupUse = "gameplay/powerup_use";
            public const string EliminationWarning = "gameplay/elimination_warning";
            public const string DriftTick = "gameplay/drift_tick";
            public const string CoinReward = "gameplay/coin_reward";
            public const string StarReward = "gameplay/star_reward";
            public const string UnlockFanfare = "gameplay/unlock_fanfare";
            public const string WrongWay = "gameplay/wrong_way";
            public const string UiClick = "ui/click";
            public const string UiHover = "ui/hover";
            public const string UiBack = "ui/back";
            public const string UiConfirm = "ui/confirm";
            public const string UiError = "ui/error";
            public const string UiPurchase = "ui/purchase";
            public const string UiEquip = "ui/equip";
            public const string UiPause = "ui/pause";
            public const string UiResume = "ui/resume";
            public const string Countdown3 = "music/countdown_3";
            public const string Countdown2 = "music/countdown_2";
            public const string Countdown1 = "music/countdown_1";
            public const string CountdownGo = "music/countdown_go";
            public const string CrowdLoop = "ambience/crowd_loop";
            public const string SurfaceSand = "driving/surface_sand";
            public const string SurfaceGravel = "driving/surface_gravel";
            public const string SurfaceWet = "driving/surface_wet";
            public const string CrowdCheer = "ambience/crowd_cheer";
            public const string CarHorn = "ambience/car_horn";

            /// <summary>Every generated clip id (67); coverage tests
            /// assert each is wired or listed unused with a reason in
            /// docs/audio/SOUND_WIRING.md.</summary>
            public static readonly string[] All =
            {
                "ambience/car_horn", "ambience/city_night",
                "ambience/crowd_cheer", "ambience/crowd_loop",
                "ambience/desert_wind", "ambience/downtown",
                "ambience/highway", "ambience/nile",
                "driving/bump_single", "driving/handbrake",
                "driving/kerb_bump", "driving/nitro_boost",
                "driving/nitro_loop", "driving/skid_drift",
                "driving/surface_gravel", "driving/surface_sand",
                "driving/surface_wet", "driving/wind_high",
                "driving/wind_low",
                "engine/backfire", "engine/gear_shift", "engine/high",
                "engine/idle", "engine/load", "engine/low",
                "engine/mid", "engine/nitro",
                "gameplay/checkpoint", "gameplay/coin_reward",
                "gameplay/drift_tick", "gameplay/elimination_warning",
                "gameplay/near_miss", "gameplay/overtake",
                "gameplay/powerup_pickup", "gameplay/powerup_use",
                "gameplay/star_reward", "gameplay/unlock_fanfare",
                "gameplay/wrong_way",
                "impact/crash_heavy", "impact/crash_light",
                "impact/crash_medium", "impact/glass",
                "impact/metal_crunch", "impact/scrape",
                "music/countdown_1", "music/countdown_2",
                "music/countdown_3", "music/countdown_go",
                "music/defeat", "music/final_lap", "music/garage",
                "music/main_menu", "music/race_cairo_night",
                "music/race_corniche", "music/race_downtown",
                "music/race_giza", "music/race_ring_road",
                "music/victory",
                "ui/back", "ui/click", "ui/confirm", "ui/equip",
                "ui/error", "ui/hover", "ui/pause", "ui/purchase",
                "ui/resume",
            };

            public static string RaceMusicForStage(string stageId)
            {
                switch (stageId)
                {
                    case "nile_corniche": return "music/race_corniche";
                    case "downtown": return "music/race_downtown";
                    case "giza": return "music/race_giza";
                    case "ring_road": return "music/race_ring_road";
                    default: return "music/race_cairo_night";
                }
            }

            public static string AmbienceForStage(string stageId)
            {
                switch (stageId)
                {
                    case "nile_corniche": return "ambience/nile";
                    case "downtown": return "ambience/downtown";
                    case "giza": return "ambience/desert_wind";
                    case "ring_road": return "ambience/highway";
                    default: return "ambience/city_night";
                }
            }

            public static string SurfaceLoop(string surface)
            {
                switch (surface)
                {
                    case "sand": return SurfaceSand;
                    case "gravel": return SurfaceGravel;
                    case "wet": return SurfaceWet;
                    default: return null;
                }
            }
        }
    }

    /// <summary>
    /// Application pause/focus truth for bank-owned loops. Game pause
    /// is asserted separately by the directors (AudioSettings.IsPaused)
    /// every frame, so resuming the app behind the pause menu stays
    /// silent. CairoMusicLifecycle owns the shared application-pause
    /// flag in AudioSettings; this only mirrors it onto bank loops.
    /// </summary>
    internal sealed class SoundBankHost : MonoBehaviour
    {
        private void OnApplicationPause(bool paused)
        {
            if (paused) SoundBank.SetLoopsPaused(true);
            else if (!AudioSettings.IsPaused) SoundBank.SetLoopsPaused(false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) SoundBank.SetLoopsPaused(true);
            else if (!AudioSettings.IsPaused) SoundBank.SetLoopsPaused(false);
        }
    }
}
