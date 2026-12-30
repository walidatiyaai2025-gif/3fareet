using System;
using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Player recovery rules. Defect slice 2 (video: wedged tilted on
    /// barriers/rails, speed 000-006 km/h, RECOVER never auto-fired): the
    /// stuck band now covers the whole creep range, timers decay instead of
    /// hard-resetting on one non-qualifying step, a tilted/perched car
    /// counts even when the ground ray misses, and auto-recover fires at
    /// <see cref="StuckSecondsBeforeAutoRecovery"/>s of sustained drive
    /// intent at ~0 speed (wedge path is faster, see
    /// <see cref="AntiWedgePolicy"/>). Respawn keeps a ghost window and a
    /// rolling start so it never drops the player back at 000 km/h.
    /// </summary>
    public static class VehicleRecoveryPolicy
    {
        /// <summary>Planar speed at/below which drive intent counts as stuck.
        /// 7.5 km/h covers the 000-006 creep band from the video; the old
        /// 2.5 meant a car creeping at 4-6 km/h against a barrier reset the
        /// timer forever and auto-recover never fired.</summary>
        public const float StuckSpeedThresholdKph = 7.5f;
        // Must stay below the 0.92 cruise throttle (and the old 0.58 cruise never
        // reached the previous 0.65 threshold, so a wall-stuck car never recovered).
        public const float StuckDriveInputThreshold = 0.30f;

        /// <summary>
        /// Sustained stuck drive intent before teleport respawn. The
        /// anti-wedge nudge (0.35s) frees most pins in place first; if the
        /// car is still at ~0 speed with input after 2.0s it respawns
        /// automatically — the player never has to find the RECOVER pill.
        /// </summary>
        public const float StuckSecondsBeforeAutoRecovery = 2.0f;

        /// <summary>Stuck timer decay per second while not stuck (no hard reset).</summary>
        public const float StuckTimerDecayPerSecond = 3f;
        public const float PostRecoveryInputLockSeconds = 0.25f;
        public const float RecoveryForwardOffsetMeters = 2.4f;
        public const float RecoveryUpOffsetMeters = 1.05f;
        public const int MaxForwardCheckpointAdvance = 4;

        /// <summary>Ghost/invulnerable window after respawn (no car-car collision).</summary>
        public const float PostRecoveryGhostSeconds = 2.0f;

        /// <summary>Rolling-start speed along track facing after respawn.</summary>
        public const float RecoveryRollingSpeedMetersPerSecond = 8f;

        /// <summary>Up-vector dot below this counts as flipped/on its side.</summary>
        public const float FlippedUpDotThreshold = 0.25f;
        public const float FlippedSecondsBeforeRecovery = 0.9f;

        /// <summary>Up-dot below this (~37 degrees) sustained at creep speed
        /// with drive intent respawns even without a recorded contact:
        /// balanced/hooked on a rail where no normal ever registers.</summary>
        public const float TiltedUpDotThreshold = 0.80f;
        public const float TiltedSecondsBeforeRecovery = 1.4f;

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
        public const float StuckPromptAfterSeconds = 0.6f;

        public enum RespawnTrigger
        {
            None = 0,
            Stuck = 1,
            Wedged = 2,
            Flipped = 3,
            Void = 4,
            Falling = 5,
            OffRoadBogged = 6,
            Tilted = 7
        }

        public enum RespawnSource
        {
            Spawn = 0,
            LastCheckpoint = 1,
            NearestTrackPoint = 2
        }

        /// <summary>
        /// <paramref name="planarSpeedKph"/> is planar (not signed forward)
        /// speed: a nose-in car creeping sideways along a barrier reads
        /// ~0 forward but is still wedged. <paramref name="groundedOrPerched"/>
        /// is ground-ray grounded OR tilted/perched on a barrier, whose
        /// ground ray can miss. Non-qualifying steps decay the timer instead
        /// of hard-resetting it, so a 6 km/h blip, a brake tap or one
        /// airborne step cannot erase a sustained stuck window; genuinely
        /// driving away still clears it in well under a second.
        /// </summary>
        public static float AdvanceStuckTimer(
            float currentSeconds,
            bool groundedOrPerched,
            float planarSpeedKph,
            float throttleInput,
            bool brakeInput,
            float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));

            var meaningfulDriveIntent = Math.Abs(throttleInput) >= StuckDriveInputThreshold;
            var effectivelyStationary = Math.Abs(planarSpeedKph) <= StuckSpeedThresholdKph;
            var current = Math.Max(0f, currentSeconds);
            if (!groundedOrPerched || brakeInput || !meaningfulDriveIntent || !effectivelyStationary)
                return Math.Max(0f, current - StuckTimerDecayPerSecond * deltaTime);

            return current + deltaTime;
        }

        public static bool IsTiltedForRecovery(float upDotWorldUp)
        {
            return upDotWorldUp < TiltedUpDotThreshold;
        }

        public static bool ShouldAutoRecover(float stuckSeconds)
        {
            return stuckSeconds >= StuckSecondsBeforeAutoRecovery;
        }

        /// <summary>Generic sustained-condition timer: accumulates while
        /// true, decays (2x) otherwise so one flickering step cannot erase
        /// a flip/tilt window.</summary>
        public static float AdvanceConditionTimer(
            float currentSeconds, bool conditionActive, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            var current = Math.Max(0f, currentSeconds);
            return conditionActive
                ? current + deltaTime
                : Math.Max(0f, current - 2f * deltaTime);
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
            return EvaluateRespawn(stuckSeconds, wedgeSeconds, flippedSeconds,
                fallingSeconds, offRoadBoggedSeconds, inVoid, 0f);
        }

        public static RespawnTrigger EvaluateRespawn(
            float stuckSeconds,
            float wedgeSeconds,
            float flippedSeconds,
            float fallingSeconds,
            float offRoadBoggedSeconds,
            bool inVoid,
            float tiltedSeconds)
        {
            if (inVoid)
                return RespawnTrigger.Void;
            if (wedgeSeconds >= AntiWedgePolicy.RespawnAfterWedgeSeconds)
                return RespawnTrigger.Wedged;
            if (tiltedSeconds >= TiltedSecondsBeforeRecovery)
                return RespawnTrigger.Tilted;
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
