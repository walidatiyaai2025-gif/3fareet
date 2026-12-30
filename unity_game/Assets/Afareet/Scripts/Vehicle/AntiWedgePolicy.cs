using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure anti-wedge rules (playtest defect 3): detect a car pinned against
    /// a wall/building — near-zero speed, real throttle, and a recent contact
    /// normal opposing the drive direction — then escalate in two stages:
    /// first a nudge (pushback along the normal + sideways escape velocity +
    /// yaw the nose away from the wall), and only if that fails for
    /// <see cref="RespawnAfterWedgeSeconds"/> a respawn to the track.
    /// No Unity types, so every rule is EditMode-testable.
    /// </summary>
    public static class AntiWedgePolicy
    {
        /// <summary>Planar speed below which the car counts as pinned.</summary>
        public const float WedgedSpeedMetersPerSecond = 1.4f;

        /// <summary>Throttle magnitude that counts as trying to drive out.</summary>
        public const float WedgedThrottleThreshold = 0.35f;

        /// <summary>
        /// Contact normal must oppose the drive direction by at least this
        /// dot product (normal · driveDir &lt; -0.35) to count as wedged
        /// rather than merely touching a wall while parking.
        /// </summary>
        public const float OpposingNormalDot = -0.35f;

        /// <summary>Seconds wedged before the escape nudge fires.</summary>
        public const float NudgeAfterWedgeSeconds = 0.45f;

        /// <summary>Seconds wedged (nudge already tried) before respawn.</summary>
        public const float RespawnAfterWedgeSeconds = 2.5f;

        /// <summary>Minimum gap between nudges so it never becomes a thruster.</summary>
        public const float NudgeCooldownSeconds = 0.8f;

        /// <summary>Pushback speed along the contact normal on nudge.</summary>
        public const float NudgePushbackSpeedMetersPerSecond = 2.4f;

        /// <summary>Sideways escape speed along the wall on nudge.</summary>
        public const float NudgeEscapeSpeedMetersPerSecond = 2.0f;

        /// <summary>Yaw applied on nudge, nose rotated away from the wall.</summary>
        public const float NudgeYawDegrees = 18f;

        /// <summary>Contact older than this no longer counts as wedging.</summary>
        public const float ContactFreshSeconds = 0.25f;

        public enum WedgeAction
        {
            None = 0,
            Nudge = 1,
            Respawn = 2
        }

        public readonly struct NudgeResult
        {
            public NudgeResult(float velocityX, float velocityZ, float yawDegrees)
            {
                VelocityX = velocityX;
                VelocityZ = velocityZ;
                YawDegrees = yawDegrees;
            }

            public float VelocityX { get; }
            public float VelocityZ { get; }
            /// <summary>Signed yaw about Unity +Y (+ = nose turns right, same convention as steer input), chosen so the nose rotates toward the escape direction.</summary>
            public float YawDegrees { get; }
        }

        public static bool IsWedged(
            float planarSpeedMetersPerSecond,
            float throttleInput,
            bool hasFreshContact,
            float contactNormalDotDriveDirection)
        {
            return hasFreshContact &&
                   Math.Abs(planarSpeedMetersPerSecond) < WedgedSpeedMetersPerSecond &&
                   Math.Abs(throttleInput) >= WedgedThrottleThreshold &&
                   contactNormalDotDriveDirection < OpposingNormalDot;
        }

        /// <summary>
        /// Advance/reset the wedge timer. Any non-wedged step resets it, so a
        /// respawn is only earned by a continuous pinned window.
        /// </summary>
        public static float AdvanceWedgeTimer(
            float currentSeconds, bool wedged, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            return wedged ? Math.Max(0f, currentSeconds) + deltaTime : 0f;
        }

        public static WedgeAction Evaluate(float wedgeSeconds, float secondsSinceLastNudge)
        {
            if (wedgeSeconds >= RespawnAfterWedgeSeconds)
                return WedgeAction.Respawn;
            if (wedgeSeconds >= NudgeAfterWedgeSeconds &&
                secondsSinceLastNudge >= NudgeCooldownSeconds)
                return WedgeAction.Nudge;
            return WedgeAction.None;
        }

        /// <summary>
        /// Escape velocity + yaw for a wedged car. Pushback is along the
        /// contact normal; the sideways component runs along the wall toward
        /// the driver's steer side (or, with no steer, toward whichever side
        /// the nose already points). Yaw rotates the nose toward that escape
        /// direction so the next throttle input drives away, not back in.
        /// </summary>
        public static NudgeResult ComputeNudge(
            float normalX, float normalZ,
            float forwardX, float forwardZ,
            float steerInput)
        {
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            if (normalLength <= 0.0001f)
                return new NudgeResult(0f, 0f, 0f);
            var nx = normalX / normalLength;
            var nz = normalZ / normalLength;

            // Wall tangent candidates; pick the escape side.
            var tangentX = -nz;
            var tangentZ = nx;
            float side;
            if (Math.Abs(steerInput) > 0.2f)
            {
                var rightX = forwardZ;
                var rightZ = -forwardX;
                var alignment = tangentX * rightX + tangentZ * rightZ;
                side = alignment >= 0f ? Math.Sign(steerInput) : -Math.Sign(steerInput);
            }
            else
            {
                var alignment = tangentX * forwardX + tangentZ * forwardZ;
                side = alignment >= 0f ? 1f : -1f;
            }

            var escapeX = tangentX * side;
            var escapeZ = tangentZ * side;
            var velocityX = nx * NudgePushbackSpeedMetersPerSecond +
                            escapeX * NudgeEscapeSpeedMetersPerSecond;
            var velocityZ = nz * NudgePushbackSpeedMetersPerSecond +
                            escapeZ * NudgeEscapeSpeedMetersPerSecond;

            // Yaw sign: Unity +Y rotation maps forward (fx,fz) to
            // (fx·cos + fz·sin, -fx·sin + fz·cos), i.e. +yaw turns the nose
            // toward the car's right (same convention as steer input).
            // cross > 0 exactly when escape is to the right of forward
            // (forward +Z, escape +X gives cross = 1), so yaw follows cross.
            var cross = forwardZ * escapeX - forwardX * escapeZ;
            var yaw = cross >= 0f ? NudgeYawDegrees : -NudgeYawDegrees;
            return new NudgeResult(velocityX, velocityZ, yaw);
        }
    }
}
