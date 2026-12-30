using System.Collections.Generic;
using Afareet.Vehicle;
using UnityEngine;

namespace Afareet.Race
{
    [RequireComponent(typeof(ArcadeCarController))]
    public sealed class AiRacer : MonoBehaviour
    {
        private readonly RaycastHit[] avoidanceHits = new RaycastHit[6];
        private IReadOnlyList<Transform> waypoints;
        private ArcadeCarController car;
        private RacerCheckpointTracker checkpoints;
        private RivalResetController resetController;
        private RaceDirector powerUpDirector;
        private string powerUpRacerId;
        private int waypointIndex;
        private int rivalIndex;
        private float paceGapMeters;
        private float paceScale = 1f;
        private float skill;
        private float laneBias;
        private float aggression;
        private float overtakeSide;

        public string PowerUpRacerId => powerUpRacerId;
        public bool HasPowerUpRuntimeBinding => powerUpDirector != null && !string.IsNullOrWhiteSpace(powerUpRacerId);
        public int NavigationWaypointIndex => waypointIndex;

        public void Configure(IReadOnlyList<Transform> path, int rivalIndex) =>
            Configure(path, rivalIndex, 1f);

        /// <summary>
        /// Stage-aware configure: paceScale is the selected stage's
        /// RivalPaceScale (difficulty). It lifts both throttle demand
        /// (skill) and the enforceable pace ceiling (CurrentPace).
        /// </summary>
        public void Configure(IReadOnlyList<Transform> path, int rivalIndex, float paceScale)
        {
            RacingLineLookahead.ValidatePath(path);
            waypoints = path;
            this.rivalIndex = rivalIndex;
            this.paceScale = paceScale;
            paceGapMeters = 0f;
            var random = new System.Random(17011 + rivalIndex * 7919);
            aggression = Mathf.Lerp(.68f, .96f, (float)random.NextDouble());
            laneBias = Mathf.Lerp(-1.15f, 1.15f, (float)random.NextDouble());
            overtakeSide = random.Next(0, 2) == 0 ? -1f : 1f;
            // Base throttle demand; the enforceable pace ceiling lives in
            // RivalPacePolicy (0.80/0.85/0.89 by slot) so no rival matches a
            // full-throttle player.
            skill = RivalPacePolicy.ScaledBasePace(rivalIndex, paceScale);
            SynchronizeNavigation(path.Count - rivalIndex * 2);
            // G95 visual hook only: dress the rival at spawn so the
            // first frame is the sculpted concept car, not the slab
            // the periodic RivalVariantPass scan would fix later.
            RivalVariantPass.EnsureInstalled(gameObject, rivalIndex);
        }

        /// <summary>Race-progress gap to the player in metres (+ = ahead), fed by RaceDirector for rubber-banding.</summary>
        public void SetPaceGapMeters(float gapMeters) => paceGapMeters = gapMeters;

        public float CurrentPace =>
            RivalPacePolicy.EffectivePace(rivalIndex, paceGapMeters, paceScale);

        public void SynchronizeNavigation(int nextWaypointIndex)
        {
            if (waypoints == null || waypoints.Count == 0)
                return;

            waypointIndex = Wrap(nextWaypointIndex, waypoints.Count);
        }

        public void BindPowerUpRuntime(RaceDirector director, string racerId)
        {
            if (director == null) throw new System.ArgumentNullException(nameof(director));
            powerUpDirector = director;
            powerUpRacerId = PowerUpRaceRuntime.ValidateRacerId(racerId, nameof(racerId));
        }

        internal AiPowerUpExecutionResult EvaluateBoundPowerUpDecision()
        {
            if (!HasPowerUpRuntimeBinding || !isActiveAndEnabled) return null;
            return powerUpDirector.ExecuteBoundAiPowerUp(powerUpRacerId);
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
        }

        private void OnEnable()
        {
            BindRaceProgressRuntime();
            SynchronizeWithCheckpointProgress();
        }

        private void OnDisable()
        {
            UnbindResetController();
        }

        private void FixedUpdate()
        {
            if (waypoints == null || waypoints.Count < 3) return;

            var pace = CurrentPace;
            var racingPlan = RacingLineLookahead.PlanPrevalidated(
                waypoints, waypointIndex, Mathf.Abs(car.SpeedKph), 3, pace);
            var target = waypoints[racingPlan.AimWaypointIndex];
            var targetPosition = target.position + target.right * laneBias;
            var local = transform.InverseTransformPoint(targetPosition);
            var steer = Mathf.Clamp(local.x / Mathf.Max(2f, local.magnitude * .28f), -1f, 1f);

            var avoidance = ComputeAvoidance(out var carAhead, out var nearestCarDistance);
            steer = Mathf.Clamp(steer + avoidance, -1f, 1f);

            var brakeStrength = racingPlan.SpeedPlan.Brake01;
            var throttle = Mathf.Lerp(skill, .12f, brakeStrength);
            if (carAhead && nearestCarDistance < 3.5f)
            {
                throttle *= .68f;
                brakeStrength = Mathf.Max(brakeStrength, .22f);
            }
            else if (carAhead)
            {
                throttle = Mathf.Min(1f, throttle + aggression * .08f);
            }
            throttle = RivalPacePolicy.CapThrottle(throttle, pace);

            var corner = Mathf.Max(racingPlan.SpeedPlan.Severity01, Mathf.Abs(steer));
            var drift = corner > .48f && car.SpeedKph > 65f;
            var nitro = paceGapMeters < 45f &&
                        racingPlan.UseNitro &&
                        Mathf.Abs(steer) < .22f &&
                        car.NitroEnergy > .35f &&
                        (!carAhead || nearestCarDistance > 4.5f);
            var brake = brakeStrength > .08f;
            car.SetAiInput(throttle, steer, drift, nitro, brake);

            var checkpointLocal = transform.InverseTransformPoint(waypoints[waypointIndex].position);
            if (checkpointLocal.magnitude < 9f)
                waypointIndex = (waypointIndex + 1) % waypoints.Count;
        }

        private void BindRaceProgressRuntime()
        {
            if (checkpoints == null)
                checkpoints = GetComponent<RacerCheckpointTracker>();

            var currentResetController = GetComponent<RivalResetController>();
            if (currentResetController == resetController)
                return;

            UnbindResetController();
            resetController = currentResetController;
            if (resetController != null)
                resetController.RivalReset += OnRivalReset;
        }

        private void SynchronizeWithCheckpointProgress()
        {
            if (checkpoints == null || !checkpoints.IsConfigured)
                return;

            SynchronizeNavigation(checkpoints.ExpectedCheckpointIndex);
        }

        private void OnRivalReset(int resetWaypointIndex)
        {
            if (checkpoints != null && checkpoints.IsConfigured)
            {
                SynchronizeWithCheckpointProgress();
                return;
            }

            SynchronizeNavigation(resetWaypointIndex + 1);
        }

        private void UnbindResetController()
        {
            if (resetController != null)
                resetController.RivalReset -= OnRivalReset;
            resetController = null;
        }

        private float ComputeAvoidance(out bool carAhead, out float nearestCarDistance)
        {
            carAhead = false;
            nearestCarDistance = float.MaxValue;
            var count = Physics.SphereCastNonAlloc(
                transform.position + Vector3.up * .55f,
                .78f,
                transform.forward,
                avoidanceHits,
                8f,
                ~0,
                QueryTriggerInteraction.Ignore
            );

            var avoidance = 0f;
            for (var i = 0; i < count; i++)
            {
                var hit = avoidanceHits[i];
                if (hit.collider == null || hit.collider.transform.root == transform.root) continue;
                var otherCar = hit.collider.transform.root.GetComponent<ArcadeCarController>();
                if (otherCar == null) continue;

                carAhead = true;
                nearestCarDistance = Mathf.Min(nearestCarDistance, hit.distance);
                var localHit = transform.InverseTransformPoint(hit.point);
                var side = Mathf.Abs(localHit.x) < .2f ? overtakeSide : -Mathf.Sign(localHit.x);
                var proximity = 1f - Mathf.Clamp01(hit.distance / 8f);
                avoidance += side * proximity * Mathf.Lerp(.34f, .68f, aggression);
            }

            return Mathf.Clamp(avoidance, -.7f, .7f);
        }

        private static int Wrap(int index, int count)
        {
            var value = index % count;
            return value < 0 ? value + count : value;
        }
    }
}
