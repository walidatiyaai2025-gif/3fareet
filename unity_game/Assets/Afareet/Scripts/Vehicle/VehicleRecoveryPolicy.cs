using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Conservative player-only recovery rules derived from the failed physical-device
    /// UVEH-012 run: only treat the car as stuck after sustained drive intent while grounded
    /// and effectively stationary. Recovery lands on road centerline with forward/up clearance.
    /// </summary>
    public static class VehicleRecoveryPolicy
    {
        public const float StuckSpeedThresholdKph = 2.5f;
        // Must stay below the 0.92 cruise throttle (and the old 0.58 cruise never
        // reached the previous 0.65 threshold, so a wall-stuck car never recovered).
        public const float StuckDriveInputThreshold = 0.45f;
        public const float StuckSecondsBeforeAutoRecovery = 1.6f;
        public const float PostRecoveryInputLockSeconds = 0.35f;
        public const float RecoveryForwardOffsetMeters = 2.4f;
        public const float RecoveryUpOffsetMeters = 1.05f;
        public const int MaxForwardCheckpointAdvance = 4;

        public static float AdvanceStuckTimer(
            float currentSeconds,
            bool grounded,
            float signedSpeedKph,
            float throttleInput,
            bool brakeInput,
            float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));

            var meaningfulDriveIntent = Math.Abs(throttleInput) >= StuckDriveInputThreshold;
            var effectivelyStationary = Math.Abs(signedSpeedKph) <= StuckSpeedThresholdKph;
            if (!grounded || brakeInput || !meaningfulDriveIntent || !effectivelyStationary)
                return 0f;

            return Math.Max(0f, currentSeconds) + deltaTime;
        }

        public static bool ShouldAutoRecover(float stuckSeconds)
        {
            return stuckSeconds >= StuckSecondsBeforeAutoRecovery;
        }

        public static bool IsRecoveryCheckpointAdvanceAllowed(
            int baselineCheckpointIndex,
            int candidateCheckpointIndex,
            int checkpointCount)
        {
            if (checkpointCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(checkpointCount));
            if (candidateCheckpointIndex < 0 || candidateCheckpointIndex >= checkpointCount)
                throw new ArgumentOutOfRangeException(nameof(candidateCheckpointIndex));

            // Before RacerCheckpointTracker configures the first expected checkpoint there is
            // no safe ordered baseline. Fail closed instead of allowing an arbitrary spatially
            // nearby waypoint in a chicane to become a recovery point.
            if (baselineCheckpointIndex < 0)
                return false;
            if (baselineCheckpointIndex >= checkpointCount)
                throw new ArgumentOutOfRangeException(nameof(baselineCheckpointIndex));

            var forwardDelta =
                (candidateCheckpointIndex - baselineCheckpointIndex + checkpointCount) % checkpointCount;
            return forwardDelta <= MaxForwardCheckpointAdvance;
        }

        public static Vector3 SafeRecoveryPosition(Vector3 centerlinePosition, Quaternion trackRotation)
        {
            return centerlinePosition +
                   trackRotation * Vector3.forward * RecoveryForwardOffsetMeters +
                   Vector3.up * RecoveryUpOffsetMeters;
        }
    }
}
