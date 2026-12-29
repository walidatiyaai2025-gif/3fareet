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

        /// <summary>Flip/on-side auto-recovery (Q2 §3: never flip-
        /// unrecoverable). The stuck timer requires grounded+throttle,
        /// so a car on its roof/side could never earn recovery.</summary>
        public const float FlipUpDotThreshold = 0.35f;
        public const float FlipMaxSpeedKph = 25f;
        public const float FlipSecondsBeforeAutoRecovery = 2f;

        /// <summary>Wrong-way indicator hook thresholds, matching the
        /// RaceDirector/HUD behaviour (&gt;8 m/s against route, 1 s).</summary>
        public const float WrongWayMinSpeedMetersPerSecond = 8f;
        public const float WrongWayMaxAlignment = -0.5f;
        public const float WrongWaySecondsBeforeIndicator = 1f;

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

            if (float.IsNaN(currentSeconds) || float.IsNaN(signedSpeedKph) ||
                float.IsNaN(throttleInput) || float.IsNaN(deltaTime))
                return 0f;
            var meaningfulDriveIntent = Math.Abs(throttleInput) >= StuckDriveInputThreshold;
            var effectivelyStationary = Math.Abs(signedSpeedKph) <= StuckSpeedThresholdKph;
            if (!grounded || brakeInput || !meaningfulDriveIntent || !effectivelyStationary)
                return 0f;

            return Math.Max(0f, currentSeconds) + deltaTime;
        }

        public static bool ShouldAutoRecover(float stuckSeconds)
        {
            return !float.IsNaN(stuckSeconds) &&
                   stuckSeconds >= StuckSecondsBeforeAutoRecovery;
        }

        /// <summary>Accumulates while the car is on its side/roof
        /// (up-dot below threshold) and slow enough that it is not
        /// going to right itself by momentum. No throttle/grounded
        /// requirement: a flipped car may be neither.</summary>
        public static float AdvanceFlipTimer(
            float currentSeconds,
            float upDot,
            float signedSpeedKph,
            float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (float.IsNaN(currentSeconds) || float.IsNaN(upDot) ||
                float.IsNaN(signedSpeedKph) || float.IsNaN(deltaTime))
                return 0f;
            if (upDot >= FlipUpDotThreshold ||
                Math.Abs(signedSpeedKph) > FlipMaxSpeedKph)
                return 0f;
            return Math.Max(0f, currentSeconds) + deltaTime;
        }

        public static bool ShouldAutoRecoverFromFlip(float flipSeconds)
        {
            return !float.IsNaN(flipSeconds) &&
                   flipSeconds >= FlipSecondsBeforeAutoRecovery;
        }

        /// <summary>Pure wrong-way test for the indicator hook: moving
        /// fast, mostly against the route direction. Slow reversing /
        /// recovery manoeuvres never count.</summary>
        public static bool IsWrongWay(
            float velocityX, float velocityZ,
            float routeForwardX, float routeForwardZ)
        {
            if (float.IsNaN(velocityX) || float.IsNaN(velocityZ) ||
                float.IsNaN(routeForwardX) || float.IsNaN(routeForwardZ))
                return false;
            var speed = (float)Math.Sqrt(velocityX * velocityX + velocityZ * velocityZ);
            var routeLength = (float)Math.Sqrt(
                routeForwardX * routeForwardX + routeForwardZ * routeForwardZ);
            if (speed <= WrongWayMinSpeedMetersPerSecond || routeLength <= 0.0001f)
                return false;
            var alignment = (velocityX * routeForwardX + velocityZ * routeForwardZ) /
                            (speed * routeLength);
            return alignment < WrongWayMaxAlignment;
        }

        public static float AdvanceWrongWayTimer(
            float currentSeconds, bool wrongWay, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (!wrongWay || float.IsNaN(currentSeconds) || float.IsNaN(deltaTime))
                return 0f;
            return Math.Max(0f, currentSeconds) + deltaTime;
        }

        public static bool ShouldShowWrongWay(float wrongWaySeconds)
        {
            return !float.IsNaN(wrongWaySeconds) &&
                   wrongWaySeconds >= WrongWaySecondsBeforeIndicator;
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

        /// <summary>Recovery facing with pitch/roll removed: respawning
        /// with a banked/tilted checkpoint rotation could drop the car
        /// on its side and immediately re-trigger flip recovery.</summary>
        public static Quaternion SafeRecoveryRotation(Quaternion trackRotation)
        {
            var forward = trackRotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude <= 0.0001f)
                return Quaternion.identity;
            return Quaternion.LookRotation(forward.normalized, Vector3.up);
        }
    }
}
