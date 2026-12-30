using System;
using Afareet.Vehicle;
using UnityEngine;

namespace Afareet.Race
{
    public enum OneLapRacePhase
    {
        Ready,
        Racing,
        Finished
    }

    public sealed class OneLapRaceState
    {
        public int CheckpointCount { get; }
        /// <summary>Laps required to finish (1 = original one-lap race;
        /// Circuit/Elimination modes pass 3).</summary>
        public int TotalLaps { get; }
        public OneLapRacePhase Phase { get; private set; } = OneLapRacePhase.Ready;
        public int AcceptedCheckpointsThisLap { get; private set; }
        public int ExpectedCheckpointIndex { get; private set; } = 1;
        public int CompletedLaps { get; private set; }
        public float ElapsedTime { get; private set; }
        public float FinishTime { get; private set; } = -1f;
        public bool IsStarted => Phase != OneLapRacePhase.Ready;
        public bool IsFinished => Phase == OneLapRacePhase.Finished;

        public OneLapRaceState(int checkpointCount, int totalLaps = 1)
        {
            if (checkpointCount < 2)
                throw new ArgumentOutOfRangeException(nameof(checkpointCount));
            if (totalLaps < 1)
                throw new ArgumentOutOfRangeException(nameof(totalLaps));
            CheckpointCount = checkpointCount;
            TotalLaps = totalLaps;
        }

        public void StartRace()
        {
            if (Phase != OneLapRacePhase.Ready)
                throw new InvalidOperationException("The one-lap race has already started.");
            Phase = OneLapRacePhase.Racing;
            AcceptedCheckpointsThisLap = 0;
            // Racers start on checkpoint 0, so the first checkpoint that can
            // advance the lap is checkpoint 1 and checkpoint 0 is the finish.
            ExpectedCheckpointIndex = 1 % CheckpointCount;
            CompletedLaps = 0;
            ElapsedTime = 0f;
            FinishTime = -1f;
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (Phase == OneLapRacePhase.Racing)
                ElapsedTime += deltaTime;
        }

        public bool NotifyAcceptedCheckpoint(int checkpointIndex)
        {
            if (checkpointIndex < 0 || checkpointIndex >= CheckpointCount)
                throw new ArgumentOutOfRangeException(nameof(checkpointIndex));
            if (Phase != OneLapRacePhase.Racing)
                return false;

            // Defense in depth (URAC-002/003): the checkpoint validator is the
            // primary ordering gate, but the lap state must never count a
            // duplicate, skipped, or early-finish checkpoint if it is notified
            // directly. Counting those could either finish a lap that was not
            // driven in order or push the count past CheckpointCount so the
            // real finish gate could never satisfy the equality check.
            if (checkpointIndex != ExpectedCheckpointIndex)
                return false;

            AcceptedCheckpointsThisLap++;
            ExpectedCheckpointIndex = (ExpectedCheckpointIndex + 1) % CheckpointCount;
            if (checkpointIndex != 0 || AcceptedCheckpointsThisLap != CheckpointCount)
                return false;

            CompletedLaps++;
            if (CompletedLaps < TotalLaps)
            {
                // Lap done, race continues: next lap starts counting
                // checkpoints again from the start/finish gate.
                AcceptedCheckpointsThisLap = 0;
                return false;
            }
            FinishTime = ElapsedTime;
            Phase = OneLapRacePhase.Finished;
            return true;
        }
    }

    [RequireComponent(typeof(RacerCheckpointTracker))]
    public sealed class OneLapRaceTracker : MonoBehaviour
    {
        private RacerCheckpointTracker checkpointTracker;
        private ArcadeCarController car;
        private OneLapRaceState state;

        public bool IsConfigured => state != null;
        public bool IsStarted => state?.IsStarted ?? false;
        public bool IsFinished => state?.IsFinished ?? false;
        public OneLapRacePhase Phase => state?.Phase ?? OneLapRacePhase.Ready;
        public int CompletedLaps => state?.CompletedLaps ?? 0;
        public int TotalLaps => state?.TotalLaps ?? 1;
        /// <summary>1-based lap the racer is currently on.</summary>
        public int CurrentLap => Math.Min(TotalLaps, CompletedLaps + 1);
        public float ElapsedTime => state?.ElapsedTime ?? 0f;
        public float FinishTime => state?.FinishTime ?? -1f;

        public event Action RaceStarted;
        public event Action<float> RaceFinished;
        /// <summary>Fired when a non-final lap is completed (lap number done).</summary>
        public event Action<int> LapCompleted;

        public void Configure(int checkpointCount, int totalLaps = 1)
        {
            if (checkpointCount < 2)
                throw new ArgumentOutOfRangeException(nameof(checkpointCount));

            if (checkpointTracker != null)
                checkpointTracker.CheckpointAccepted -= OnCheckpointAccepted;

            checkpointTracker = GetComponent<RacerCheckpointTracker>();
            checkpointTracker.Configure(checkpointCount, firstExpectedCheckpointIndex: 1);
            checkpointTracker.CheckpointAccepted += OnCheckpointAccepted;
            car = GetComponent<ArcadeCarController>();
            state = new OneLapRaceState(checkpointCount, totalLaps);
        }

        public void StartRace()
        {
            EnsureConfigured();
            checkpointTracker.ResetProgress(firstExpectedCheckpointIndex: 1);

            // Every lap start is a fresh race attempt. Vehicle tuning/configuration persists,
            // but consumable, control, drift and recovery-lock state must never leak from the
            // previous Results -> Restart cycle into the new green flag.
            car?.ResetRaceTransientState();

            state.StartRace();
            RaceStarted?.Invoke();
        }

        public void AdvanceTime(float deltaTime)
        {
            EnsureConfigured();
            state.Tick(deltaTime);
        }

        private void Update()
        {
            if (state != null && state.Phase == OneLapRacePhase.Racing)
                state.Tick(Time.deltaTime);
        }

        private void OnCheckpointAccepted(int checkpointIndex)
        {
            if (state == null) return;
            var lapsBefore = state.CompletedLaps;
            if (state.NotifyAcceptedCheckpoint(checkpointIndex))
                RaceFinished?.Invoke(state.FinishTime);
            else if (state.CompletedLaps > lapsBefore)
                LapCompleted?.Invoke(state.CompletedLaps);
        }

        private void OnDestroy()
        {
            if (checkpointTracker != null)
                checkpointTracker.CheckpointAccepted -= OnCheckpointAccepted;
        }

        private void EnsureConfigured()
        {
            if (state == null || checkpointTracker == null)
                throw new InvalidOperationException("One-lap race tracker must be configured before use.");
        }
    }
}
