using System.Collections.Generic;
using Afareet.UI.Content;
using NUnit.Framework;

namespace Afareet.Tests.UI
{
    /// <summary>
    /// Pure-logic tests for the content slice: tutorial state machine,
    /// achievement evaluation/codec, leaderboard ordering/codec, control
    /// sensitivity, and AR/EN localization parity. No scene, no prefs
    /// (stores are thin PlayerPrefs wrappers over these policies).
    /// </summary>
    public sealed class ContentSliceTests
    {
        // ---- Localization -------------------------------------------------

        [Test]
        public void LocalizationKeysMatchArabicEnglish()
        {
            Assert.IsTrue(
                ContentLocalization.ValidateParity(out var failure), failure);
            Assert.AreEqual(
                ContentLocalization.EnglishKeys.Count,
                ContentLocalization.ArabicKeys.Count);
            foreach (var key in ContentLocalization.EnglishKeys)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(
                    ContentLocalization.Text(key, arabic: false)), key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(
                    ContentLocalization.Text(key, arabic: true)), key);
            }
        }

        [Test]
        public void EveryAchievementHasLocalizedNameAndDescription()
        {
            foreach (var definition in AchievementCatalog.All)
            {
                Assert.AreNotEqual(definition.NameKey,
                    ContentLocalization.Text(definition.NameKey, false));
                Assert.AreNotEqual(definition.NameKey,
                    ContentLocalization.Text(definition.NameKey, true));
                Assert.AreNotEqual(definition.DescriptionKey,
                    ContentLocalization.Text(definition.DescriptionKey, false));
                Assert.AreNotEqual(definition.DescriptionKey,
                    ContentLocalization.Text(definition.DescriptionKey, true));
            }
        }

        // ---- Tutorial -----------------------------------------------------

        [Test]
        public void TutorialAdvancesInOrderOnSignals()
        {
            var tutorial = new TutorialPolicy();
            Assert.AreEqual(TutorialStep.Steer, tutorial.Step);
            tutorial.Tick(new TutorialSignals { Steered = true }, 0.1f);
            Assert.AreEqual(TutorialStep.Nitro, tutorial.Step);
            // Wrong signal does not advance the current step.
            tutorial.Tick(new TutorialSignals { Drifted = true }, 0.1f);
            Assert.AreEqual(TutorialStep.Nitro, tutorial.Step);
            tutorial.Tick(new TutorialSignals { NitroUsed = true }, 0.1f);
            Assert.AreEqual(TutorialStep.Drift, tutorial.Step);
            tutorial.Tick(new TutorialSignals { Drifted = true }, 0.1f);
            Assert.AreEqual(TutorialStep.Checkpoint, tutorial.Step);
            tutorial.Tick(new TutorialSignals { CheckpointPassed = true }, 0.1f);
            Assert.AreEqual(TutorialStep.Done, tutorial.Step);
            Assert.IsFalse(tutorial.IsFinished);
            tutorial.Tick(default, TutorialPolicy.DoneHoldSeconds);
            Assert.IsTrue(tutorial.IsFinished);
        }

        [Test]
        public void TutorialStepTimesOutSoPlayerIsNeverStuck()
        {
            var tutorial = new TutorialPolicy();
            tutorial.Tick(default, TutorialPolicy.StepTimeoutSeconds);
            Assert.AreEqual(TutorialStep.Nitro, tutorial.Step);
        }

        [Test]
        public void TutorialSkipFinishesImmediately()
        {
            var tutorial = new TutorialPolicy();
            tutorial.Skip();
            Assert.IsTrue(tutorial.Skipped);
            Assert.IsTrue(tutorial.IsFinished);
        }

        // ---- Achievements -------------------------------------------------

        [Test]
        public void FirstWinUnlocksFirstRaceAndFirstWinOnce()
        {
            var stats = AchievementCatalog.Apply(default, new RaceOutcome
            {
                Position = 1,
                CleanRace = true,
                StageIndex = 0
            });
            var unlocked = new HashSet<string>();
            var newly = AchievementCatalog.EvaluateNewlyUnlocked(stats, unlocked);
            CollectionAssert.Contains(newly, "first_race");
            CollectionAssert.Contains(newly, "first_win");
            CollectionAssert.Contains(newly, "clean_race");
            foreach (var id in newly)
                unlocked.Add(id);
            // Idempotent: same stats never re-report.
            Assert.IsEmpty(
                AchievementCatalog.EvaluateNewlyUnlocked(stats, unlocked));
        }

        [Test]
        public void AchievementStatsAccumulateAndClampNegatives()
        {
            var stats = default(AchievementStats);
            for (var i = 0; i < 5; i++)
            {
                stats = AchievementCatalog.Apply(stats, new RaceOutcome
                {
                    Position = 2,
                    NearMisses = 5,
                    NitroUses = 10,
                    DriftSeconds = 24f,
                    DriftScore = 16000f,
                    StageIndex = i,
                    CupsCompletedTotal = 3
                });
            }
            Assert.AreEqual(5, stats.RacesFinished);
            Assert.AreEqual(5, stats.Podiums);
            Assert.AreEqual(0, stats.Wins);
            Assert.AreEqual(5, stats.StagesFinished);
            var newly = AchievementCatalog.EvaluateNewlyUnlocked(
                stats, new HashSet<string>());
            CollectionAssert.Contains(newly, "drift_master");
            CollectionAssert.Contains(newly, "drift_score");
            CollectionAssert.Contains(newly, "stage_all");
            CollectionAssert.Contains(newly, "cups_all");
            CollectionAssert.Contains(newly, "nitro_50");
            CollectionAssert.DoesNotContain(newly, "first_win");

            var clamped = AchievementCatalog.Apply(default, new RaceOutcome
            {
                Position = 4,
                NearMisses = -3,
                NitroUses = -1,
                DriftSeconds = -5f,
                StageIndex = 99
            });
            Assert.AreEqual(0, clamped.NearMisses);
            Assert.AreEqual(0, clamped.NitroUses);
            Assert.AreEqual(0f, clamped.DriftSeconds);
            Assert.AreEqual(0, clamped.StagesFinished);
        }

        [Test]
        public void AchievementCodecRoundTripsAndRejectsCorruption()
        {
            var stats = new AchievementStats
            {
                RacesFinished = 7,
                Wins = 2,
                Podiums = 4,
                CleanRaces = 1,
                NearMisses = 30,
                NitroUses = 55,
                DriftSeconds = 61.5f,
                BestDriftScore = 9000f,
                CupsCompleted = 1,
                StagesFinishedMask = 0b10101
            };
            var encoded = AchievementCodec.Encode(
                stats, new[] { "first_race", "first_win" });
            Assert.IsTrue(AchievementCodec.TryDecode(
                encoded, out var decoded, out var ids));
            Assert.AreEqual(7, decoded.RacesFinished);
            Assert.AreEqual(2, decoded.Wins);
            Assert.AreEqual(61.5f, decoded.DriftSeconds, 0.01f);
            Assert.AreEqual(3, decoded.StagesFinished);
            CollectionAssert.Contains(ids, "first_win");

            Assert.IsFalse(AchievementCodec.TryDecode(
                "garbage", out _, out _));
            Assert.IsFalse(AchievementCodec.TryDecode(
                null, out _, out _));
            // Unknown ids in a valid payload are dropped, not kept.
            var withUnknown = AchievementCodec.Encode(
                stats, new[] { "not_a_real_achievement" });
            Assert.IsTrue(AchievementCodec.TryDecode(
                withUnknown, out _, out var filtered));
            Assert.IsEmpty(filtered);
        }

        // ---- Leaderboards -------------------------------------------------

        [Test]
        public void TimeBoardRanksFastestFirstAndCapsAtTen()
        {
            var board = new List<LeaderboardEntry>();
            for (var i = 0; i < 12; i++)
            {
                LeaderboardPolicy.Insert(board, new LeaderboardEntry
                {
                    Name = "P" + i,
                    Value = 100f - i,
                    UnixSeconds = i
                }, higherIsBetter: false);
            }
            Assert.AreEqual(LeaderboardPolicy.MaxEntries, board.Count);
            Assert.AreEqual(89f, board[0].Value);
            var rank = LeaderboardPolicy.Insert(board, new LeaderboardEntry
            {
                Name = "SLOW",
                Value = 500f,
                UnixSeconds = 99
            }, higherIsBetter: false);
            Assert.AreEqual(-1, rank);
        }

        [Test]
        public void DriftBoardRanksHighestScoreFirst()
        {
            var board = new List<LeaderboardEntry>();
            LeaderboardPolicy.Insert(board, new LeaderboardEntry
            {
                Name = "A", Value = 5000f, UnixSeconds = 1
            }, higherIsBetter: true);
            var rank = LeaderboardPolicy.Insert(board, new LeaderboardEntry
            {
                Name = "B", Value = 9000f, UnixSeconds = 2
            }, higherIsBetter: true);
            Assert.AreEqual(1, rank);
            Assert.AreEqual("B", board[0].Name);
            Assert.IsTrue(LeaderboardPolicy.HigherIsBetter("drift"));
            Assert.IsFalse(LeaderboardPolicy.HigherIsBetter("sprint"));
        }

        [Test]
        public void LeaderboardRejectsInvalidValuesAndSanitizesNames()
        {
            var board = new List<LeaderboardEntry>();
            Assert.AreEqual(-1, LeaderboardPolicy.Insert(board,
                new LeaderboardEntry { Name = "X", Value = 0f }, false));
            Assert.AreEqual(-1, LeaderboardPolicy.Insert(board,
                new LeaderboardEntry { Name = "X", Value = float.NaN }, false));
            Assert.AreEqual(LeaderboardPolicy.DefaultName,
                LeaderboardPolicy.SanitizeName("  |;, "));
            Assert.AreEqual("AB", LeaderboardPolicy.SanitizeName(" A|B; "));
            Assert.LessOrEqual(
                LeaderboardPolicy.SanitizeName(new string('A', 40)).Length,
                LeaderboardPolicy.MaxNameLength);
        }

        [Test]
        public void LeaderboardCodecRoundTripsSorted()
        {
            var board = new List<LeaderboardEntry>
            {
                new() { Name = "SARA", Value = 95.5f, UnixSeconds = 10 },
                new() { Name = "OMAR", Value = 88.25f, UnixSeconds = 20 }
            };
            var decoded = LeaderboardPolicy.Decode(
                LeaderboardPolicy.Encode(board), higherIsBetter: false);
            Assert.AreEqual(2, decoded.Count);
            Assert.AreEqual("OMAR", decoded[0].Name);
            Assert.AreEqual(88.25f, decoded[0].Value, 0.01f);
            Assert.IsEmpty(LeaderboardPolicy.Decode("junk", false));
            Assert.IsEmpty(LeaderboardPolicy.Decode(null, false));
        }

        [Test]
        public void PersonalBestDetectionRespectsDirection()
        {
            var times = new List<LeaderboardEntry>
            {
                new() { Name = "A", Value = 90f, UnixSeconds = 1 }
            };
            Assert.IsTrue(LeaderboardPolicy.IsPersonalBest(times, 89f, false));
            Assert.IsFalse(LeaderboardPolicy.IsPersonalBest(times, 91f, false));
            Assert.IsTrue(LeaderboardPolicy.IsPersonalBest(times, 91f, true));
            Assert.IsTrue(LeaderboardPolicy.IsPersonalBest(
                new List<LeaderboardEntry>(), 90f, false));
        }

        // ---- Controls -----------------------------------------------------

        [Test]
        public void SensitivityClampsAndNeverExceedsFullLock()
        {
            Assert.AreEqual(0.5f, ControlSettings.ClampSensitivity(0.1f, 1f));
            Assert.AreEqual(1.5f, ControlSettings.ClampSensitivity(9f, 1f));
            Assert.AreEqual(1f, ControlSettings.ClampSensitivity(float.NaN, 1f));
            Assert.AreEqual(1f, ControlSettings.ApplySensitivity(0.92f, 1.5f));
            Assert.AreEqual(-0.46f,
                ControlSettings.ApplySensitivity(-0.92f, 0.5f), 0.001f);
            Assert.AreEqual(0f, ControlSettings.ApplySensitivity(float.NaN, 1f));
        }
    }
}
