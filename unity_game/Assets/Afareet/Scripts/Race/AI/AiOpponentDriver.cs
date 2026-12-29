using System;
using System.Collections.Generic;
using Afareet.Vehicle;
using UnityEngine;

namespace Afareet.Race.AI
{
    /// <summary>How the adapter classifies a sensed collider.</summary>
    public enum AiObstacleKind
    {
        Ignore = 0,
        /// <summary>Another racer (rival or player): overtake/block logic.</summary>
        Rival = 1,
        /// <summary>Ambient traffic: avoidance logic.</summary>
        Traffic = 2
    }

    /// <summary>
    /// Thin Unity adapter between the pure AiDriverBrain and the existing
    /// vehicle/race contracts. It is a drop-in alternative to AiRacer:
    ///
    ///   ai.gameObject.AddComponent&lt;AiOpponentDriver&gt;()
    ///       .Configure(track.Waypoints, i, definition.RivalPaceScale);
    ///
    /// or, with full stage/personality wiring:
    ///
    ///   driver.Configure(track.Waypoints, i, stageId,
    ///       AiDifficulty.FromStageDifficulty(definition.Difficulty));
    ///   driver.NotifyGreenLight(); // from the round controller
    ///
    /// Do NOT run AiRacer and AiOpponentDriver on the same car: both call
    /// ArcadeCarController.SetAiInput every FixedUpdate. Final
    /// integration wiring: bootstrap creates this driver (not AiRacer)
    /// for production rivals; RaceDirector feeds pace/behind gaps,
    /// notifies green light on release, disables on freeze, polls
    /// <see cref="ResetRecommended"/> into RivalResetController, and
    /// binds the power-up runtime. AiRacer remains only as a fallback
    /// for tests/legacy scenes. This component never teleports itself.
    /// </summary>
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class AiOpponentDriver : MonoBehaviour
    {
        private readonly RaycastHit[] senseHits = new RaycastHit[10];
        private IReadOnlyList<Transform> waypoints;
        private ArcadeCarController car;
        private AiDriverBrain brain;
        private RacingLineData racingLine;
        private int waypointIndex;
        private float paceGapMeters;
        private float elapsedSeconds;
        private float secondsSinceGreen = -1f;
        private bool awaitingGreen;
        private float stuckSeconds;
        private float distanceFromStartMeters;
        private float behindGapMeters = float.PositiveInfinity;
        private float behindLateralMeters;
        private float behindGapFedAtSeconds = -10f;
        private float resetCooldownUntilSeconds;
        private RacerCheckpointTracker checkpoints;
        private RivalResetController resetController;
        private RaceDirector powerUpDirector;
        private string powerUpRacerId;

        /// <summary>Optional obstacle classifier override. Default: any
        /// ArcadeCarController root is a Rival; any other rigidbody is
        /// Traffic; static geometry is ignored.</summary>
        public Func<Collider, AiObstacleKind> ObstacleClassifier { get; set; }

        public int NavigationWaypointIndex => waypointIndex;
        public float CurrentPace => brain?.CurrentPaceCeiling ?? 0.85f;
        public AiManoeuvre CurrentManoeuvre { get; private set; } = AiManoeuvre.Cruise;
        public bool ResetRecommended { get; private set; }
        public AiDriverBrain Brain => brain;
        public string PowerUpRacerId => powerUpRacerId;
        public bool HasPowerUpRuntimeBinding =>
            powerUpDirector != null && !string.IsNullOrWhiteSpace(powerUpRacerId);

        /// <summary>Drop-in overload matching AiRacer.Configure(path, index, paceScale).
        /// Stage defaults to Cairo Night geometry with the caller's pace scale;
        /// green light is assumed already given (existing flow enables the
        /// component when racing starts).</summary>
        public void Configure(IReadOnlyList<Transform> path, int rivalIndex, float paceScale)
        {
            var stage = StageAiProfile.ForStageId(StageAiProfile.CairoNightId)
                .WithPaceScale(paceScale);
            ConfigureInternal(path, rivalIndex, stage,
                AiDifficultyTier.Club, awaitGreen: false);
        }

        /// <summary>Full wiring: stage profile by id, explicit tier, and
        /// optional grid hold until NotifyGreenLight().</summary>
        public void Configure(
            IReadOnlyList<Transform> path, int rivalIndex, string stageId,
            AiDifficultyTier tier, bool awaitGreen = true, int seed = 17011)
        {
            ConfigureInternal(path, rivalIndex,
                StageAiProfile.ForStageId(stageId), tier, awaitGreen, seed);
        }

        /// <summary>Full wiring with an explicit pace scale: bootstrap
        /// passes StageRegistry.RivalPaceScale x mode RivalPaceScale so
        /// the registry stays the single source of truth (StageAiProfile
        /// keeps only geometry/traffic/mistake tuning per stage).</summary>
        public void Configure(
            IReadOnlyList<Transform> path, int rivalIndex, string stageId,
            AiDifficultyTier tier, float paceScale, bool awaitGreen = true,
            int seed = 17011)
        {
            ConfigureInternal(path, rivalIndex,
                StageAiProfile.ForStageId(stageId).WithPaceScale(paceScale),
                tier, awaitGreen, seed);
        }

        private void ConfigureInternal(
            IReadOnlyList<Transform> path, int rivalIndex,
            StageAiProfile stage, AiDifficultyTier tier,
            bool awaitGreen, int seed = 17011)
        {
            RacingLineLookahead.ValidatePath(path);
            waypoints = path;
            paceGapMeters = 0f;
            behindGapMeters = float.PositiveInfinity;
            behindGapFedAtSeconds = -10f;
            resetCooldownUntilSeconds = 0f;
            ResetRecommended = false;
            elapsedSeconds = 0f;
            stuckSeconds = 0f;
            distanceFromStartMeters = 0f;
            awaitingGreen = awaitGreen;
            secondsSinceGreen = awaitGreen ? -1f : 3f;

            brain = new AiDriverBrain(
                seed + rivalIndex * 7919, rivalIndex, rivalIndex + 1,
                AiPersonality.ForRivalSlot(rivalIndex, seed),
                AiDifficulty.For(tier), stage);

            var centerline = new AiVec2[path.Count];
            for (var i = 0; i < path.Count; i++)
            {
                var p = path[i].position;
                centerline[i] = new AiVec2(p.x, p.z);
            }
            racingLine = RacingLineBuilder.BuildFor(centerline, stage, brain.Personality);
            SynchronizeNavigation(path.Count - rivalIndex * 2);
        }

        /// <summary>Race-progress gap to the player in metres (+ = ahead),
        /// same contract as AiRacer.SetPaceGapMeters.</summary>
        public void SetPaceGapMeters(float gapMeters) => paceGapMeters = gapMeters;

        /// <summary>Nearest chaser behind (progress gap + absolute track
        /// lateral), fed by RaceDirector at 4 Hz for blocking. Stale
        /// feeds (&gt;1 s) expire so blocking never acts on old data.</summary>
        public void SetBehindGapMeters(float gapMeters, float lateralMeters)
        {
            behindGapMeters = gapMeters;
            behindLateralMeters = lateralMeters;
            behindGapFedAtSeconds = elapsedSeconds;
        }

        /// <summary>Re-arm the grid hold for a restart: green-light ramp,
        /// first-corner caution and gap feeds reset; elapsed time stays
        /// monotonic so the deterministic mistake schedule never replays.</summary>
        public void ArmForGreenLight()
        {
            if (brain == null) return;
            awaitingGreen = true;
            secondsSinceGreen = -1f;
            stuckSeconds = 0f;
            distanceFromStartMeters = 0f;
            paceGapMeters = 0f;
            behindGapMeters = float.PositiveInfinity;
            ResetRecommended = false;
            brain.ResetForRestart();
        }

        /// <summary>Reset latch + 6 s cooldown: RaceDirector polls this
        /// and hands the car to RivalResetController.RequestReset().</summary>
        public bool ConsumeResetRecommendation()
        {
            if (!ResetRecommended || elapsedSeconds < resetCooldownUntilSeconds)
                return false;
            ResetRecommended = false;
            resetCooldownUntilSeconds = elapsedSeconds + 6f;
            stuckSeconds = 0f;
            return true;
        }

        // Power-up binding ported from AiRacer (same signatures) so
        // brain-driven rivals keep using power-ups.
        public void BindPowerUpRuntime(RaceDirector director, string racerId)
        {
            if (director == null) throw new ArgumentNullException(nameof(director));
            powerUpDirector = director;
            powerUpRacerId = PowerUpRaceRuntime.ValidateRacerId(racerId, nameof(racerId));
        }

        internal AiPowerUpExecutionResult EvaluateBoundPowerUpDecision()
        {
            if (!HasPowerUpRuntimeBinding || !isActiveAndEnabled) return null;
            return powerUpDirector.ExecuteBoundAiPowerUp(powerUpRacerId);
        }

        public void NotifyGreenLight()
        {
            awaitingGreen = false;
            if (secondsSinceGreen < 0f) secondsSinceGreen = 0f;
        }

        public void SynchronizeNavigation(int nextWaypointIndex)
        {
            if (waypoints == null || waypoints.Count == 0) return;
            waypointIndex = AiMath.WrapIndex(nextWaypointIndex, waypoints.Count);
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
        }

        private void OnEnable()
        {
            // Navigation must resync after RivalResetController teleports
            // and on release (checkpoint tracker may postdate Configure).
            if (checkpoints == null)
                checkpoints = GetComponent<RacerCheckpointTracker>();
            var currentReset = GetComponent<RivalResetController>();
            if (currentReset != resetController)
            {
                if (resetController != null)
                    resetController.RivalReset -= OnRivalReset;
                resetController = currentReset;
                if (resetController != null)
                    resetController.RivalReset += OnRivalReset;
            }
            if (checkpoints != null && checkpoints.IsConfigured)
                SynchronizeNavigation(checkpoints.ExpectedCheckpointIndex);
        }

        private void OnDisable()
        {
            if (resetController != null)
                resetController.RivalReset -= OnRivalReset;
            resetController = null;
        }

        private void OnRivalReset(int resetWaypointIndex)
        {
            if (checkpoints != null && checkpoints.IsConfigured)
                SynchronizeNavigation(checkpoints.ExpectedCheckpointIndex);
            else
                SynchronizeNavigation(resetWaypointIndex + 1);
        }

        private void FixedUpdate()
        {
            if (waypoints == null || waypoints.Count < 3 || brain == null || car == null)
                return;

            var dt = Time.fixedDeltaTime;
            elapsedSeconds += dt;
            if (!awaitingGreen) secondsSinceGreen += dt;
            distanceFromStartMeters += Mathf.Abs(car.SpeedKph) / 3.6f * dt;
            stuckSeconds = Mathf.Abs(car.SpeedKph) < 3f && secondsSinceGreen > 2f
                ? stuckSeconds + dt
                : 0f;

            var sample = racingLine.SampleAt(waypointIndex);
            var ownLateral = OwnLateralMeters();
            var perception = Sense(ownLateral, sample);

            var command = brain.Step(new AiBrainInput(
                elapsedSeconds,
                awaitingGreen ? -1f : secondsSinceGreen,
                distanceFromStartMeters,
                firstCornerDistanceMeters: 120f,
                paceGapMeters,
                racingLine.TargetSpeedKphAt(waypointIndex),
                HeadingErrorDegrees(),
                stuckSeconds,
                car.NitroEnergy,
                perception), dt);

            CurrentManoeuvre = command.Manoeuvre;
            ResetRecommended = command.RecommendReset;

            // Aim at the waypoint displaced by the brain's lateral target.
            var target = waypoints[waypointIndex];
            var aimPosition = target.position + target.right * command.TargetLateralMeters;
            var local = transform.InverseTransformPoint(aimPosition);
            var steer = Mathf.Clamp(
                local.x / Mathf.Max(2f, local.magnitude * 0.28f) + command.SteerBias,
                -1f, 1f);

            car.SetAiInput(
                command.Throttle01, steer,
                command.DriftSuggested, command.Nitro,
                command.Brake01 > 0.08f);

            var checkpointLocal = transform.InverseTransformPoint(
                waypoints[waypointIndex].position);
            if (checkpointLocal.magnitude < 9f)
                waypointIndex = (waypointIndex + 1) % waypoints.Count;
        }

        private float OwnLateralMeters()
        {
            var waypoint = waypoints[waypointIndex];
            return Vector3.Dot(transform.position - waypoint.position, waypoint.right);
        }

        private float HeadingErrorDegrees()
        {
            var waypoint = waypoints[waypointIndex];
            var forward = transform.forward;
            forward.y = 0f;
            var trackForward = waypoint.forward;
            trackForward.y = 0f;
            if (forward.sqrMagnitude < 0.001f || trackForward.sqrMagnitude < 0.001f)
                return 0f;
            return Vector3.Angle(forward.normalized, trackForward.normalized);
        }

        private AiPerception Sense(float ownLateral, CenterlineSample sample)
        {
            var usable = racingLine.UsableHalfWidthMeters;
            var rivalGap = float.PositiveInfinity;
            var rivalLateral = 0f;
            var rivalSpeed = 0f;
            var trafficGap = float.PositiveInfinity;
            var trafficLateral = 0f;
            var trafficSpeed = 0f;
            var leftClearance = 1f;
            var rightClearance = 1f;

            var count = Physics.SphereCastNonAlloc(
                transform.position + Vector3.up * 0.55f,
                0.9f, transform.forward, senseHits, 34f,
                ~0, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < count; i++)
            {
                var hit = senseHits[i];
                if (hit.collider == null ||
                    hit.collider.transform.root == transform.root)
                    continue;

                var kind = Classify(hit.collider);
                if (kind == AiObstacleKind.Ignore) continue;

                var localHit = transform.InverseTransformPoint(hit.point);
                var obstacleLateral = ownLateral + localHit.x;
                var obstacleSpeed = 0f;
                var otherCar = hit.collider.transform.root
                    .GetComponent<ArcadeCarController>();
                if (otherCar != null) obstacleSpeed = Mathf.Abs(otherCar.SpeedKph);
                else if (hit.rigidbody != null)
                    obstacleSpeed = hit.rigidbody.linearVelocity.magnitude * 3.6f;

                if (kind == AiObstacleKind.Rival && hit.distance < rivalGap)
                {
                    rivalGap = hit.distance;
                    rivalLateral = obstacleLateral;
                    rivalSpeed = obstacleSpeed;
                }
                else if (kind == AiObstacleKind.Traffic && hit.distance < trafficGap)
                {
                    trafficGap = hit.distance;
                    trafficLateral = obstacleLateral;
                    trafficSpeed = obstacleSpeed;
                }

                // A close obstacle on one side reduces that side's clearance.
                if (hit.distance < 12f)
                {
                    var blockage = 1f - hit.distance / 12f;
                    if (localHit.x < 0f) leftClearance = Mathf.Min(leftClearance, 1f - blockage);
                    else rightClearance = Mathf.Min(rightClearance, 1f - blockage);
                }
            }

            // Road-edge clearance: near a wall, that side is not a pass lane.
            leftClearance = Mathf.Min(leftClearance,
                AiMath.Clamp01((ownLateral + usable) / 3f));
            rightClearance = Mathf.Min(rightClearance,
                AiMath.Clamp01((usable - ownLateral) / 3f));

            return new AiPerception(
                Mathf.Abs(car.SpeedKph), ownLateral,
                racingLine.OffsetAt(waypointIndex), usable,
                rivalGap, rivalLateral, rivalSpeed,
                trafficGap, trafficLateral, trafficSpeed,
                // Behind gap fed by RaceDirector ranking data (4 Hz);
                // expires after 1 s so blocking never uses stale data.
                elapsedSeconds - behindGapFedAtSeconds <= 1f
                    ? behindGapMeters
                    : float.PositiveInfinity,
                behindLateralMeters,
                leftClearance, rightClearance,
                sample.Severity01);
        }

        private AiObstacleKind Classify(Collider collider)
        {
            if (ObstacleClassifier != null) return ObstacleClassifier(collider);
            if (collider.transform.root.GetComponent<ArcadeCarController>() != null)
                return AiObstacleKind.Rival;
            return collider.attachedRigidbody != null
                ? AiObstacleKind.Traffic
                : AiObstacleKind.Ignore;
        }
    }
}
