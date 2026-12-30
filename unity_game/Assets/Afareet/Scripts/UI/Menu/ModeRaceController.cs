using System;
using System.Collections.Generic;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.Race;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Runs the selected mode's rules on top of a live race:
    /// - Sprint/Circuit: lap/objective banner (rules are the race itself).
    /// - TimeTrial: par-time countdown; medal sets the final position.
    /// - Drift: live drift score + chain; score vs target sets position.
    /// - Elimination: countdown; at zero the last-placed racer still
    ///   running is eliminated (rival frozen/hidden, or the race ends
    ///   with the player placed among those still alive).
    /// Bootstrap asks for the effective final position and records the
    /// outcome through CareerModesStore at settlement.
    /// </summary>
    public sealed class ModeRaceController : MonoBehaviour
    {
        private RaceDirector race;
        private ArcadeCarController player;
        private readonly List<ArcadeCarController> rivals = new();
        private RaceModeDefinition mode;
        private StageDefinition stage;
        private float routeLengthMeters;
        private float parSeconds;
        private int driftTarget;

        private float driftScore;
        private float driftHeldSeconds;
        private readonly List<bool> alive = new(); // 0 = player
        private float eliminationTimer;
        private int lastEliminationWarningSecond = -1;
        private int? positionOverride;
        private bool recorded;
        private string bannerFlash = string.Empty;
        private float bannerFlashUntil;
        private RaceRoundPhase lastPhase = RaceRoundPhase.Ready;

        private RectTransform safeRoot;
        private GameObject bannerPanel;
        private Text bannerTitle;
        private Text bannerDetail;

        public RaceModeDefinition Mode => mode;
        public float DriftScore => driftScore;
        public int DriftTarget => driftTarget;
        public float ParSeconds => parSeconds;

        public void Configure(
            RaceDirector raceDirector, ArcadeCarController playerCar,
            IReadOnlyList<ArcadeCarController> rivalCars,
            RaceModeDefinition modeDefinition, StageDefinition stageDefinition,
            float routeLength)
        {
            race = raceDirector;
            player = playerCar;
            rivals.Clear();
            if (rivalCars != null)
                rivals.AddRange(rivalCars);
            mode = modeDefinition ?? RaceModeCatalog.Default;
            stage = stageDefinition ?? StageRegistry.Default;
            routeLengthMeters = Mathf.Max(100f, routeLength);
            parSeconds = ModeRaceRules.ParTimeSeconds(routeLengthMeters, stage.Difficulty);
            driftTarget = ModeRaceRules.DriftTargetScore(routeLengthMeters, stage.Difficulty);
            ResetModeState();
            EnsureUi();
            bannerPanel.SetActive(true);
            Debug.Log(
                $"AFAREET_MODE_ACTIVE mode={mode.Key} stage={stage.Id} laps={mode.Laps} " +
                $"rivals={rivals.Count} route={routeLengthMeters:F0}m " +
                $"par={parSeconds:F1}s driftTarget={driftTarget} verified=false");
        }

        public void Teardown()
        {
            race = null;
            player = null;
            rivals.Clear();
            if (bannerPanel != null)
                bannerPanel.SetActive(false);
        }

        private void ResetModeState()
        {
            driftScore = 0f;
            driftHeldSeconds = 0f;
            alive.Clear();
            alive.Add(true);
            for (var i = 0; i < rivals.Count; i++)
            {
                alive.Add(true);
                if (rivals[i] != null && !rivals[i].gameObject.activeSelf)
                    rivals[i].gameObject.SetActive(true);
            }
            eliminationTimer = RaceModeCatalog.EliminationIntervalSeconds;
            lastEliminationWarningSecond = -1;
            positionOverride = null;
            recorded = false;
            bannerFlash = string.Empty;
        }

        private void Update()
        {
            if (race == null || mode == null || bannerPanel == null)
                return;

            // Fresh mode state on every countdown entry: covers
            // restart from results AND pause-menu restart mid-race
            // (drift score, elimination alive-set and deactivated
            // rivals must not leak into the new run).
            if (race.Phase == RaceRoundPhase.Countdown &&
                lastPhase != RaceRoundPhase.Countdown)
                ResetModeState();
            lastPhase = race.Phase;

            var racing = race.Phase == RaceRoundPhase.Racing && !race.IsPaused;
            if (racing && mode.Id == RaceModeId.Drift)
                TickDrift(Time.deltaTime);
            if (racing && mode.Id == RaceModeId.Elimination)
                TickElimination(Time.deltaTime);

            RefreshBanner();
        }

        private void TickDrift(float deltaTime)
        {
            if (player != null && player.IsDrifting)
            {
                driftHeldSeconds += deltaTime;
                driftScore += ModeRaceRules.DriftScoreTick(
                    player.SpeedKph, driftHeldSeconds, deltaTime);
            }
            else
            {
                driftHeldSeconds = 0f;
            }
        }

        private void TickElimination(float deltaTime)
        {
            if (AliveCount() < 2)
                return;
            eliminationTimer -= deltaTime;
            // Warning beeps over the final 5 seconds; sharper when the
            // player is the one in last place.
            var warningSecond =
                SoundEventPolicy.EliminationWarningSecond(eliminationTimer);
            if (warningSecond > 0 &&
                warningSecond != lastEliminationWarningSecond)
            {
                lastEliminationWarningSecond = warningSecond;
                SoundBank.Play(SoundBank.Id.EliminationWarning,
                    race.Position >= AliveCount() ? .95f : .55f);
            }
            if (eliminationTimer > 0f)
                return;
            eliminationTimer = RaceModeCatalog.EliminationIntervalSeconds;
            lastEliminationWarningSecond = -1;

            var positions = new List<int> { race.Position };
            for (var i = 0; i < rivals.Count; i++)
            {
                // A missing rival is already out; the old 99 sentinel
                // made the ghost the elimination victim and wasted
                // the tick (and the alive count) on nobody.
                if (rivals[i] == null)
                    alive[i + 1] = false;
                positions.Add(rivals[i] != null ? race.PositionOf(rivals[i]) : 99);
            }
            var victim = ModeRaceRules.EliminationVictimIndex(positions, alive);
            if (victim < 0)
                return;
            alive[victim] = false;

            if (victim == 0)
            {
                // Player eliminated: placed among those still alive at
                // the tick (alive count before this elimination).
                positionOverride = AliveCount() + 1;
                SoundBank.Play(SoundBank.Id.EliminationWarning, 1f);
                Flash(MenuUiKit.L("خرجت من السباق!", "ELIMINATED!"));
                race.ForceFinish();
                return;
            }

            var rival = rivals[victim - 1];
            if (rival != null)
            {
                var driver = rival.GetComponent<Afareet.Race.AI.AiOpponentDriver>();
                if (driver != null) driver.enabled = false;
                var ai = rival.GetComponent<AiRacer>();
                if (ai != null) ai.enabled = false;
                rival.AcceptsPlayerInput = false;
                rival.SetAiInput(0f, 0f, false, false, false);
                var body = rival.GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                rival.gameObject.SetActive(false);
            }
            SoundBank.Play(SoundBank.Id.Overtake, .8f);
            Flash(MenuUiKit.L(
                $"المنافس {victim} خرج! باقي {AliveCount()}",
                $"RIVAL {victim} ELIMINATED! {AliveCount()} LEFT"));

            if (AliveCount() <= 1)
            {
                positionOverride = 1;
                race.ForceFinish();
            }
        }

        private int AliveCount()
        {
            var count = 0;
            foreach (var entry in alive)
                if (entry) count++;
            return count;
        }

        /// <summary>
        /// Effective final position for settlement/stars: medal/score/
        /// elimination outcome where the mode defines one, else the
        /// race's own position.
        /// </summary>
        public int ResolveFinalPosition(int racePosition, float finishSeconds)
        {
            if (mode == null)
                return racePosition;
            switch (mode.Id)
            {
                case RaceModeId.TimeTrial:
                    return ModeRaceRules.TimeTrialPosition(finishSeconds, parSeconds);
                case RaceModeId.Drift:
                    return ModeRaceRules.DriftPosition(driftScore, driftTarget);
                case RaceModeId.Elimination:
                    return positionOverride ?? racePosition;
                default:
                    return racePosition;
            }
        }

        /// <summary>Records bests/bonuses/cup/daily once per run.</summary>
        public ModeResultSummary RecordOutcome(
            int effectivePosition, float finishSeconds, string settlementClaimId)
        {
            if (recorded || mode == null)
                return null;
            recorded = true;
            var summary = CareerModesStore.RecordResult(
                stage, mode, effectivePosition, finishSeconds, driftScore,
                settlementClaimId, DateTime.UtcNow);
            Debug.Log(
                $"AFAREET_MODE_SETTLED mode={summary.ModeKey} stage={summary.StageId} " +
                $"position={summary.Position} bonusCoins=+{summary.BonusCoinsGranted} " +
                $"bonusSpirit=+{summary.BonusSpiritGranted} newBest={summary.NewBest} " +
                $"cup={summary.CupId ?? "none"} cupRace={summary.CupRaceIndex} " +
                $"cupPoints={summary.CupPoints} cupDone={summary.CupCompleted} " +
                $"dailyCoins=+{summary.DailyBonusCoins} dailyStreak={summary.DailyStreak} " +
                "verified=false");
            return summary;
        }

        // ---- Banner -------------------------------------------------------

        private void EnsureUi()
        {
            if (safeRoot != null)
                return;
            safeRoot = MenuUiKit.CreateCanvasRoot(transform, "Mode Banner Canvas", 90);
            bannerPanel = new GameObject("Mode Banner", typeof(RectTransform));
            bannerPanel.transform.SetParent(safeRoot, false);
            var rect = bannerPanel.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -14f);
            rect.sizeDelta = new Vector2(720f, 74f);
            var background = MenuUiKit.CreateImage(
                bannerPanel.transform, "Background", Vector2.zero,
                new Vector2(720f, 74f), new Color(.02f, .01f, .08f, .72f));
            background.rectTransform.anchorMin = background.rectTransform.anchorMax =
                new Vector2(.5f, .5f);
            bannerTitle = MenuUiKit.CreateText(
                bannerPanel.transform, "Mode Title", new Vector2(0f, 18f),
                new Vector2(700f, 34f), 24, FontStyle.Bold);
            bannerTitle.color = MenuUiKit.AccentGold;
            bannerDetail = MenuUiKit.CreateText(
                bannerPanel.transform, "Mode Detail", new Vector2(0f, -16f),
                new Vector2(700f, 32f), 20, FontStyle.Bold);
            bannerPanel.SetActive(false);
        }

        private void Flash(string text)
        {
            bannerFlash = text;
            bannerFlashUntil = Time.unscaledTime + 2.5f;
        }

        private void RefreshBanner()
        {
            if (bannerTitle == null)
                return;
            var rtl = RuntimeLocalization.IsRtl;
            bannerTitle.text = RuntimeLocalization.Display(
                $"{mode.DisplayName(rtl)} — {stage.DisplayName(rtl)}");
            if (!string.IsNullOrEmpty(bannerFlash) &&
                Time.unscaledTime < bannerFlashUntil)
            {
                bannerDetail.text = bannerFlash;
                bannerDetail.color = MenuUiKit.AccentGold;
                return;
            }
            bannerDetail.color = Color.white;
            var lap = player != null
                ? player.GetComponent<OneLapRaceTracker>()
                : null;
            // Logical lap fragment: shaped only as part of the whole
            // banner line below, never interpolated pre-shaped.
            var lapLogical = lap != null && mode.Laps > 1
                ? rtl ? $"لفة {lap.CurrentLap}/{mode.Laps}"
                      : $"LAP {lap.CurrentLap}/{mode.Laps}"
                : string.Empty;
            var lapText = RuntimeLocalization.Display(lapLogical);
            switch (mode.Id)
            {
                case RaceModeId.TimeTrial:
                    var remaining = parSeconds - race.RaceTime;
                    bannerDetail.text = remaining >= 0f
                        ? MenuUiKit.L($"الذهبية خلال {remaining:F1} ثانية",
                                      $"GOLD IN {remaining:F1}s")
                        : MenuUiKit.L("فات وقت الذهبية — كمّل للفضية",
                                      "GOLD GONE — PUSH FOR SILVER");
                    break;
                case RaceModeId.Drift:
                    bannerDetail.text = MenuUiKit.L(
                        $"نقاط الدريفت {(int)driftScore} / {driftTarget}",
                        $"DRIFT SCORE {(int)driftScore} / {driftTarget}");
                    break;
                case RaceModeId.Elimination:
                    bannerDetail.text = MenuUiKit.L(
                        $"إقصاء بعد {Mathf.CeilToInt(eliminationTimer)} ثانية — باقي {AliveCount()}  {lapLogical}",
                        $"ELIMINATION IN {Mathf.CeilToInt(eliminationTimer)}s — {AliveCount()} LEFT  {lapLogical}");
                    break;
                default:
                    bannerDetail.text = string.IsNullOrEmpty(lapText)
                        ? RuntimeLocalization.Display(mode.Description(rtl))
                        : lapText;
                    break;
            }
        }
    }
}
