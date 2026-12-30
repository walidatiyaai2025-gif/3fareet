using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Player recovery rules. Playtest-fix (worker2, defect 3): recovery is no
    /// longer only "grounded + throttle + stationary". A car that is wedged
    /// (see <see cref="AntiWedgePolicy"/>), flipped, fallen into the void, or
    /// bogged off-road on a sidewalk also respawns to the track, with a brief
    /// ghost window and a rolling start so respawn never drops the player
    /// back at 000 km/h into traffic.
    /// </summary>
    public static class VehicleRecoveryPolicy
    {
        public const float StuckSpeedThresholdKph = 2.5f;
        // Must stay below the 0.92 cruise throttle (and the old 0.58 cruise never
        // reached the previous 0.65 threshold, so a wall-stuck car never recovered).
        public const float StuckDriveInputThreshold = 0.45f;

        /// <summary>
        /// Sustained stuck drive intent before teleport respawn. Raised from
        /// 1.6s: the anti-wedge nudge at 0.45s frees most pins in place, so
        /// the teleport is now the ~2.5s last resort, not the first response.
        /// </summary>
        public const float StuckSecondsBeforeAutoRecovery = 2.5f;
        public const float PostRecoveryInputLockSeconds = 0.35f;
        public const float RecoveryForwardOffsetMeters = 2.4f;
        public const float RecoveryUpOffsetMeters = 1.05f;
        public const int MaxForwardCheckpointAdvance = 4;

        /// <summary>Ghost/invulnerable window after respawn (no car-car collision).</summary>
        public const float PostRecoveryGhostSeconds = 1.6f;

        /// <summary>Rolling-start speed along track facing after respawn.</summary>
        public const float RecoveryRollingSpeedMetersPerSecond = 7f;

        /// <summary>Up-vector dot below this counts as flipped/on its side.</summary>
        public const float FlippedUpDotThreshold = 0.25f;
        public const float FlippedSecondsBeforeRecovery = 1.2f;

        /// <summary>Metres below spawn height that count as fallen into the void.</summary>
        public const float VoidDropMeters = 12f;

        /// <summary>Downward speed + duration that count as falling off the world.</summary>
        public const float FallingSpeedMetersPerSecond = 15f;
        public const float FallingSecondsBeforeRecovery = 0.6f;

        /// <summary>
        /// Bogged off-road (sidewalk/shoulder): slowdown is the normal
        /// response, respawn only after this long continuously off-road AND
        /// slow, so a fast sidewalk shortcut is slowed, never teleported.
        /// </summary>
        public const float OffRoadSecondsBeforeRecovery = 8f;
        public const float OffRoadRecoveryMaxSpeedMetersPerSecond = 6f;

        /// <summary>Stuck/wedge time after which a "stuck — recovering" prompt should show.</summary>
        public const float StuckPromptAfterSeconds = 0.8f;

        public enum RespawnTrigger
        {
            None = 0,
            Stuck = 1,
            Wedged = 2,
            Flipped = 3,
            Void = 4,
            Falling = 5,
            OffRoadBogged = 6
        }

        public enum RespawnSource
        {
            Spawn = 0,
            LastCheckpoint = 1,
            NearestTrackPoint = 2
        }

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

        /// <summary>Generic sustained-condition timer: accumulates while true, resets otherwise.</summary>
        public static float AdvanceConditionTimer(
            float currentSeconds, bool conditionActive, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            return conditionActive ? Math.Max(0f, currentSeconds) + deltaTime : 0f;
        }

        public static bool IsFlipped(float upDotWorldUp)
        {
            return upDotWorldUp < FlippedUpDotThreshold;
        }

        public static bool IsInVoid(float heightAboveSpawnMeters)
        {
            return heightAboveSpawnMeters < -VoidDropMeters;
        }

        public static bool IsFalling(float verticalVelocityMetersPerSecond, bool grounded)
        {
            return !grounded &&
                   verticalVelocityMetersPerSecond < -FallingSpeedMetersPerSecond;
        }

        public static bool IsOffRoadBogged(
            bool offRoadSurface, bool grounded, float planarSpeedMetersPerSecond)
        {
            return offRoadSurface && grounded &&
                   Math.Abs(planarSpeedMetersPerSecond) <
                   OffRoadRecoveryMaxSpeedMetersPerSecond;
        }

        /// <summary>
        /// Single respawn decision from all sustained-condition timers.
        /// Void is immediate (no timer); the rest must be earned continuously.
        /// </summary>
        public static RespawnTrigger EvaluateRespawn(
            float stuckSeconds,
            float wedgeSeconds,
            float flippedSeconds,
            float fallingSeconds,
            float offRoadBoggedSeconds,
            bool inVoid)
        {
            if (inVoid)
                return RespawnTrigger.Void;
            if (wedgeSeconds >= AntiWedgePolicy.RespawnAfterWedgeSeconds)
                return RespawnTrigger.Wedged;
            if (ShouldAutoRecover(stuckSeconds))
                return RespawnTrigger.Stuck;
            if (flippedSeconds >= FlippedSecondsBeforeRecovery)
                return RespawnTrigger.Flipped;
            if (fallingSeconds >= FallingSecondsBeforeRecovery)
                return RespawnTrigger.Falling;
            if (offRoadBoggedSeconds >= OffRoadSecondsBeforeRecovery)
                return RespawnTrigger.OffRoadBogged;
            return RespawnTrigger.None;
        }

        /// <summary>
        /// Where to respawn: the nearest allowed track point when it is
        /// genuinely closer than the last checkpoint, else the last validated
        /// checkpoint, else spawn. "Allowed" is the ordered-advance window
        /// (<see cref="IsRecoveryCheckpointAdvanceAllowed"/>), so a spatially
        /// near waypoint in a chicane can never become a shortcut.
        /// Distances are planar metres from the car; negative = unavailable.
        /// </summary>
        public static RespawnSource SelectRespawnSource(
            bool hasCheckpoint,
            float checkpointDistanceMeters,
            bool hasNearestTrackPoint,
            float nearestTrackPointDistanceMeters,
            bool nearestTrackPointAdvanceAllowed)
        {
            if (hasNearestTrackPoint && nearestTrackPointAdvanceAllowed &&
                nearestTrackPointDistanceMeters >= 0f &&
                (!hasCheckpoint || checkpointDistanceMeters < 0f ||
                 nearestTrackPointDistanceMeters < checkpointDistanceMeters))
                return RespawnSource.NearestTrackPoint;
            return hasCheckpoint ? RespawnSource.LastCheckpoint : RespawnSource.Spawn;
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
