using System;
using System.Collections;
using System.Collections.Generic;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.Race;
using Afareet.UI.Menu;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;
using AudioSettings = Afareet.Vehicle.AudioSettings;

namespace Afareet.UI.Content
{
    /// <summary>
    /// Per-race content glue, configured once by AfareetBootstrap when a
    /// stage is built (merge point: one Configure call + teardown).
    /// Responsibilities:
    ///  - first-race tutorial prompts (steer/nitro/drift/checkpoint),
    ///    skippable, Arabic/English, first run or Settings replay only;
    ///  - lifetime stat collection for achievements (drift time, nitro
    ///    uses, near misses, hard impacts for the clean-race award);
    ///  - on results: record achievements + local leaderboard entry once,
    ///    after bootstrap settlement so position/cups are final.
    /// It never touches camera or HUD layout (polish worker's scope);
    /// its only visuals are the tutorial prompt card and toasts.
    /// </summary>
    public sealed class RaceContentTracker : MonoBehaviour
    {
        private ArcadeCarController player;
        private RaceDirector race;
        private ModeRaceController modeController;
        private readonly List<ArcadeCarController> rivals = new();
        private string stageId = string.Empty;
        private string modeKey = RaceModeCatalog.SprintKey;

        private TutorialPolicy tutorial;
        private bool tutorialActive;
        private RectTransform tutorialPanel;
        private Text tutorialTitle;
        private Text tutorialBody;
        private RectTransform skipButtonRect;

        private int nearMisses;
        private int nitroUses;
        private float driftSeconds;
        private int hardImpacts;
        private bool wasNitroActive;
        private float previousSpeedKph;
        private float impactCooldownUntil;
        private float nearMissCooldownUntil;
        private bool hasGuidanceTarget;
        private Vector3 lastGuidanceTarget;
        private bool checkpointPassed;
        private bool settled;
        private bool settlePending;

        public void Configure(
            ArcadeCarController playerCar,
            RaceDirector director,
            ModeRaceController modes,
            IReadOnlyList<ArcadeCarController> rivalCars,
            string stage,
            string mode)
        {
            Unsubscribe();
            player = playerCar;
            race = director;
            modeController = modes;
            rivals.Clear();
            if (rivalCars != null)
                rivals.AddRange(rivalCars);
            stageId = stage ?? string.Empty;
            modeKey = string.IsNullOrEmpty(mode) ? RaceModeCatalog.SprintKey : mode;
            ResetRaceStats();
            tutorial = new TutorialPolicy();
            tutorialActive = TutorialStore.ShouldShowInNextRace;
            if (race != null)
                race.ResultsReady += OnResultsReady;
            EnsureTutorialUi();
            RefreshTutorialUi();
        }

        public void Teardown()
        {
            Unsubscribe();
            player = null;
            race = null;
            modeController = null;
            rivals.Clear();
            tutorialActive = false;
            if (tutorialPanel != null)
                tutorialPanel.gameObject.SetActive(false);
        }

        private void Unsubscribe()
        {
            if (race != null)
                race.ResultsReady -= OnResultsReady;
        }

        private void OnDestroy() => Unsubscribe();

        private void ResetRaceStats()
        {
            nearMisses = 0;
            nitroUses = 0;
            driftSeconds = 0f;
            hardImpacts = 0;
            wasNitroActive = false;
            previousSpeedKph = 0f;
            impactCooldownUntil = 0f;
            nearMissCooldownUntil = 0f;
            hasGuidanceTarget = false;
            checkpointPassed = false;
            settled = false;
            settlePending = false;
        }

        private void Update()
        {
            if (player == null || race == null)
                return;

            // A restarted race must be able to settle again.
            if (settled && !settlePending &&
                race.Phase != RaceRoundPhase.Results)
            {
                ResetRaceStats();
                if (tutorialActive)
                    tutorial = new TutorialPolicy();
            }

            HandleSkipTap();

            if (!race.IsStarted || race.IsPaused ||
                race.Phase == RaceRoundPhase.Results)
            {
                RefreshTutorialUi();
                return;
            }

            CollectStats();
            TickTutorial();
            RefreshTutorialUi();
        }

        private void CollectStats()
        {
            var dt = Time.deltaTime;
            if (player.IsDrifting)
                driftSeconds += dt;
            if (player.NitroActive && !wasNitroActive)
                nitroUses++;
            wasNitroActive = player.NitroActive;

            // Hard-impact heuristic: a sudden speed collapse while not
            // braking. No collision callback reaches this layer, so this
            // is deliberately conservative (big drop, cooldown) and only
            // gates the clean-race achievement — never rewards/punishes.
            var speed = player.SpeedKph;
            if (previousSpeedKph > 45f && speed < previousSpeedKph - 30f &&
                !player.CurrentBrakeInput &&
                Time.unscaledTime >= impactCooldownUntil)
            {
                hardImpacts++;
                impactCooldownUntil = Time.unscaledTime + 1f;
            }
            previousSpeedKph = speed;

            if (Time.unscaledTime >= nearMissCooldownUntil)
                ScanNearMiss();

            if (race.TryGetPlayerGuidanceTarget(out var target))
            {
                if (hasGuidanceTarget &&
                    Vector3.Distance(target, lastGuidanceTarget) > 5f)
                    checkpointPassed = true;
                lastGuidanceTarget = target;
                hasGuidanceTarget = true;
            }
        }

        private void ScanNearMiss()
        {
            for (var i = 0; i < rivals.Count; i++)
            {
                var rival = rivals[i];
                if (rival == null)
                    continue;
                var local = player.transform.InverseTransformPoint(
                    rival.transform.position);
                var relativeKph = player.SpeedKph - rival.SpeedKph;
                if (!PostFxPolicy.IsNearMiss(
                        local.x, local.z, relativeKph, player.SpeedKph))
                    continue;
                nearMisses++;
                nearMissCooldownUntil = Time.unscaledTime + 1.6f;
                return;
            }
        }

        private void TickTutorial()
        {
            if (!tutorialActive || tutorial == null)
                return;
            var signals = new TutorialSignals
            {
                Steered = Mathf.Abs(player.CurrentSteerInput) > 0.35f,
                NitroUsed = nitroUses > 0 || player.NitroActive,
                Drifted = driftSeconds > 0.4f,
                CheckpointPassed = checkpointPassed
            };
            tutorial.Tick(signals, Time.deltaTime);
            if (tutorial.IsFinished)
            {
                tutorialActive = false;
                TutorialStore.MarkCompleted();
            }
        }

        private void OnResultsReady(float finishTime)
        {
            if (settled || settlePending)
                return;
            settlePending = true;
            StartCoroutine(SettleAfterBootstrap(finishTime));
        }

        private IEnumerator SettleAfterBootstrap(float finishTime)
        {
            // Bootstrap settles rewards/cups in its own ResultsReady
            // handler; subscription order is not guaranteed, so wait a
            // beat of real time and then read the final summary.
            yield return new WaitForSecondsRealtime(0.6f);
            settlePending = false;
            if (race == null || race.Phase != RaceRoundPhase.Results)
                yield break;
            settled = true;

            if (tutorialActive)
            {
                // First race finished: the guide never nags again.
                tutorialActive = false;
                TutorialStore.MarkCompleted();
                RefreshTutorialUi();
            }

            var position = race.HasResultsSummary
                ? race.ResultsPosition
                : race.Position;
            var driftScore = modeController != null
                ? modeController.DriftScore
                : 0f;
            var cups = 0;
            foreach (var cup in ChampionshipCatalog.All)
                if (CareerModesStore.HasCompletedCup(cup.Id))
                    cups++;

            AchievementStore.RecordRace(new RaceOutcome
            {
                Position = position,
                CleanRace = hardImpacts == 0,
                NearMisses = nearMisses,
                NitroUses = nitroUses,
                DriftSeconds = driftSeconds,
                DriftScore = driftScore,
                StageIndex = StageRegistry.IndexOf(stageId),
                CupsCompletedTotal = cups
            });

            var value = LeaderboardPolicy.HigherIsBetter(modeKey)
                ? driftScore
                : finishTime;
            if (value > 0f)
            {
                var rank = LeaderboardStore.RecordResult(
                    stageId, modeKey, value,
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                if (rank > 0)
                {
                    AchievementToastOverlay.EnqueueMessage(
                        RuntimeLocalization.Display(
                            ContentLocalization.LogicalText("leaderboard_rank") +
                            "  #" + rank),
                        LeaderboardStore.LastWasPersonalBest
                            ? ContentLocalization.Text("new_best")
                            : LeaderboardPolicy.FormatValue(
                                value,
                                LeaderboardPolicy.HigherIsBetter(modeKey)));
                }
            }
            Debug.Log(
                $"AFAREET_CONTENT_SETTLED stage={stageId} mode={modeKey} " +
                $"position={position} nearMiss={nearMisses} " +
                $"nitro={nitroUses} drift={driftSeconds:F1}s " +
                $"impacts={hardImpacts} verified=false");
        }

        // ---- Tutorial prompt card ----------------------------------------

        private void EnsureTutorialUi()
        {
            if (tutorialPanel != null)
                return;
            var root = MenuUiKit.CreateCanvasRoot(transform, "Tutorial Canvas", 135);
            var panel = MenuUiKit.CreateImage(
                root, "Tutorial Panel", new Vector2(0f, 268f),
                new Vector2(760f, 118f), new Color(.03f, .02f, .10f, .92f));
            tutorialPanel = panel.rectTransform;
            MenuUiKit.CreateImage(
                tutorialPanel, "Gold Rule", new Vector2(0f, 57f),
                new Vector2(760f, 4f), MenuUiKit.AccentGold);
            tutorialTitle = MenuUiKit.CreateText(
                tutorialPanel, "Tutorial Title", new Vector2(0f, 34f),
                new Vector2(720f, 34f), 19, FontStyle.Bold);
            tutorialTitle.color = MenuUiKit.AccentCyan;
            tutorialBody = MenuUiKit.CreateText(
                tutorialPanel, "Tutorial Body", new Vector2(0f, -8f),
                new Vector2(560f, 64f), 22, FontStyle.Bold);
            tutorialBody.rectTransform.anchoredPosition =
                new Vector2(RuntimeLocalization.IsRtl ? 70f : -70f, -8f);
            skipButtonRect = MenuUiKit.CreateButton(
                tutorialPanel, "Skip",
                new Vector2(RuntimeLocalization.IsRtl ? -300f : 300f, -8f),
                new Vector2(128f, 56f), MenuUiKit.ButtonAltColor, 19,
                out var skipLabel);
            skipLabel.text = ContentLocalization.Text("tutorial_skip");
            tutorialPanel.gameObject.SetActive(false);
        }

        private void RefreshTutorialUi()
        {
            if (tutorialPanel == null)
                return;
            var show = tutorialActive && tutorial != null &&
                       race != null && race.IsStarted && !race.IsPaused &&
                       race.Phase != RaceRoundPhase.Results &&
                       !tutorial.IsFinished;
            tutorialPanel.gameObject.SetActive(show);
            if (!show)
                return;
            tutorialTitle.text = RuntimeLocalization.Display(
                ContentLocalization.LogicalText("tutorial_title") +
                "  " + Mathf.Min((int)tutorial.Step + 1, 4) + "/4");
            tutorialBody.text = ContentLocalization.Text(
                tutorial.Step == TutorialStep.Steer &&
                !ControlSettings.SteeringButtonsVisible
                    ? "tutorial_steer_tilt"
                    : tutorial.PromptKey);
        }

        private void HandleSkipTap()
        {
            if (!tutorialActive || tutorialPanel == null ||
                !tutorialPanel.gameObject.activeSelf)
                return;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                    TrySkip(touch.position);
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0))
                TrySkip(Input.mousePosition);
#endif
        }

        private void TrySkip(Vector2 screenPoint)
        {
            if (!MenuUiKit.Contains(skipButtonRect, screenPoint))
                return;
            AudioSettings.RequestUiClick();
            tutorial.Skip();
            tutorialActive = false;
            TutorialStore.MarkCompleted();
            RefreshTutorialUi();
        }
    }
}
