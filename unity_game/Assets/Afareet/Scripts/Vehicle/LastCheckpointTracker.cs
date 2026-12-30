using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle
{
    public sealed class LastCheckpointTracker : MonoBehaviour
    {
        private const float MaximumCaptureDistanceSqr = 196f;
        private const float MinimumForwardAlignment = 0.15f;

        private readonly List<Transform> waypoints = new();
        private Transform lastCheckpoint;
        private Transform respawnCandidate;
        private int lastCheckpointIndex = -1;
        private int startupFallbackBaselineIndex = -1;
        private float nextSample;
        private float nextDiscoverScan;
        private bool hasValidatedRaceCheckpointFeed;

        public bool HasCheckpoint => lastCheckpoint != null;
        public int LastCheckpointIndex => lastCheckpointIndex;
        public int StartupFallbackBaselineIndex => startupFallbackBaselineIndex;
        public bool HasValidatedRaceCheckpointFeed => hasValidatedRaceCheckpointFeed;
        public Vector3 Position => lastCheckpoint == null ? transform.position : lastCheckpoint.position;
        public Quaternion Rotation => lastCheckpoint == null ? transform.rotation : lastCheckpoint.rotation;
        public Vector3 RecoveryPosition => lastCheckpoint == null
            ? transform.position + Vector3.up * VehicleRecoveryPolicy.RecoveryUpOffsetMeters
            : VehicleRecoveryPolicy.SafeRecoveryPosition(lastCheckpoint.position, lastCheckpoint.rotation);

        /// <summary>
        /// Nearest track point inside the ordered-advance window from the
        /// current baseline (validated checkpoint, or startup baseline).
        /// Sampled continuously so respawn can use the nearest legal track
        /// point instead of always rewinding to the last checkpoint; the
        /// window guard means it can never skip ahead in a chicane.
        /// </summary>
        public bool HasRespawnCandidate => respawnCandidate != null;
        public bool RespawnCandidateAdvanceAllowed => respawnCandidate != null;
        public Vector3 RespawnCandidatePosition =>
            respawnCandidate == null ? transform.position : respawnCandidate.position;
        public Quaternion RespawnCandidateRotation =>
            respawnCandidate == null ? transform.rotation : respawnCandidate.rotation;
        public Vector3 RespawnCandidateRecoveryPosition => respawnCandidate == null
            ? RecoveryPosition
            : VehicleRecoveryPolicy.SafeRecoveryPosition(
                respawnCandidate.position, respawnCandidate.rotation);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<Installer>() != null) return;
            var host = new GameObject("AFAREET LAST CHECKPOINT INSTALLER");
            DontDestroyOnLoad(host);
            host.AddComponent<Installer>();
        }

        public void AcceptValidatedRaceCheckpoint(int checkpointIndex, Transform checkpoint)
        {
            if (checkpointIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(checkpointIndex));
            if (checkpoint == null)
                throw new ArgumentNullException(nameof(checkpoint));

            lastCheckpoint = checkpoint;
            lastCheckpointIndex = checkpointIndex;
            hasValidatedRaceCheckpointFeed = true;
        }

        public void ResetValidatedRaceProgress(int firstExpectedCheckpointIndex = 0)
        {
            if (firstExpectedCheckpointIndex < 0)
                throw new ArgumentOutOfRangeException(nameof(firstExpectedCheckpointIndex));

            lastCheckpoint = null;
            respawnCandidate = null;
            lastCheckpointIndex = -1;
            startupFallbackBaselineIndex = firstExpectedCheckpointIndex;
            hasValidatedRaceCheckpointFeed = false;
            nextSample = 0f;
        }

        private void Update()
        {
            // The ordered Race checkpoint feed is the authoritative progress
            // source. Nearest-waypoint sampling now only maintains the
            // respawn candidate inside the ordered-advance window from the
            // current baseline; before the first accepted checkpoint it also
            // seeds the fallback checkpoint, as before.
            if (waypoints.Count == 0)
            {
                if (Time.unscaledTime < nextDiscoverScan) return;
                nextDiscoverScan = Time.unscaledTime + 0.5f;
                DiscoverWaypoints();
            }
            if (waypoints.Count == 0 || Time.time < nextSample) return;
            nextSample = Time.time + .25f;
            if (Vector3.Dot(transform.up, Vector3.up) < .55f) return;

            // Baseline stays fixed until the ordered system advances it: a
            // series of spatially-near samples must not creep four points at
            // a time through a folded/chicane section to an unrelated sector.
            var baselineIndex = hasValidatedRaceCheckpointFeed
                ? lastCheckpointIndex
                : startupFallbackBaselineIndex;
            if (baselineIndex < 0 || baselineIndex >= waypoints.Count)
                return;

            Transform nearest = null;
            var nearestIndex = -1;
            var nearestDistance = float.MaxValue;
            for (var index = 0; index < waypoints.Count; index++)
            {
                if (!VehicleRecoveryPolicy.IsRecoveryCheckpointAdvanceAllowed(
                        baselineIndex,
                        index,
                        waypoints.Count))
                    continue;

                var waypoint = waypoints[index];
                if (Vector3.Dot(transform.forward, waypoint.forward) < MinimumForwardAlignment)
                    continue;

                var distance = (waypoint.position - transform.position).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearest = waypoint;
                nearestIndex = index;
                nearestDistance = distance;
            }

            respawnCandidate = nearest != null && nearestDistance <= MaximumCaptureDistanceSqr
                ? nearest
                : null;

            if (!hasValidatedRaceCheckpointFeed && respawnCandidate != null)
            {
                lastCheckpoint = nearest;
                lastCheckpointIndex = nearestIndex;
            }
        }

        private void DiscoverWaypoints()
        {
            for (var i = 0; i < 256; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null)
                {
                    if (i > 0) break;
                    continue;
                }
                waypoints.Add(waypoint.transform);
            }
        }

        private sealed class Installer : MonoBehaviour
        {
            private float nextScan;

            private void Update()
            {
                // Persistent + throttled: the hero (and its tracker) is
                // destroyed and rebuilt on every stage change, so each
                // new hero needs a tracker or recovery loses its source.
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero == null) return;
                if (hero.GetComponent<LastCheckpointTracker>() == null)
                    hero.AddComponent<LastCheckpointTracker>();
            }
        }
    }
}
