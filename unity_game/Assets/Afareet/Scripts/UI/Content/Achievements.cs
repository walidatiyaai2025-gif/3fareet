using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Afareet.UI.Content
{
    /// <summary>
    /// Lifetime counters achievements evaluate against. Pure data so the
    /// engine and its EditMode tests need no Unity scene; the store owns
    /// PlayerPrefs persistence (one versioned codec string).
    /// </summary>
    public struct AchievementStats
    {
        public int RacesFinished;
        public int Wins;
        public int Podiums;
        public int CleanRaces;
        public int NearMisses;
        public int NitroUses;
        public float DriftSeconds;
        public float BestDriftScore;
        public int CupsCompleted;
        /// <summary>Bitmask over StageRegistry.All order (5 stages).</summary>
        public int StagesFinishedMask;

        public int StagesFinished
        {
            get
            {
                var count = 0;
                for (var i = 0; i < 16; i++)
                    if ((StagesFinishedMask & (1 << i)) != 0)
                        count++;
                return count;
            }
        }
    }

    /// <summary>One finished race, as reported by RaceContentTracker.</summary>
    public struct RaceOutcome
    {
        public int Position;          // 1 = win
        public bool CleanRace;        // no hard impacts detected
        public int NearMisses;
        public int NitroUses;
        public float DriftSeconds;
        public float DriftScore;
        public int StageIndex;        // StageRegistry index, -1 unknown
        public int CupsCompletedTotal; // read from CareerModesStore after settle
    }

    public sealed class AchievementDefinition
    {
        public string Id { get; }
        public string NameKey => "ach_" + Id;
        public string DescriptionKey => "ach_" + Id + "_desc";
        public Func<AchievementStats, float> Progress { get; }
        public float Target { get; }

        public AchievementDefinition(
            string id, float target, Func<AchievementStats, float> progress)
        {
            Id = id;
            Target = target;
            Progress = progress;
        }

        public bool IsUnlockedBy(AchievementStats stats) => Progress(stats) >= Target;
    }

    /// <summary>
    /// Local achievement catalog + evaluation. Original names/descriptions
    /// only. Evaluation is idempotent: an id already in the unlocked set
    /// is never reported again, so re-settling a race cannot re-toast.
    /// </summary>
    public static class AchievementCatalog
    {
        public const int StageCount = 5;
        public const int CupCount = 3;

        public static readonly IReadOnlyList<AchievementDefinition> All = new[]
        {
            new AchievementDefinition("first_race", 1, s => s.RacesFinished),
            new AchievementDefinition("first_win", 1, s => s.Wins),
            new AchievementDefinition("podium_10", 10, s => s.Podiums),
            new AchievementDefinition("wins_10", 10, s => s.Wins),
            new AchievementDefinition("drift_master", 120f, s => s.DriftSeconds),
            new AchievementDefinition("drift_score", 15000f, s => s.BestDriftScore),
            new AchievementDefinition("clean_race", 1, s => s.CleanRaces),
            new AchievementDefinition("near_miss_25", 25, s => s.NearMisses),
            new AchievementDefinition("near_miss_100", 100, s => s.NearMisses),
            new AchievementDefinition("stage_all", StageCount, s => s.StagesFinished),
            new AchievementDefinition("cup_first", 1, s => s.CupsCompleted),
            new AchievementDefinition("cups_all", CupCount, s => s.CupsCompleted),
            new AchievementDefinition("nitro_50", 50, s => s.NitroUses),
            new AchievementDefinition("races_25", 25, s => s.RacesFinished)
        };

        public static AchievementDefinition Find(string id)
        {
            for (var i = 0; i < All.Count; i++)
                if (string.Equals(All[i].Id, id, StringComparison.Ordinal))
                    return All[i];
            return null;
        }

        /// <summary>Fold one race outcome into lifetime stats (pure).</summary>
        public static AchievementStats Apply(
            AchievementStats stats, RaceOutcome outcome)
        {
            stats.RacesFinished++;
            if (outcome.Position == 1)
                stats.Wins++;
            if (outcome.Position >= 1 && outcome.Position <= 3)
                stats.Podiums++;
            if (outcome.CleanRace)
                stats.CleanRaces++;
            stats.NearMisses += Math.Max(0, outcome.NearMisses);
            stats.NitroUses += Math.Max(0, outcome.NitroUses);
            stats.DriftSeconds += Mathf.Max(0f, outcome.DriftSeconds);
            stats.BestDriftScore = Mathf.Max(
                stats.BestDriftScore, Mathf.Max(0f, outcome.DriftScore));
            if (outcome.StageIndex >= 0 && outcome.StageIndex < 16)
                stats.StagesFinishedMask |= 1 << outcome.StageIndex;
            // Cups are owned by CareerModesStore; take its total as truth
            // (never decrease, so a store reset cannot un-earn progress).
            stats.CupsCompleted = Math.Max(
                stats.CupsCompleted, Math.Max(0, outcome.CupsCompletedTotal));
            return stats;
        }

        /// <summary>Ids newly satisfied by stats and not already unlocked.</summary>
        public static List<string> EvaluateNewlyUnlocked(
            AchievementStats stats, ICollection<string> alreadyUnlocked)
        {
            var newly = new List<string>();
            for (var i = 0; i < All.Count; i++)
            {
                var definition = All[i];
                if (alreadyUnlocked != null && alreadyUnlocked.Contains(definition.Id))
                    continue;
                if (definition.IsUnlockedBy(stats))
                    newly.Add(definition.Id);
            }
            return newly;
        }
    }

    /// <summary>
    /// Versioned codec: stats and unlocked ids in one PlayerPrefs string.
    /// Unknown/corrupt input decodes to empty state rather than throwing,
    /// matching the other stores' fail-soft behaviour.
    /// </summary>
    public static class AchievementCodec
    {
        public const string Version = "v1";

        public static string Encode(
            AchievementStats s, IEnumerable<string> unlockedIds)
        {
            var inv = CultureInfo.InvariantCulture;
            var ids = unlockedIds == null
                ? string.Empty
                : string.Join(",", unlockedIds);
            return string.Join("|", new[]
            {
                Version,
                s.RacesFinished.ToString(inv),
                s.Wins.ToString(inv),
                s.Podiums.ToString(inv),
                s.CleanRaces.ToString(inv),
                s.NearMisses.ToString(inv),
                s.NitroUses.ToString(inv),
                s.DriftSeconds.ToString("F1", inv),
                s.BestDriftScore.ToString("F0", inv),
                s.CupsCompleted.ToString(inv),
                s.StagesFinishedMask.ToString(inv),
                ids
            });
        }

        public static bool TryDecode(
            string encoded,
            out AchievementStats stats,
            out HashSet<string> unlockedIds)
        {
            stats = default;
            unlockedIds = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(encoded))
                return false;
            var parts = encoded.Split('|');
            if (parts.Length != 12 || parts[0] != Version)
                return false;
            var inv = CultureInfo.InvariantCulture;
            if (!int.TryParse(parts[1], NumberStyles.Integer, inv, out stats.RacesFinished) ||
                !int.TryParse(parts[2], NumberStyles.Integer, inv, out stats.Wins) ||
                !int.TryParse(parts[3], NumberStyles.Integer, inv, out stats.Podiums) ||
                !int.TryParse(parts[4], NumberStyles.Integer, inv, out stats.CleanRaces) ||
                !int.TryParse(parts[5], NumberStyles.Integer, inv, out stats.NearMisses) ||
                !int.TryParse(parts[6], NumberStyles.Integer, inv, out stats.NitroUses) ||
                !float.TryParse(parts[7], NumberStyles.Float, inv, out stats.DriftSeconds) ||
                !float.TryParse(parts[8], NumberStyles.Float, inv, out stats.BestDriftScore) ||
                !int.TryParse(parts[9], NumberStyles.Integer, inv, out stats.CupsCompleted) ||
                !int.TryParse(parts[10], NumberStyles.Integer, inv, out stats.StagesFinishedMask))
            {
                stats = default;
                return false;
            }
            if (!string.IsNullOrEmpty(parts[11]))
            {
                foreach (var id in parts[11].Split(','))
                    if (AchievementCatalog.Find(id) != null)
                        unlockedIds.Add(id);
            }
            return true;
        }
    }

    /// <summary>
    /// Persisted achievement state + toast queue. RaceContentTracker calls
    /// RecordRace once per finished race; AchievementToastOverlay drains
    /// the queue. Everything is local (PlayerPrefs) — no account, no
    /// network, nothing leaves the device.
    /// </summary>
    public static class AchievementStore
    {
        public const string PlayerPrefsKey = "afareet.achievements.v1";

        private static bool loaded;
        private static AchievementStats stats;
        private static readonly HashSet<string> unlocked =
            new(StringComparer.Ordinal);
        private static readonly Queue<string> toastQueue = new();

        public static AchievementStats Stats { get { EnsureLoaded(); return stats; } }
        public static int UnlockedCount { get { EnsureLoaded(); return unlocked.Count; } }

        public static bool IsUnlocked(string id)
        {
            EnsureLoaded();
            return id != null && unlocked.Contains(id);
        }

        /// <summary>Record a finished race; returns newly unlocked ids
        /// (also queued as toasts).</summary>
        public static List<string> RecordRace(RaceOutcome outcome)
        {
            EnsureLoaded();
            stats = AchievementCatalog.Apply(stats, outcome);
            var newly = AchievementCatalog.EvaluateNewlyUnlocked(stats, unlocked);
            foreach (var id in newly)
            {
                unlocked.Add(id);
                toastQueue.Enqueue(id);
            }
            Save();
            return newly;
        }

        public static bool TryDequeueToast(out string achievementId)
        {
            if (toastQueue.Count == 0)
            {
                achievementId = null;
                return false;
            }
            achievementId = toastQueue.Dequeue();
            return true;
        }

        public static void Reload()
        {
            loaded = false;
            EnsureLoaded();
        }

        private static void Save()
        {
            PlayerPrefs.SetString(
                PlayerPrefsKey, AchievementCodec.Encode(stats, unlocked));
            PlayerPrefs.Save();
        }

        private static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            unlocked.Clear();
            if (AchievementCodec.TryDecode(
                    PlayerPrefs.GetString(PlayerPrefsKey, string.Empty),
                    out var decoded, out var ids))
            {
                stats = decoded;
                foreach (var id in ids)
                    unlocked.Add(id);
            }
            else
            {
                stats = default;
            }
        }
    }
}
