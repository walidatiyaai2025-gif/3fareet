using System;
using System.Collections.Generic;
using System.Globalization;
using Afareet.Progression;
using UnityEngine;

namespace Afareet.CareerRuntime.Modes
{
    /// <summary>What recording one finished mode race produced, for UI/log.</summary>
    public sealed class ModeResultSummary
    {
        public string ModeKey;
        public string StageId;
        public int Position;
        public int BonusCoinsGranted;
        public int BonusSpiritGranted;
        public bool NewBest;
        public string CupId;
        public int CupRaceIndex = -1;
        public int CupPoints;
        public bool CupCompleted;
        public int DailyBonusCoins;
        public int DailyStreak;
    }

    /// <summary>
    /// Runtime owner of everything the modes/career layer adds: selected
    /// mode, garage upgrade levels, paint ownership/selection, per
    /// stage+mode bests, championship cup progress, daily-event streak.
    /// One additive PlayerPrefs key (afareet.modes.v1) following the
    /// StageCareerStore pattern: tolerant codec, an unreadable save is
    /// preserved (never overwritten), wallet moves go through
    /// PlayerProfileStore so coins/spirit have a single owner.
    /// </summary>
    public static class CareerModesStore
    {
        public const string ModesPlayerPrefsKey = "afareet.modes.v1";

        private static bool loaded;
        private static bool saveBlocked;

        private static string selectedModeKey = RaceModeCatalog.SprintKey;
        private static readonly Dictionary<UpgradeTrack, int> levels = new();
        private static string selectedPaintId = PaintCatalog.DefaultPaintId;
        private static readonly HashSet<string> ownedPaints =
            new() { PaintCatalog.DefaultPaintId };

        // Best result per "stageId:modeKey": finish seconds for timed
        // modes, drift score for drift (higher is better there).
        private static readonly Dictionary<string, float> bests = new();

        private static string cupId;
        private static int cupRaceIndex;
        private static int cupPoints;
        private static readonly HashSet<string> completedCups = new();
        private static int cupTrophies;

        private static string dailyClaimedDateKey = string.Empty;
        private static string lastRecordedClaimId;
        private static int dailyStreak;
        private static int totalModeWins;

        /// <summary>Cup whose next race is about to be / being played.
        /// In-memory only: quitting mid-cup keeps progress, the player
        /// resumes from the menu's Continue button.</summary>
        public static string ActiveCupId { get; private set; }

        /// <summary>True when the race about to start is today's daily.</summary>
        public static bool DailyRaceArmed { get; private set; }

        public static RaceModeDefinition SelectedMode
        {
            get { EnsureLoaded(); return RaceModeCatalog.FindOrDefault(selectedModeKey); }
        }

        public static PaintDefinition SelectedPaint
        {
            get { EnsureLoaded(); return PaintCatalog.FindOrDefault(selectedPaintId); }
        }

        public static int TotalModeWins { get { EnsureLoaded(); return totalModeWins; } }
        public static int CupTrophies { get { EnsureLoaded(); return cupTrophies; } }
        public static string CupInProgressId { get { EnsureLoaded(); return cupId; } }
        public static int CupRaceIndex { get { EnsureLoaded(); return cupRaceIndex; } }
        public static int CupPoints { get { EnsureLoaded(); return cupPoints; } }
        public static int DailyStreak { get { EnsureLoaded(); return dailyStreak; } }

        public static GarageEffects Effects
        {
            get
            {
                EnsureLoaded();
                return GarageEffects.FromLevels(
                    LevelOf(UpgradeTrack.Engine), LevelOf(UpgradeTrack.Tires),
                    LevelOf(UpgradeTrack.Nitro), LevelOf(UpgradeTrack.Visual));
            }
        }

        public static int LevelOf(UpgradeTrack track)
        {
            EnsureLoaded();
            return levels.TryGetValue(track, out var level) ? level : 0;
        }

        public static bool OwnsPaint(string paintId)
        {
            EnsureLoaded();
            return paintId != null && ownedPaints.Contains(paintId);
        }

        public static bool HasCompletedCup(string id)
        {
            EnsureLoaded();
            return id != null && completedCups.Contains(id);
        }

        public static float BestFor(string stageId, string modeKey)
        {
            EnsureLoaded();
            return bests.TryGetValue(BestKey(stageId, modeKey), out var best)
                ? best
                : -1f;
        }

        public static bool DailyClaimedToday(DateTime utcNow)
        {
            EnsureLoaded();
            return dailyClaimedDateKey == DailyEventRules.DateKey(utcNow);
        }

        /// <summary>Streak the NEXT daily completion will land on:
        /// stored streak only continues when yesterday was claimed.
        /// The menu preview must use this — promising stored+1 after
        /// a broken streak overstates the payout.</summary>
        public static int NextDailyStreak(DateTime utcNow)
        {
            EnsureLoaded();
            if (DailyClaimedToday(utcNow))
                return dailyStreak;
            return dailyClaimedDateKey ==
                   DailyEventRules.DateKey(utcNow.AddDays(-1))
                ? dailyStreak + 1
                : 1;
        }

        public static int DailyRewardPreviewCoins(DateTime utcNow) =>
            DailyEventRules.RewardCoinsForStreak(NextDailyStreak(utcNow));

        // ---- Selection / purchases --------------------------------------

        public static void SelectMode(string modeKey)
        {
            EnsureLoaded();
            var mode = RaceModeCatalog.Find(modeKey);
            if (mode == null)
                return;
            selectedModeKey = mode.Key;
            Save();
        }

        /// <summary>Buys the next level of a track. False (nothing spent)
        /// when maxed or unaffordable.</summary>
        public static bool TryBuyUpgrade(UpgradeTrack track)
        {
            EnsureLoaded();
            // Modes save unwritable: the wallet spend would persist
            // but the level would not — coins drained for nothing.
            if (saveBlocked)
                return false;
            var cost = GarageCatalog.NextLevelCost(track, LevelOf(track));
            if (cost < 0 || !PlayerProfileStore.TrySpendCoins(cost))
                return false;
            levels[track] = LevelOf(track) + 1;
            Save();
            Debug.Log(
                $"AFAREET_GARAGE_UPGRADE track={track} level={levels[track]} " +
                $"coins=-{cost} wallet={PlayerProfileStore.Profile.Coins} verified=false");
            return true;
        }

        /// <summary>Buys (if needed) and selects a paint. Selecting an
        /// owned paint is free. False when unaffordable.</summary>
        public static bool TryBuyOrSelectPaint(string paintId)
        {
            EnsureLoaded();
            var paint = PaintCatalog.Find(paintId);
            if (paint == null)
                return false;
            if (!ownedPaints.Contains(paint.Id))
            {
                if (saveBlocked)
                    return false;
                if (!PlayerProfileStore.TrySpendCoins(paint.PriceCoins))
                    return false;
                ownedPaints.Add(paint.Id);
                Debug.Log(
                    $"AFAREET_PAINT_BOUGHT paint={paint.Id} coins=-{paint.PriceCoins} " +
                    $"wallet={PlayerProfileStore.Profile.Coins} verified=false");
            }
            selectedPaintId = paint.Id;
            Save();
            return true;
        }

        // ---- Cup / daily arming ------------------------------------------

        /// <summary>Starts (or restarts) a cup and arms its first race.
        /// Returns the race to play, or null for an unknown cup.</summary>
        public static CupRace? StartCup(string id)
        {
            EnsureLoaded();
            var cup = ChampionshipCatalog.Find(id);
            if (cup == null)
                return null;
            cupId = cup.Id;
            cupRaceIndex = 0;
            cupPoints = 0;
            ActiveCupId = cup.Id;
            DailyRaceArmed = false;
            Save();
            return cup.Races[0];
        }

        /// <summary>Arms the next race of the cup in progress.</summary>
        public static CupRace? ContinueCup()
        {
            EnsureLoaded();
            var cup = ChampionshipCatalog.Find(cupId);
            if (cup == null || cupRaceIndex >= cup.Races.Count)
                return null;
            ActiveCupId = cup.Id;
            DailyRaceArmed = false;
            return cup.Races[cupRaceIndex];
        }

        public static void ArmDailyRace()
        {
            EnsureLoaded();
            DailyRaceArmed = true;
            ActiveCupId = null;
        }

        public static void ClearArmedContext()
        {
            ActiveCupId = null;
            DailyRaceArmed = false;
        }

        // ---- Result recording --------------------------------------------

        /// <summary>
        /// Records one finished race in the selected/armed context: best
        /// result, mode bonus coins/spirit (idempotent via claim id),
        /// cup points + advancement + completion payout, daily payout +
        /// streak. Base position rewards are settled separately by
        /// PlayerProfileStore.SettleRaceResults — this only adds on top.
        /// </summary>
        public static ModeResultSummary RecordResult(
            StageDefinition stage, RaceModeDefinition mode, int position,
            float finishSeconds, float driftScore, string settlementClaimId,
            DateTime utcNow)
        {
            EnsureLoaded();
            position = Math.Max(1, Math.Min(4, position));
            var summary = new ModeResultSummary
            {
                ModeKey = mode?.Key ?? RaceModeCatalog.SprintKey,
                StageId = stage?.Id ?? StageRegistry.Default.Id,
                Position = position
            };
            // Store-level idempotency: the same settlement recorded
            // twice must not advance a cup or count a win twice
            // (currency claims already dedupe in the profile ledger).
            var recordClaimId = SanitizeClaimId(settlementClaimId);
            if (!string.IsNullOrEmpty(settlementClaimId) &&
                recordClaimId == lastRecordedClaimId)
                return summary;
            lastRecordedClaimId = recordClaimId;
            if (position <= 1)
                totalModeWins++;

            // Best result (drift: higher score; others: lower time).
            var key = BestKey(summary.StageId, summary.ModeKey);
            var value = mode != null && mode.Id == RaceModeId.Drift
                ? driftScore
                : finishSeconds;
            if (value > 0f && !float.IsInfinity(value))
            {
                var previous = BestFor(summary.StageId, summary.ModeKey);
                var better = previous < 0f ||
                    (mode != null && mode.Id == RaceModeId.Drift
                        ? value > previous
                        : value < previous);
                if (better)
                {
                    bests[key] = value;
                    summary.NewBest = previous >= 0f;
                }
            }

            settlementClaimId = recordClaimId;
            var bonusCoins = ModeRaceRules.ModeBonusCoins(mode, stage, position);
            var bonusSpirit = ModeRaceRules.ModeBonusSpirit(mode, position);
            if ((bonusCoins > 0 || bonusSpirit > 0) &&
                PlayerProfileStore.TryGrantBonus(
                    "modebonus:" + settlementClaimId, bonusCoins, bonusSpirit))
            {
                summary.BonusCoinsGranted = bonusCoins;
                summary.BonusSpiritGranted = bonusSpirit;
            }

            RecordCupProgress(summary, position, settlementClaimId);
            RecordDailyProgress(summary, settlementClaimId, utcNow);

            ClearArmedContext();
            Save();
            return summary;
        }

        private static void RecordCupProgress(
            ModeResultSummary summary, int position, string settlementClaimId)
        {
            if (ActiveCupId == null || ActiveCupId != cupId)
                return;
            var cup = ChampionshipCatalog.Find(cupId);
            if (cup == null || cupRaceIndex >= cup.Races.Count)
                return;
            // Only count the race the cup actually sent the player to.
            var expected = cup.Races[cupRaceIndex];
            if (expected.StageId != summary.StageId ||
                expected.ModeKey != summary.ModeKey)
                return;

            summary.CupId = cup.Id;
            summary.CupRaceIndex = cupRaceIndex;
            cupPoints += ChampionshipCatalog.PointsForPosition(position);
            summary.CupPoints = cupPoints;
            cupRaceIndex++;

            if (cupRaceIndex < cup.Races.Count)
                return;

            summary.CupCompleted = true;
            completedCups.Add(cup.Id);
            cupTrophies++;
            var payoutCoins = cup.CompletionCoins;
            if (PlayerProfileStore.TryGrantBonus(
                    "cupdone:" + cup.Id + ":" + settlementClaimId,
                    payoutCoins, cup.CompletionSpirit))
            {
                summary.BonusCoinsGranted += payoutCoins;
                summary.BonusSpiritGranted += cup.CompletionSpirit;
            }
            cupId = null;
            cupRaceIndex = 0;
            cupPoints = 0;
        }

        private static void RecordDailyProgress(
            ModeResultSummary summary, string settlementClaimId, DateTime utcNow)
        {
            if (!DailyRaceArmed || DailyClaimedToday(utcNow))
                return;
            DailyEventRules.EventForDate(utcNow, out var stage, out var mode);
            if (stage.Id != summary.StageId || mode.Key != summary.ModeKey)
                return;

            var yesterday = DailyEventRules.DateKey(utcNow.AddDays(-1));
            dailyStreak = dailyClaimedDateKey == yesterday ? dailyStreak + 1 : 1;
            dailyClaimedDateKey = DailyEventRules.DateKey(utcNow);
            var coins = DailyEventRules.RewardCoinsForStreak(dailyStreak);
            if (PlayerProfileStore.TryGrantBonus(
                    "daily:" + dailyClaimedDateKey, coins,
                    DailyEventRules.RewardSpirit))
            {
                summary.DailyBonusCoins = coins;
                summary.BonusCoinsGranted += coins;
                summary.BonusSpiritGranted += DailyEventRules.RewardSpirit;
            }
            summary.DailyStreak = dailyStreak;
            _ = settlementClaimId;
        }

        /// <summary>Claim ids must match the profile ledger format
        /// (lowercase [a-z0-9:._-]); anything else is folded to '-'.</summary>
        private static string SanitizeClaimId(string claimId)
        {
            if (string.IsNullOrEmpty(claimId))
                return "race";
            var chars = claimId.ToLowerInvariant().ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                var c = chars[i];
                var ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ||
                         c == ':' || c == '.' || c == '_' || c == '-';
                if (!ok)
                    chars[i] = '-';
            }
            var result = new string(chars);
            return result.Length > 60 ? result.Substring(0, 60) : result;
        }

        private static string BestKey(string stageId, string modeKey) =>
            (stageId ?? "?") + ":" + (modeKey ?? "?");

        // ---- Persistence --------------------------------------------------

        public static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            try
            {
                var loadedModes = SaveGuard.Load(ModesPlayerPrefsKey);
                if (loadedModes.RecoveredFromCorruption &&
                    !loadedModes.HasPayload)
                    throw new FormatException("Modes save unrecoverable.");
                Decode(loadedModes.Payload ?? string.Empty);
            }
            catch (Exception exception)
            {
                saveBlocked = true;
                Debug.LogWarning(
                    $"AFAREET_MODES_LOAD_BLOCKED reason={exception.GetType().Name} " +
                    "session=defaults save=preserved verified=false");
            }
        }

        public static void Save()
        {
            EnsureLoaded();
            if (!saveBlocked)
                SaveGuard.Store(ModesPlayerPrefsKey, Encode());
            PlayerPrefs.Save();
        }

        // Compact tolerant format:
        // v1;mode=sprint;eng=1;tir=0;nit=2;vis=0;paint=id;owned=a,b;
        // bests=stage:mode:value,...;cup=id:index:points;cupdone=a,b;
        // trophies=n;daily=yyyyMMdd:streak;wins=n
        private static string Encode()
        {
            var owned = new List<string>(ownedPaints);
            var bestParts = new List<string>();
            foreach (var pair in bests)
                bestParts.Add(pair.Key + ":" +
                    pair.Value.ToString("F2", CultureInfo.InvariantCulture));
            var done = new List<string>(completedCups);
            return string.Join(";", new[]
            {
                "v1",
                "mode=" + selectedModeKey,
                "eng=" + LevelOf(UpgradeTrack.Engine),
                "tir=" + LevelOf(UpgradeTrack.Tires),
                "nit=" + LevelOf(UpgradeTrack.Nitro),
                "vis=" + LevelOf(UpgradeTrack.Visual),
                "paint=" + selectedPaintId,
                "owned=" + string.Join(",", owned),
                "bests=" + string.Join(",", bestParts),
                "cup=" + (cupId ?? string.Empty) + ":" + cupRaceIndex + ":" + cupPoints,
                "cupdone=" + string.Join(",", done),
                "trophies=" + cupTrophies,
                "daily=" + dailyClaimedDateKey + ":" + dailyStreak,
                "wins=" + totalModeWins
            });
        }

        private static void Decode(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded))
                return;
            foreach (var part in encoded.Split(';'))
            {
                var eq = part.IndexOf('=');
                if (eq <= 0)
                    continue;
                var name = part.Substring(0, eq);
                var value = part.Substring(eq + 1);
                switch (name)
                {
                    case "mode":
                        if (RaceModeCatalog.Find(value) != null)
                            selectedModeKey = value;
                        break;
                    case "eng": levels[UpgradeTrack.Engine] = ParseLevel(value); break;
                    case "tir": levels[UpgradeTrack.Tires] = ParseLevel(value); break;
                    case "nit": levels[UpgradeTrack.Nitro] = ParseLevel(value); break;
                    case "vis": levels[UpgradeTrack.Visual] = ParseLevel(value); break;
                    case "paint":
                        if (PaintCatalog.Find(value) != null)
                            selectedPaintId = value;
                        break;
                    case "owned":
                        foreach (var id in value.Split(','))
                            if (PaintCatalog.Find(id) != null)
                                ownedPaints.Add(id);
                        break;
                    case "bests":
                        foreach (var entry in value.Split(','))
                        {
                            var bits = entry.Split(':');
                            if (bits.Length == 3 &&
                                float.TryParse(bits[2], NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out var best) &&
                                best > 0f && !float.IsInfinity(best) &&
                                StageRegistry.Find(bits[0]) != null &&
                                RaceModeCatalog.Find(bits[1]) != null)
                                bests[bits[0] + ":" + bits[1]] = best;
                        }
                        break;
                    case "cup":
                        var cupBits = value.Split(':');
                        var cupDef = cupBits.Length == 3
                            ? ChampionshipCatalog.Find(cupBits[0])
                            : null;
                        if (cupDef != null &&
                            int.TryParse(cupBits[1], out var index) &&
                            int.TryParse(cupBits[2], out var points) &&
                            index >= 0 && index < cupDef.Races.Count)
                        {
                            cupId = cupBits[0];
                            cupRaceIndex = index;
                            cupPoints = Math.Max(0, points);
                        }
                        // Out-of-range index: drop the cup instead of
                        // soft-locking Continue on "race 4/3" forever.
                        break;
                    case "cupdone":
                        foreach (var id in value.Split(','))
                            if (ChampionshipCatalog.Find(id) != null)
                                completedCups.Add(id);
                        break;
                    case "trophies":
                        if (int.TryParse(value, out var trophies))
                            cupTrophies = Math.Max(0, trophies);
                        break;
                    case "daily":
                        var dailyBits = value.Split(':');
                        if (dailyBits.Length == 2 &&
                            dailyBits[0].Length == 8 &&
                            int.TryParse(dailyBits[1], out var streak))
                        {
                            dailyClaimedDateKey = dailyBits[0];
                            dailyStreak = Math.Max(0, streak);
                        }
                        break;
                    case "wins":
                        if (int.TryParse(value, out var wins))
                            totalModeWins = Math.Max(0, wins);
                        break;
                }
            }
            if (!ownedPaints.Contains(selectedPaintId))
                selectedPaintId = PaintCatalog.DefaultPaintId;
        }

        private static int ParseLevel(string value) =>
            int.TryParse(value, out var level)
                ? GarageEffects.ClampLevel(level)
                : 0;
    }
}
