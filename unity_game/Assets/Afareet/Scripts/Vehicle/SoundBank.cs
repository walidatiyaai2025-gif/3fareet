using System;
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
        // Loops the caller still wants audible. Pause/unpause only
        // ever resumes these: a stopped loop must never resurrect
        // when the app regains focus or the pause menu closes.
        private static readonly HashSet<string> LoopIntent =
            new HashSet<string>();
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
            if (id.StartsWith("engine/", StringComparison.Ordinal)) return 0.55f;
            if (id.StartsWith("music/", StringComparison.Ordinal)) return 0.8f;
            if (id.StartsWith("ambience/", StringComparison.Ordinal)) return 1.15f;
            if (id.StartsWith("ui/", StringComparison.Ordinal)) return 0.85f;
            return 1f;
        }

        public static float GainFor(string id)
        {
            if (id != null && id.StartsWith("music/", StringComparison.Ordinal))
                return AudioSettings.MasterVolume * AudioSettings.MusicVolume;
            if (id != null && id.StartsWith("ambience/", StringComparison.Ordinal))
                return AudioSettings.AmbienceGain;
            return AudioSettings.SfxGain;
        }

        /// <summary>Pitch clamp shared by pool and loops; NaN/Inf
        /// (bad telemetry maths upstream) fall back to unity instead
        /// of poisoning a pooled source for every later one-shot.</summary>
        public static float ClampPitch(float pitch) =>
            float.IsNaN(pitch) || float.IsInfinity(pitch)
                ? 1f
                : Mathf.Clamp(pitch, 0.5f, 2f);

        /// <summary>Gain clamp: NaN/Inf become silence, and the final
        /// layered gain never exceeds 1 so trim boosts (ambience
        /// 1.15x) cannot push a one-shot into clipping.</summary>
        public static float ClampGain(float gain) =>
            float.IsNaN(gain) || float.IsInfinity(gain)
                ? 0f
                : Mathf.Clamp01(gain);

        /// <summary>Fire-and-forget one-shot. Returns false if clip missing.</summary>
        public static bool Play(string id, float volumeScale = 1f, float pitch = 1f)
        {
            var clip = Load(id);
            if (clip == null) return false;
            var src = NextPoolSource();
            if (src == null) return false;
            src.pitch = ClampPitch(pitch);
            src.PlayOneShot(clip,
                ClampGain(ClampGain(volumeScale) * GainFor(id) * TrimFor(id)));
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
                src = NewSource();
                if (src == null) return false;
                src.clip = clip;
                src.loop = true;
                Loops[id] = src;
            }
            LoopIntent.Add(id);
            src.volume = ClampGain(
                ClampGain(volumeScale) * GainFor(id) * TrimFor(id));
            // Respect an asserted pause: record intent and let
            // SetLoopsPaused(false) start it, never sound behind
            // the pause menu / backgrounded app.
            if (!loopsPaused && !src.isPlaying) src.Play();
            return true;
        }

        public static void SetLoopVolume(string id, float volumeScale)
        {
            AudioSource src;
            if (id != null && Loops.TryGetValue(id, out src) && src != null)
                src.volume = ClampGain(
                    ClampGain(volumeScale) * GainFor(id) * TrimFor(id));
        }

        public static void StopLoop(string id)
        {
            if (id == null) return;
            LoopIntent.Remove(id);
            AudioSource src;
            if (Loops.TryGetValue(id, out src) && src != null) src.Stop();
        }

        public static void StopAllLoops()
        {
            LoopIntent.Clear();
            foreach (var src in Loops.Values)
                if (src != null) src.Stop();
        }

        public static void SetLoopPitch(string id, float pitch)
        {
            AudioSource src;
            if (id != null && Loops.TryGetValue(id, out src) && src != null)
                src.pitch = ClampPitch(pitch);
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
            foreach (var pair in Loops)
            {
                var src = pair.Value;
                if (src == null) continue;
                if (paused)
                {
                    if (src.isPlaying) src.Pause();
                }
                else if (src.clip != null && LoopIntent.Contains(pair.Key))
                {
                    // Intent, not volume, decides: a loop ducked to
                    // zero while paused must still be running (silent)
                    // so raising its volume later is audible at once.
                    src.UnPause();
                    if (!src.isPlaying) src.Play();
                }
            }
        }

        public static bool LoopsPaused => loopsPaused;

        private static AudioSource NextPoolSource()
        {
            if (pool == null) pool = new AudioSource[12];
            // Prefer an idle source; otherwise steal round-robin.
            // Destroyed slots (host torn down) are rebuilt in place:
            // a fake-null slot must not silence the pool forever.
            for (int i = 0; i < pool.Length; i++)
            {
                int slot = (poolIndex + i) % pool.Length;
                var s = pool[slot];
                if (s == null) s = pool[slot] = NewSource();
                if (s != null && !s.isPlaying)
                {
                    poolIndex = (slot + 1) % pool.Length;
                    return s;
                }
            }
            var steal = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            // Voice budget: cutting the stolen voice stops the new
            // pitch retuning an in-flight one-shot on this source
            // and caps simultaneous pool voices at the pool size.
            if (steal != null) steal.Stop();
            return steal;
        }

        private static AudioSource NewSource()
        {
            if (host == null)
            {
                host = new GameObject("AfareetSoundBank");
                UnityEngine.Object.DontDestroyOnLoad(host);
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
            public const string RaceCairoNight = "music/race_cairo_night";
            public const string RaceCorniche = "music/race_corniche";
            public const string RaceDowntown = "music/race_downtown";
            public const string RaceGiza = "music/race_giza";
            public const string RaceRingRoad = "music/race_ring_road";
            public const string AmbienceCityNight = "ambience/city_night";
            public const string AmbienceNile = "ambience/nile";
            public const string AmbienceDowntown = "ambience/downtown";
            public const string AmbienceDesertWind = "ambience/desert_wind";
            public const string AmbienceHighway = "ambience/highway";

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
                    case "nile_corniche": return RaceCorniche;
                    case "downtown": return RaceDowntown;
                    case "giza": return RaceGiza;
                    case "ring_road": return RaceRingRoad;
                    default: return RaceCairoNight;
                }
            }

            public static string AmbienceForStage(string stageId)
            {
                switch (stageId)
                {
                    case "nile_corniche": return AmbienceNile;
                    case "downtown": return AmbienceDowntown;
                    case "giza": return AmbienceDesertWind;
                    case "ring_road": return AmbienceHighway;
                    default: return AmbienceCityNight;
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
