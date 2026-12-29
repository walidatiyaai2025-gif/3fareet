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
    /// Merge note: callers may migrate event-by-event via Play(id);
    /// no existing call sites were changed by the audio slice.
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
            src.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * GainFor(id));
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
            src.volume = Mathf.Clamp01(volumeScale) * GainFor(id);
            if (!src.isPlaying) src.Play();
            return true;
        }

        public static void SetLoopVolume(string id, float volumeScale)
        {
            AudioSource src;
            if (Loops.TryGetValue(id, out src) && src != null)
                src.volume = Mathf.Clamp01(volumeScale) * GainFor(id);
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
            public const string CrowdCheer = "ambience/crowd_cheer";
            public const string CarHorn = "ambience/car_horn";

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
                    case "sand": return "driving/surface_sand";
                    case "gravel": return "driving/surface_gravel";
                    case "wet": return "driving/surface_wet";
                    default: return null;
                }
            }
        }
    }
}
