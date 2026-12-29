using System;
using System.Collections.Generic;
using Afareet.Race.AI;
using Afareet.Vehicle;
using Afareet.World;
using UnityEngine;

namespace Afareet.Race
{
    [DefaultExecutionOrder(-200)]
    public sealed class RaceDirector : MonoBehaviour
    {
        // Q1: shoulder width beyond the drivable edge before the guardrail.
        private const float ShoulderWidthMeters = 2.5f;
        private const double AiPowerUpDecisionCadenceSeconds = .5d;

        private sealed class RacerRuntime
        {
            public ArcadeCarController Car;
            public RacerCheckpointTracker Checkpoints;
            public OneLapRaceTracker Lap;
            public int StableOrder;
            public string RacerId;
        }

        private readonly List<ArcadeCarController> registeredRivals = new();
        private readonly List<RacerRuntime> racers = new();
        private ArcadeCarController player;
        private int totalLaps = 1;
        private TrackRuntime track;
        private RaceRoundController round;
        private PowerUpRaceRuntime powerUpRuntime;
        private Transform checkpointRoot;
        private Transform boundaryRoot;
        private bool racersReleased;
        private bool powerUpRuntimeDirty = true;
        private double nextPowerUpDecisionRaceTime;
        private float nextPowerUpSoundTime;
        private float paceFeedAccumulator;
        private IReadOnlyList<RankedRaceEntry> aiDecisionRankedSnapshot;
        private RaceRewardSettlementSnapshot playerFinishRewardSnapshot;
        private float goFlashUntilUnscaledTime = -1f;
        private float wrongWaySeconds;
        // Effective results summary published by bootstrap after
        // settlement (mode medal/elimination position + earnings).
        // The results panel must show these, not live race.Position
        // (always 1/4 in solo modes) or wallet totals alone.
        private int resultsPosition;
        private int resultsFieldSize;
        private int resultsCoinsEarned;
        private int resultsSpiritEarned;

        public RaceRoundPhase Phase => round?.Phase ?? RaceRoundPhase.Ready;
        public float RaceTime => PlayerRuntime?.Lap.ElapsedTime ?? 0f;
        public float FinishTime => round?.FinishTime ?? -1f;
        public bool IsStarted => Phase != RaceRoundPhase.Ready;
        public bool IsPaused { get; private set; }
        public bool HasPowerUpRuntime => powerUpRuntime != null && !powerUpRuntimeDirty;
        public bool HasPlayerFinishRewardSnapshot => playerFinishRewardSnapshot != null;
        public RaceRewardSettlementSnapshot PlayerFinishRewardSnapshot => playerFinishRewardSnapshot;
        public string CountdownText
        {
            get
            {
                if (Phase == RaceRoundPhase.Countdown)
                    return Mathf.Max(1, Mathf.CeilToInt(round.CountdownRemaining)).ToString();
                // "GO!" only once racers are actually released, held
                // briefly so the pulse/haptics/music fire on green.
                if (Phase == RaceRoundPhase.Racing &&
                    Time.unscaledTime < goFlashUntilUnscaledTime)
                    return "GO!";
                return string.Empty;
            }
        }

        /// <summary>Racers in this race (1 = solo mode).</summary>
        public int FieldSize => racers.Count;

        /// <summary>Sustained driving against the checkpoint order.
        /// Hairpins can dip the velocity/track dot product briefly,
        /// so this only turns true after a full second against the
        /// segment direction at real speed.</summary>
        public bool IsPlayerWrongWay => wrongWaySeconds >= 1f;

        public bool HasResultsSummary => resultsPosition > 0;
        public int ResultsPosition => resultsPosition;
        public int ResultsFieldSize => resultsFieldSize;
        public int ResultsCoinsEarned => resultsCoinsEarned;
        public int ResultsSpiritEarned => resultsSpiritEarned;

        public void PublishResultsSummary(
            int position, int fieldSize, int coinsEarned, int spiritEarned)
        {
            resultsPosition = Math.Max(1, Math.Min(4, position));
            resultsFieldSize = Math.Max(1, fieldSize);
            resultsCoinsEarned = Math.Max(0, coinsEarned);
            resultsSpiritEarned = Math.Max(0, spiritEarned);
        }

        private void ClearResultsSummary()
        {
            resultsPosition = 0;
            resultsFieldSize = 0;
            resultsCoinsEarned = 0;
            resultsSpiritEarned = 0;
            wrongWaySeconds = 0f;
        }

        public int Position => CalculatePosition(player);

        /// <summary>
        /// Next checkpoint gate the player must pass, for the guidance arrow.
        /// False before the race/track exists or after the finish.
        /// </summary>
        public bool TryGetPlayerGuidanceTarget(out Vector3 targetPosition)
        {
            targetPosition = Vector3.zero;
            var runtime = PlayerRuntime;
            if (runtime == null || track == null || track.Waypoints.Count == 0)
                return false;
            if (Phase == RaceRoundPhase.Results)
                return false;
            var expected = runtime.Checkpoints.ExpectedCheckpointIndex;
            if (expected < 0 || expected >= track.Waypoints.Count)
                return false;
            targetPosition = track.Waypoints[expected].position;
            return true;
        }

        public event Action<bool> PauseChanged;
        public event Action<float> ResultsReady;

        private RacerRuntime PlayerRuntime => racers.Count > 0 ? racers[0] : null;

        public int TotalLaps => totalLaps;

        /// <param name="laps">Laps to finish (Circuit/Elimination pass 3;
        /// default 1 keeps the original race).</param>
        public void Configure(ArcadeCarController playerCar, TrackRuntime runtimeTrack, int laps = 1)
        {
            if (playerCar == null) throw new ArgumentNullException(nameof(playerCar));
            if (runtimeTrack == null) throw new ArgumentNullException(nameof(runtimeTrack));
            if (runtimeTrack.Waypoints.Count < 2) throw new ArgumentException("Track requires at least two ordered waypoints.", nameof(runtimeTrack));

            UnsubscribeRound();
            totalLaps = Math.Max(1, laps);
            player = playerCar;
            track = runtimeTrack;
            racers.Clear();
            powerUpRuntime = null;
            powerUpRuntimeDirty = true;
            nextPowerUpDecisionRaceTime = 0d;
            aiDecisionRankedSnapshot = null;
            playerFinishRewardSnapshot = null;
            ClearResultsSummary();

            PrepareRacer(player, "PLAYER", 0);
            for (var i = 0; i < registeredRivals.Count; i++)
                PrepareRacer(registeredRivals[i], $"RIVAL-{i + 1:00}", i + 1);

            round = player.GetComponent<RaceRoundController>();
            if (round == null) round = player.gameObject.AddComponent<RaceRoundController>();
            round.Configure(track.Waypoints.Count, 3f, totalLaps);
            round.RaceStarted += OnRoundRaceStarted;
            round.ResultsReady += OnRoundResultsReady;
            round.RoundReset += OnRoundReset;

            BuildCheckpointVolumes();
            BuildTrackBoundaries();
            SetPausedInternal(false);
            FreezeRacers();
            ResetRacersToGrid();
        }

        public void RegisterRival(ArcadeCarController rival)
        {
            if (rival == null) throw new ArgumentNullException(nameof(rival));
            if (registeredRivals.Contains(rival)) return;

            registeredRivals.Add(rival);
            if (track != null)
            {
                PrepareRacer(rival, $"RIVAL-{registeredRivals.Count:00}", registeredRivals.Count);
                FreezeRacer(rival);
            }
            else
            {
                FreezeRacer(rival);
            }
        }

        public void StartRace()
        {
            if (round == null) throw new InvalidOperationException("RaceDirector must be configured before starting.");
            if (Phase != RaceRoundPhase.Ready) return;

            playerFinishRewardSnapshot = null;
            EnsurePowerUpRuntime();
            ResetPowerUpDriveModifiers();
            nextPowerUpDecisionRaceTime = 0d;
            aiDecisionRankedSnapshot = null;
            racersReleased = false;
            ClearResultsSummary();
            SetPausedInternal(false);
            FreezeRacers();
            round.BeginCountdown();
        }

        public bool SetPaused(bool paused)
        {
            if (paused && Phase != RaceRoundPhase.Racing) return false;
            if (!paused && !IsPaused) return true;
            SetPausedInternal(paused);
            return true;
        }

        /// <summary>Restart from results, pause (mid-race) or
        /// countdown. The aborted run settles nothing: rewards/cup/
        /// daily only record on the Results transition.</summary>
        public bool RestartRace()
        {
            if (round == null || Phase == RaceRoundPhase.Ready) return false;

            SetPausedInternal(false);
            round.RestartRound();
            for (var i = 1; i < racers.Count; i++)
                racers[i].Lap.Configure(track.Waypoints.Count, totalLaps);

            racersReleased = false;
            FreezeRacers();
            ResetRacersToGrid();
            StartRace();
            return true;
        }

        /// <summary>Ends the race immediately (Elimination mode endings).
        /// Results flow, reward snapshot and freezing run as for a normal
        /// finish. False unless currently racing.</summary>
        public bool ForceFinish() =>
            round != null && round.ForceFinish(RaceTime);

        /// <summary>Current position (1 = leading) of a registered rival,
        /// or -1 when unknown. Used by Elimination mode.</summary>
        public int PositionOf(ArcadeCarController car) =>
            car == null || FindRuntime(car) == null ? -1 : CalculatePosition(car);

        public RaceRewardSettlement SettlePlayerFinishReward(int baseRewardUnits)
        {
            if (playerFinishRewardSnapshot == null)
                throw new InvalidOperationException("Player finish reward snapshot is unavailable before race results.");

            return playerFinishRewardSnapshot.Settle(baseRewardUnits);
        }

        internal AiPowerUpExecutionResult ExecuteBoundAiPowerUp(string racerId)
        {
            if (Phase != RaceRoundPhase.Racing || IsPaused || powerUpRuntime == null || powerUpRuntimeDirty)
                return null;

            var source = FindRuntime(racerId);
            if (source == null || source.Lap.IsFinished)
                return null;

            // The managed AI cadence publishes one immutable ranking snapshot for all rivals.
            // Direct/external calls outside that batch still observe freshly captured progress.
            var ranked = aiDecisionRankedSnapshot ?? BuildRankedRace();
            var rankedIndex = -1;
            for (var i = 0; i < ranked.Count; i++)
            {
                if (StringComparer.Ordinal.Equals(ranked[i].Progress.RacerId, source.RacerId))
                {
                    rankedIndex = i;
                    break;
                }
            }

            if (rankedIndex < 0)
                return null;

            var targetAhead = rankedIndex > 0
                ? FindRuntime(ranked[rankedIndex - 1].Progress.RacerId)
                : null;
            var chaserBehind = rankedIndex + 1 < ranked.Count
                ? FindRuntime(ranked[rankedIndex + 1].Progress.RacerId)
                : null;

            var elapsedRaceSeconds = Math.Max(0d, source.Lap.ElapsedTime);
            var snapshot = AiPowerUpLiveSnapshotBuilder.Build(
                position: rankedIndex + 1,
                fieldSize: ranked.Count,
                acceptedCheckpoints: source.Checkpoints.AcceptedCount,
                checkpointCount: track.Waypoints.Count,
                segmentProgress: SegmentProgress(source),
                ownSpeedKph: Math.Abs(source.Car.SpeedKph),
                hasTargetAhead: targetAhead != null,
                targetDistanceMeters: targetAhead == null
                    ? 0d
                    : Vector3.Distance(source.Car.transform.position, targetAhead.Car.transform.position),
                targetSpeedKph: targetAhead == null ? 0d : Math.Abs(targetAhead.Car.SpeedKph),
                hasChaserBehind: chaserBehind != null,
                chaserDistanceMeters: chaserBehind == null
                    ? 0d
                    : Vector3.Distance(source.Car.transform.position, chaserBehind.Car.transform.position),
                incomingHostilePressure: false,
                elapsedRaceSeconds: elapsedRaceSeconds);

            return powerUpRuntime.ExecuteAiDecision(
                source.RacerId,
                snapshot,
                targetAhead?.RacerId,
                chaserBehind?.RacerId,
                elapsedRaceSeconds);
        }

        private void FixedUpdate()
        {
            UpdateWrongWay();
            FeedRivalPaceGaps();

            if (Phase != RaceRoundPhase.Racing || IsPaused || powerUpRuntime == null || powerUpRuntimeDirty)
                return;

            var raceTimeSeconds = Math.Max(0d, RaceTime);
            var tickResults = powerUpRuntime.TickAll(raceTimeSeconds);
            var driveProjectionDirty = false;
            for (var i = 0; i < tickResults.Count; i++)
            {
                if (tickResults[i].ExpiredEffectCount > 0)
                {
                    driveProjectionDirty = true;
                    break;
                }
            }

            if (raceTimeSeconds + .0001d >= nextPowerUpDecisionRaceTime)
            {
                nextPowerUpDecisionRaceTime = raceTimeSeconds + AiPowerUpDecisionCadenceSeconds;
                aiDecisionRankedSnapshot = null;
                try
                {
                    for (var i = 1; i < racers.Count; i++)
                    {
                        // Brain driver first; AiRacer only as legacy/test
                        // fallback (never both on one production car).
                        var driver = racers[i].Car.GetComponent<AiOpponentDriver>();
                        var ai = driver == null
                            ? racers[i].Car.GetComponent<AiRacer>()
                            : null;
                        if (driver != null && !driver.isActiveAndEnabled) continue;
                        if (driver == null && (ai == null || !ai.isActiveAndEnabled)) continue;

                        // Delay the allocation until the first eligible AI. Cadences without
                        // an active Rival therefore do not build a ranking at all.
                        aiDecisionRankedSnapshot ??= BuildRankedRace();
                        var execution = driver != null
                            ? driver.EvaluateBoundPowerUpDecision()
                            : ai.EvaluateBoundPowerUpDecision();
                        if (execution?.UseResult != null && execution.UseResult.Status == PowerUpRuntimeUseStatus.Used)
                        {
                            driveProjectionDirty = true;
                            // Rival power-up activation is audible
                            // (throttled; player has no power-up input
                            // yet — boost pads cover pickup).
                            if (Time.unscaledTime >= nextPowerUpSoundTime)
                            {
                                nextPowerUpSoundTime =
                                    Time.unscaledTime + 1.5f;
                                SoundBank.Play(
                                    SoundBank.Id.PowerupUse, .55f);
                            }
                        }
                    }
                }
                finally
                {
                    // A batch snapshot must never leak to player/UI/external callers.
                    aiDecisionRankedSnapshot = null;
                }
            }

            if (driveProjectionDirty)
                ApplyPowerUpDriveModifiers(raceTimeSeconds);
        }


        // Rubber-banding input: each rival's race-progress gap to the player
        // in metres, plus nearest-chaser behind-gap for blocking and the
        // brain reset poll. Progress = accepted checkpoints + in-segment
        // fraction, scaled by the average segment length. Fed at 4 Hz.
        private void FeedRivalPaceGaps()
        {
            if (Phase != RaceRoundPhase.Racing || IsPaused || racers.Count < 2 || track == null)
                return;

            paceFeedAccumulator += Time.fixedDeltaTime;
            if (paceFeedAccumulator < .25f)
                return;
            paceFeedAccumulator = 0f;

            var averageSegmentMeters = AverageSegmentMeters();
            var playerProgress = ProgressMeters(PlayerRuntime, averageSegmentMeters);
            var progress = new float[racers.Count];
            for (var i = 0; i < racers.Count; i++)
                progress[i] = ProgressMeters(racers[i], averageSegmentMeters);
            for (var i = 1; i < racers.Count; i++)
            {
                // Single rubber-band source: the brain's AiRubberBandPolicy
                // for driver cars; AiRacer/RivalPacePolicy only for the
                // legacy fallback. Never feed both.
                var driver = racers[i].Car.GetComponent<AiOpponentDriver>();
                if (driver == null)
                {
                    var ai = racers[i].Car.GetComponent<AiRacer>();
                    if (ai != null)
                        ai.SetPaceGapMeters(progress[i] - playerProgress);
                    continue;
                }
                driver.SetPaceGapMeters(progress[i] - playerProgress);

                // Nearest chaser behind by race progress (player included)
                // for the brain's one-move blocking.
                var behindGap = float.PositiveInfinity;
                var behindLateral = 0f;
                for (var j = 0; j < racers.Count; j++)
                {
                    if (j == i) continue;
                    var gap = progress[i] - progress[j];
                    if (gap <= 0f || gap >= behindGap) continue;
                    behindGap = gap;
                    var expected = racers[i].Checkpoints.ExpectedCheckpointIndex;
                    if (expected >= 0 && expected < track.Waypoints.Count)
                    {
                        var waypoint = track.Waypoints[expected];
                        behindLateral = Vector3.Dot(
                            racers[j].Car.transform.position - waypoint.position,
                            waypoint.right);
                    }
                }
                driver.SetBehindGapMeters(behindGap, behindLateral);

                // Brain recovery verdict -> existing reset teleport
                // (driver latch/cooldown prevents reset spam).
                if (driver.ConsumeResetRecommendation())
                    racers[i].Car.GetComponent<RivalResetController>()
                        ?.RequestReset();
            }
        }

        private void UpdateWrongWay()
        {
            var runtime = PlayerRuntime;
            if (Phase != RaceRoundPhase.Racing || IsPaused ||
                runtime == null || track == null || track.Waypoints.Count < 2)
            {
                wrongWaySeconds = 0f;
                return;
            }
            var expected = runtime.Checkpoints.ExpectedCheckpointIndex;
            if (expected < 0 || expected >= track.Waypoints.Count)
            {
                wrongWaySeconds = 0f;
                return;
            }
            var count = track.Waypoints.Count;
            var segment = track.Waypoints[expected].position -
                          track.Waypoints[(expected - 1 + count) % count].position;
            segment.y = 0f;
            var velocity = runtime.Car.Velocity;
            velocity.y = 0f;
            // >8 m/s mostly against the segment direction. Slow
            // reversing/recovery never accumulates.
            var against = segment.sqrMagnitude > .01f &&
                          velocity.sqrMagnitude > 64f &&
                          Vector3.Dot(velocity.normalized, segment.normalized) < -.5f;
            wrongWaySeconds = against
                ? wrongWaySeconds + Time.fixedDeltaTime
                : 0f;
        }

        private float ProgressMeters(RacerRuntime runtime, float averageSegmentMeters)
        {
            if (runtime == null)
                return 0f;
            return (runtime.Checkpoints.AcceptedCount + SegmentProgress(runtime)) *
                   averageSegmentMeters;
        }

        private float AverageSegmentMeters()
        {
            var count = track.Waypoints.Count;
            if (count < 2)
                return 10f;
            var total = 0f;
            for (var i = 0; i < count; i++)
                total += Vector3.Distance(
                    track.Waypoints[i].position,
                    track.Waypoints[(i + 1) % count].position);
            return total / count;
        }

        private void PrepareRacer(ArcadeCarController car, string racerId, int stableOrder)
        {
            if (car == null) return;
            for (var i = 0; i < racers.Count; i++)
                if (racers[i].Car == car) return;

            car.ResetExternalDriveModifier();

            var checkpoints = car.GetComponent<RacerCheckpointTracker>();
            if (checkpoints == null) checkpoints = car.gameObject.AddComponent<RacerCheckpointTracker>();

            var lap = car.GetComponent<OneLapRaceTracker>();
            if (lap == null) lap = car.gameObject.AddComponent<OneLapRaceTracker>();
            lap.Configure(track.Waypoints.Count, totalLaps);

            TrackBoundaryRuntimeBuilder.EnsureMonitor(car.gameObject, track, track.RoadHalfWidthMeters);

            if (stableOrder > 0)
            {
                var reset = car.GetComponent<RivalResetController>();
                if (reset == null) reset = car.gameObject.AddComponent<RivalResetController>();
                reset.Configure(track.Waypoints, checkpoints);
                reset.SetActive(false);
            }

            racers.Add(new RacerRuntime
            {
                Car = car,
                Checkpoints = checkpoints,
                Lap = lap,
                StableOrder = stableOrder,
                RacerId = racerId
            });
            powerUpRuntimeDirty = true;
            if (powerUpRuntime != null)
                ResetPowerUpDriveModifiers();
        }

        private void EnsurePowerUpRuntime()
        {
            if (powerUpRuntime != null && !powerUpRuntimeDirty)
                return;

            var registrations = new List<PowerUpRacerRegistration>(racers.Count);
            for (var i = 0; i < racers.Count; i++)
                registrations.Add(new PowerUpRacerRegistration(racers[i].RacerId));

            powerUpRuntime = new PowerUpRaceRuntime(
                PowerUpRuntimeDefaults.CreatePrototypeRuleset(),
                registrations);
            powerUpRuntimeDirty = false;
            nextPowerUpDecisionRaceTime = 0d;
            aiDecisionRankedSnapshot = null;
            ResetPowerUpDriveModifiers();

            for (var i = 1; i < racers.Count; i++)
            {
                var driver = racers[i].Car.GetComponent<AiOpponentDriver>();
                if (driver != null)
                    driver.BindPowerUpRuntime(this, racers[i].RacerId);
                else
                    racers[i].Car.GetComponent<AiRacer>()
                        ?.BindPowerUpRuntime(this, racers[i].RacerId);
            }
        }

        private void ApplyPowerUpDriveModifiers(double raceTimeSeconds)
        {
            for (var i = 0; i < racers.Count; i++)
            {
                var runtime = racers[i];
                var projection = powerUpRuntime.GetVehicleEffectProjection(runtime.RacerId, raceTimeSeconds);
                runtime.Car.SetExternalDriveModifier(new ArcadeDriveModifier(
                    projection.AccelerationMultiplier,
                    projection.MaxSpeedMultiplier,
                    projection.SteeringAuthorityMultiplier,
                    projection.GripMultiplier));
            }
        }

        private RaceRewardSettlementSnapshot CapturePlayerFinishRewardSnapshot(float finishTime)
        {
            var raceTimeSeconds = Math.Max(0d, finishTime);
            if (powerUpRuntime == null || powerUpRuntimeDirty || PlayerRuntime == null)
                return new RaceRewardSettlementSnapshot(raceTimeSeconds, 1d);

            return powerUpRuntime.CaptureRewardSettlementSnapshot(
                PlayerRuntime.RacerId,
                raceTimeSeconds);
        }

        private void ResetPowerUpDriveModifiers()
        {
            for (var i = 0; i < racers.Count; i++)
                racers[i].Car.ResetExternalDriveModifier();
        }

        private void BuildCheckpointVolumes()
        {
            if (checkpointRoot != null) Destroy(checkpointRoot.gameObject);
            checkpointRoot = new GameObject("ORDERED RACE CHECKPOINTS").transform;
            checkpointRoot.SetParent(transform, false);
            // Trigger spans asphalt + both shoulders so an edge/shoulder
            // line can never miss a checkpoint (hero 19 m, Ring Road 23 m).
            RaceCheckpointRuntimeBuilder.Build(
                track, checkpointRoot,
                triggerWidth: (track.RoadHalfWidthMeters + ShoulderWidthMeters) * 2f);
        }

        private void BuildTrackBoundaries()
        {
            if (boundaryRoot != null) Destroy(boundaryRoot.gameObject);
            boundaryRoot = new GameObject("TRACK BOUNDARY EDGES").transform;
            boundaryRoot.SetParent(transform, false);
            // Stage builders that own exact-face guardrail colliders must not
            // get a second coincident generic wall.
            if (!track.OwnsGuardrailColliders)
                TrackBoundaryRuntimeBuilder.BuildEdges(
                    track, boundaryRoot, track.RoadHalfWidthMeters);
        }

        private void OnRoundRaceStarted()
        {
            goFlashUntilUnscaledTime = Time.unscaledTime + .8f;
            for (var i = 1; i < racers.Count; i++)
                if (!racers[i].Lap.IsStarted) racers[i].Lap.StartRace();
            ReleaseRacers();
        }

        private void OnRoundResultsReady(float finishTime)
        {
            playerFinishRewardSnapshot = CapturePlayerFinishRewardSnapshot(finishTime);
            SetPausedInternal(false);
            ResetPowerUpDriveModifiers();
            FreezeRacers();
            ResultsReady?.Invoke(finishTime);
        }

        private void OnRoundReset()
        {
            racersReleased = false;
            nextPowerUpDecisionRaceTime = 0d;
            aiDecisionRankedSnapshot = null;
            playerFinishRewardSnapshot = null;
            if (powerUpRuntime != null)
                powerUpRuntime.ResetRace();
            ResetPowerUpDriveModifiers();
            SetRivalRecoveryActive(false);
        }

        private void ReleaseRacers()
        {
            if (racersReleased) return;
            racersReleased = true;

            for (var i = 0; i < racers.Count; i++)
            {
                var car = racers[i].Car;
                var body = car.GetComponent<Rigidbody>();
                if (body != null) body.isKinematic = false;
                if (car == player)
                {
                    car.AcceptsPlayerInput = true;
                }
                else
                {
                    var driver = car.GetComponent<AiOpponentDriver>();
                    if (driver != null)
                    {
                        driver.enabled = true;
                        driver.NotifyGreenLight();
                    }
                    else
                    {
                        var ai = car.GetComponent<AiRacer>();
                        if (ai != null) ai.enabled = true;
                    }
                }
            }

            SetRivalRecoveryActive(true);
        }

        private void FreezeRacers()
        {
            for (var i = 0; i < racers.Count; i++) FreezeRacer(racers[i].Car);
            SetRivalRecoveryActive(false);
        }

        private void FreezeRacer(ArcadeCarController car)
        {
            if (car == null) return;
            car.ResetExternalDriveModifier();
            car.AcceptsPlayerInput = false;
            car.SetAiInput(0f, 0f, false, false, false);
            var body = car.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
            var driver = car.GetComponent<AiOpponentDriver>();
            if (driver != null)
            {
                driver.enabled = false;
                driver.ArmForGreenLight();
            }
            var ai = car.GetComponent<AiRacer>();
            if (ai != null) ai.enabled = false;
        }

        private void SetRivalRecoveryActive(bool active)
        {
            for (var i = 1; i < racers.Count; i++)
            {
                var reset = racers[i].Car.GetComponent<RivalResetController>();
                if (reset != null) reset.SetActive(active);
            }
        }

        private void ResetRacersToGrid()
        {
            if (track == null || track.Waypoints.Count == 0) return;
            var rotation = track.Waypoints[0].rotation;
            for (var i = 0; i < racers.Count; i++)
            {
                var runtime = racers[i];
                runtime.Car.transform.SetPositionAndRotation(track.GridPosition(runtime.StableOrder), rotation);
                var body = runtime.Car.GetComponent<Rigidbody>();
                if (body == null) continue;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private IReadOnlyList<RankedRaceEntry> BuildRankedRace()
        {
            var snapshots = new List<RaceProgressSnapshot>(racers.Count);
            for (var i = 0; i < racers.Count; i++)
            {
                var runtime = racers[i];
                snapshots.Add(RaceRanking.Capture(
                    runtime.RacerId,
                    runtime.Checkpoints,
                    runtime.Lap,
                    SegmentProgress(runtime),
                    runtime.StableOrder));
            }

            return RaceRanking.Rank(snapshots);
        }

        private int CalculatePosition(ArcadeCarController target)
        {
            if (target == null || track == null || racers.Count == 0) return 1;

            var ranked = BuildRankedRace();
            var targetRuntime = FindRuntime(target);
            if (targetRuntime == null) return 1;
            for (var i = 0; i < ranked.Count; i++)
                if (ranked[i].Progress.RacerId == targetRuntime.RacerId) return ranked[i].Position;
            return 1;
        }

        private float SegmentProgress(RacerRuntime runtime)
        {
            var expected = runtime.Checkpoints.ExpectedCheckpointIndex;
            if (expected < 0 || track == null || track.Waypoints.Count < 2) return 0f;

            var count = track.Waypoints.Count;
            var previous = (expected - 1 + count) % count;
            var a = track.Waypoints[previous].position;
            var b = track.Waypoints[expected].position;
            var segment = b - a;
            var denominator = segment.sqrMagnitude;
            if (denominator <= 0.0001f) return 0f;
            return Mathf.Clamp01(Vector3.Dot(runtime.Car.transform.position - a, segment) / denominator);
        }

        private RacerRuntime FindRuntime(ArcadeCarController car)
        {
            for (var i = 0; i < racers.Count; i++)
                if (racers[i].Car == car) return racers[i];
            return null;
        }

        private RacerRuntime FindRuntime(string racerId)
        {
            if (string.IsNullOrWhiteSpace(racerId)) return null;
            for (var i = 0; i < racers.Count; i++)
                if (StringComparer.Ordinal.Equals(racers[i].RacerId, racerId)) return racers[i];
            return null;
        }

        private void SetPausedInternal(bool paused)
        {
            if (IsPaused == paused && Mathf.Approximately(Time.timeScale, paused ? 0f : 1f)) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            PauseChanged?.Invoke(paused);
        }

        private void UnsubscribeRound()
        {
            if (round == null) return;
            round.RaceStarted -= OnRoundRaceStarted;
            round.ResultsReady -= OnRoundResultsReady;
            round.RoundReset -= OnRoundReset;
        }

        private void OnDestroy()
        {
            aiDecisionRankedSnapshot = null;
            ResetPowerUpDriveModifiers();
            UnsubscribeRound();
            if (IsPaused)
            {
                IsPaused = false;
                Time.timeScale = 1f;
                PauseChanged?.Invoke(false);
            }
        }
    }
}
