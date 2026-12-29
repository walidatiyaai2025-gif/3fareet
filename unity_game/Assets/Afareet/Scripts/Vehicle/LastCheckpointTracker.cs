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
        private int lastCheckpointIndex = -1;
        private int startupFallbackBaselineIndex = -1;
        private float nextSample;
        private float nextDiscoverScan;
        private bool hasValidatedRaceCheckpointFeed;
        private float wrongWaySeconds;
        private bool isWrongWay;
        private Rigidbody cachedBody;

        public bool HasCheckpoint => lastCheckpoint != null;
        public int LastCheckpointIndex => lastCheckpointIndex;
        public int StartupFallbackBaselineIndex => startupFallbackBaselineIndex;
        public bool HasValidatedRaceCheckpointFeed => hasValidatedRaceCheckpointFeed;
        public Vector3 Position => lastCheckpoint == null ? transform.position : lastCheckpoint.position;
        // Upright recovery facing even if the checkpoint transform is
        // banked/tilted; see VehicleRecoveryPolicy.SafeRecoveryRotation.
        public Quaternion Rotation => lastCheckpoint == null
            ? VehicleRecoveryPolicy.SafeRecoveryRotation(transform.rotation)
            : VehicleRecoveryPolicy.SafeRecoveryRotation(lastCheckpoint.rotation);

        /// <summary>Wrong-way indicator hook (vehicle-local). The HUD
        /// already shows wrong-way via RaceDirector; this event lets
        /// HUD/audio bind to the hero directly if desired.</summary>
        public bool IsWrongWay => isWrongWay;
        public event Action<bool> WrongWayChanged;
        public Vector3 RecoveryPosition => lastCheckpoint == null
            ? transform.position + Vector3.up * VehicleRecoveryPolicy.RecoveryUpOffsetMeters
            : VehicleRecoveryPolicy.SafeRecoveryPosition(lastCheckpoint.position, lastCheckpoint.rotation);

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
            lastCheckpointIndex = -1;
            startupFallbackBaselineIndex = firstExpectedCheckpointIndex;
            hasValidatedRaceCheckpointFeed = false;
            nextSample = 0f;
            wrongWaySeconds = 0f;
            SetWrongWay(false);
        }

        private void Update()
        {
            UpdateWrongWay();

            // Once the ordered Race checkpoint system has supplied a checkpoint, it is the
            // authoritative recovery source. Nearest-waypoint sampling remains only a startup
            // fallback before the first accepted checkpoint (and after a race restart reset).
            if (hasValidatedRaceCheckpointFeed) return;

            if (waypoints.Count == 0)
            {
                if (Time.unscaledTime < nextDiscoverScan) return;
                nextDiscoverScan = Time.unscaledTime + 0.5f;
                DiscoverWaypoints();
            }
            if (waypoints.Count == 0 || Time.time < nextSample) return;
            nextSample = Time.time + .25f;
            if (Vector3.Dot(transform.up, Vector3.up) < .55f) return;

            // Do not sample at all until the race system supplies its ordered baseline. More
            // importantly, keep that baseline fixed before the first accepted checkpoint: a
            // series of spatially-near samples must not creep four points at a time through a
            // folded/chicane section and eventually jump to an unrelated sector.
            if (startupFallbackBaselineIndex < 0 || startupFallbackBaselineIndex >= waypoints.Count)
                return;

            Transform nearest = null;
            var nearestIndex = -1;
            var nearestDistance = float.MaxValue;
            for (var index = 0; index < waypoints.Count; index++)
            {
                if (!VehicleRecoveryPolicy.IsRecoveryCheckpointAdvanceAllowed(
                        startupFallbackBaselineIndex,
                        index,
                        waypoints.Count))
                    continue;

                var waypoint = waypoints[index];
                if (waypoint == null) continue;
                if (Vector3.Dot(transform.forward, waypoint.forward) < MinimumForwardAlignment)
                    continue;

                var distance = (waypoint.position - transform.position).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearest = waypoint;
                nearestIndex = index;
                nearestDistance = distance;
            }

            if (nearest != null && nearestDistance <= MaximumCaptureDistanceSqr)
            {
                lastCheckpoint = nearest;
                lastCheckpointIndex = nearestIndex;
            }
        }

        private void UpdateWrongWay()
        {
            // Route direction from the last checkpoint's facing; without
            // one there is no trustworthy route direction yet.
            if (cachedBody == null) cachedBody = GetComponent<Rigidbody>();
            var body = cachedBody;
            if (lastCheckpoint == null || body == null)
            {
                wrongWaySeconds = 0f;
                SetWrongWay(false);
                return;
            }
            var velocity = body.linearVelocity;
            var route = lastCheckpoint.forward;
            var wrongWay = VehicleRecoveryPolicy.IsWrongWay(
                velocity.x, velocity.z, route.x, route.z);
            wrongWaySeconds = VehicleRecoveryPolicy.AdvanceWrongWayTimer(
                wrongWaySeconds, wrongWay, Time.deltaTime);
            SetWrongWay(VehicleRecoveryPolicy.ShouldShowWrongWay(wrongWaySeconds));
        }

        private void SetWrongWay(bool value)
        {
            if (isWrongWay == value) return;
            isWrongWay = value;
            WrongWayChanged?.Invoke(value);
        }

        private void DiscoverWaypoints()
        {
            // Index-aligned with checkpoint indices: a missing
            // "Waypoint 00" must not shift every later index by one
            // (the old scan skipped it and misaligned the baseline).
            waypoints.Clear();
            var lastFound = -1;
            var consecutiveMisses = 0;
            for (var i = 0; i < 256; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                waypoints.Add(waypoint != null ? waypoint.transform : null);
                if (waypoint != null)
                {
                    lastFound = i;
                    consecutiveMisses = 0;
                }
                else if (++consecutiveMisses >= 16)
                {
                    // Contiguous authored route: 16 misses in a row is
                    // the end (or no route yet); don't Find() 256 names.
                    break;
                }
            }
            if (lastFound < 0)
            {
                waypoints.Clear();
                return;
            }
            waypoints.RemoveRange(lastFound + 1, waypoints.Count - lastFound - 1);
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
