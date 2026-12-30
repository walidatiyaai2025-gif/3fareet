using System;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Pure anti-wedge rules. Defect slice 2 (video: car wedged tilted on
    /// barriers/rails, speed stuck 000-006 km/h, RECOVER never auto-fired):
    /// the previous tuning could never trigger in that state, because
    /// (a) wedge speed &lt; 1.4 m/s and stuck speed &lt;= 2.5 km/h excluded
    /// the 3-6 km/h creep, and one non-qualifying physics step hard-reset
    /// both timers, (b) contacts on top of a rail have a mostly-vertical
    /// normal and were discarded, so no fresh contact ever registered, and
    /// (c) the nudge was velocity-only with no un-tilt and no positional
    /// push-off, so the solver re-pinned the still-tilted, still-overlapping
    /// body on the next step.
    ///
    /// Now: thresholds cover the whole 0-6 km/h creep band, timers decay
    /// instead of resetting (contact flicker / a speed blip cannot erase a
    /// wedge), a perched-on-rail state (fresh support contact + tilt + low
    /// speed + drive intent) counts as wedged even with no opposing planar
    /// normal, and the nudge escalates per attempt and carries a positional
    /// push-off + lift so the caller can depenetrate and un-tilt in the same
    /// step. Respawn is the last resort at
    /// <see cref="RespawnAfterWedgeSeconds"/>. No Unity types, so every rule
    /// is EditMode-testable.
    /// </summary>
    public static class AntiWedgePolicy
    {
        /// <summary>
        /// Planar speed below which the car counts as pinned. 2.2 m/s =
        /// 7.9 km/h, deliberately above the 000-006 km/h creep seen wedged
        /// on barriers; a car genuinely driving away exceeds it at once.
        /// </summary>
        public const float WedgedSpeedMetersPerSecond = 2.2f;

        /// <summary>Throttle magnitude that counts as trying to drive out.</summary>
        public const float WedgedThrottleThreshold = 0.30f;

        /// <summary>
        /// Contact normal must oppose the drive direction by at least this
        /// dot product (normal · driveDir &lt; -0.20) to count as wedged
        /// rather than merely touching a wall while parking. Relaxed from
        /// -0.35: an angled barrier/rail contact rarely opposes head-on.
        /// </summary>
        public const float OpposingNormalDot = -0.20f;

        /// <summary>Seconds wedged before the escape nudge fires.</summary>
        public const float NudgeAfterWedgeSeconds = 0.35f;

        /// <summary>Seconds wedged (nudges already tried) before respawn.</summary>
        public const float RespawnAfterWedgeSeconds = 1.8f;

        /// <summary>Minimum gap between nudges so it never becomes a thruster.</summary>
        public const float NudgeCooldownSeconds = 0.55f;

        /// <summary>Pushback speed along the contact normal on nudge.</summary>
        public const float NudgePushbackSpeedMetersPerSecond = 3.6f;

        /// <summary>Sideways escape (slide-along-the-barrier) speed on nudge.</summary>
        public const float NudgeEscapeSpeedMetersPerSecond = 3.2f;

        /// <summary>Yaw applied on nudge, nose rotated away from the wall.</summary>
        public const float NudgeYawDegrees = 30f;

        /// <summary>
        /// Positional depenetration on nudge, metres along the push-off
        /// direction (normal + escape blend). Velocity alone is cancelled by
        /// the solver while the collider still overlaps the barrier.
        /// </summary>
        public const float NudgePushOffMeters = 0.45f;

        /// <summary>Upward lift on nudge so a body hooked on a rail clears it.</summary>
        public const float NudgeLiftMeters = 0.30f;

        /// <summary>Minimum upward velocity after a nudge (clears the rail top).</summary>
        public const float NudgeLiftSpeedMetersPerSecond = 1.4f;

        /// <summary>Each repeated nudge in one wedge episode scales by this.</summary>
        public const float NudgeEscalationPerAttempt = 0.35f;

        /// <summary>Contact older than this no longer counts as wedging.
        /// Widened from 0.25s: OnCollisionStay flickers (and stops entirely
        /// if the body sleeps) exactly when the car is pinned still.</summary>
        public const float ContactFreshSeconds = 0.6f;

        /// <summary>
        /// Wedge timer decay per second while not wedged. Decay, not the old
        /// hard reset: one step of 6 km/h creep or a dropped contact used to
        /// erase the whole window, so auto-recover never fired.
        /// </summary>
        public const float WedgeTimerDecayPerSecond = 2f;

        /// <summary>Up-vector dot below this (~23 degrees) counts as tilted/perched.</summary>
        public const float TiltedUpDotThreshold = 0.92f;

        /// <summary>Un-tilt assist runs while up-dot is below this (~10 degrees).</summary>
        public const float UnTiltUpDotThreshold = 0.985f;

        /// <summary>Un-tilt assist only at or below this planar speed (never mid-jump at pace).</summary>
        public const float UnTiltMaxPlanarSpeedMetersPerSecond = 3.5f;

        /// <summary>Exponential un-tilt rate toward upright, per second.</summary>
        public const float UnTiltRatePerSecond = 7f;

        public enum WedgeAction
        {
            None = 0,
            Nudge = 1,
            Respawn = 2
        }

        public readonly struct NudgeResult
        {
            public NudgeResult(float velocityX, float velocityZ, float yawDegrees)
                : this(velocityX, velocityZ, yawDegrees, 0f, 0f, 0f)
            {
            }

            public NudgeResult(
                float velocityX, float velocityZ, float yawDegrees,
                float pushOffX, float pushOffZ, float liftMeters)
            {
                VelocityX = velocityX;
                VelocityZ = velocityZ;
                YawDegrees = yawDegrees;
                PushOffX = pushOffX;
                PushOffZ = pushOffZ;
                LiftMeters = liftMeters;
            }

            public float VelocityX { get; }
            public float VelocityZ { get; }
            /// <summary>Signed yaw about Unity +Y (+ = nose turns right, same convention as steer input), chosen so the nose rotates toward the escape direction.</summary>
            public float YawDegrees { get; }
            /// <summary>Positional depenetration to apply with the velocity, metres.</summary>
            public float PushOffX { get; }
            public float PushOffZ { get; }
            /// <summary>Upward positional lift to apply with the push-off, metres.</summary>
            public float LiftMeters { get; }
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
        /// Perched on a barrier/rail: the contact normal points mostly up
        /// (so <see cref="IsWedged"/> never sees an opposing planar normal),
        /// the body is tilted, speed is in the creep band and the driver is
        /// trying to drive. That is a wedge regardless of normal direction.
        /// </summary>
        public static bool IsPerchedWedged(
            float planarSpeedMetersPerSecond,
            float throttleInput,
            bool hasFreshSupportContact,
            float upDotWorldUp)
        {
            return hasFreshSupportContact &&
                   upDotWorldUp < TiltedUpDotThreshold &&
                   Math.Abs(planarSpeedMetersPerSecond) < WedgedSpeedMetersPerSecond &&
                   Math.Abs(throttleInput) >= WedgedThrottleThreshold;
        }

        public static bool IsTilted(float upDotWorldUp)
        {
            return upDotWorldUp < TiltedUpDotThreshold;
        }

        /// <summary>
        /// Continuous un-tilt assist gate: tilted, slow, and touching
        /// something (or perched). Keeps a barrier-climbing car from settling
        /// into the tilted pinned pose in the first place.
        /// </summary>
        public static bool ShouldUnTilt(
            float upDotWorldUp, float planarSpeedMetersPerSecond, bool hasFreshContact)
        {
            return hasFreshContact &&
                   upDotWorldUp < UnTiltUpDotThreshold &&
                   Math.Abs(planarSpeedMetersPerSecond) <=
                   UnTiltMaxPlanarSpeedMetersPerSecond;
        }

        /// <summary>Blend factor (0..1) for one un-tilt step toward upright.</summary>
        public static float UnTiltBlend(float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            return 1f - (float)Math.Exp(-UnTiltRatePerSecond * deltaTime);
        }

        /// <summary>
        /// Yaw (degrees about Unity +Y) of the upright rotation that keeps
        /// the car's current heading: forward (fx, fz) maps to
        /// (sin yaw, cos yaw), so yaw = atan2(fx, fz).
        /// </summary>
        public static float UprightYawDegrees(float forwardX, float forwardZ)
        {
            if (Math.Abs(forwardX) <= 0.0001f && Math.Abs(forwardZ) <= 0.0001f)
                return 0f;
            return (float)(Math.Atan2(forwardX, forwardZ) * 180.0 / Math.PI);
        }

        /// <summary>
        /// Advance the wedge timer while wedged; decay it (never hard-reset)
        /// while free, so brief creep/contact flicker cannot erase a wedge
        /// but a genuinely freed car clears it within ~1s.
        /// </summary>
        public static float AdvanceWedgeTimer(
            float currentSeconds, bool wedged, float deltaTime)
        {
            if (deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            var current = Math.Max(0f, currentSeconds);
            return wedged
                ? current + deltaTime
                : Math.Max(0f, current - WedgeTimerDecayPerSecond * deltaTime);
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

        /// <summary>Escalation scale for the n-th nudge (0-based) in one episode.</summary>
        public static float NudgeScaleForAttempt(int attempt)
        {
            if (attempt < 0)
                throw new ArgumentOutOfRangeException(nameof(attempt));
            return 1f + NudgeEscalationPerAttempt * Math.Min(attempt, 2);
        }

        public static NudgeResult ComputeNudge(
            float normalX, float normalZ,
            float forwardX, float forwardZ,
            float steerInput)
        {
            return ComputeNudge(normalX, normalZ, forwardX, forwardZ, steerInput, 0);
        }

        /// <summary>
        /// Escape velocity, yaw and positional push-off for a wedged car.
        /// Pushback is along the contact normal; the sideways component runs
        /// along the barrier toward the driver's steer side (or, with no
        /// steer, toward whichever side the nose already points) so the car
        /// slides along and off the barrier instead of re-pinning nose-in.
        /// Yaw rotates the nose toward that escape direction. Repeated
        /// attempts in the same episode escalate. When the normal is
        /// degenerate (perched, no planar direction) the escape falls back to
        /// sideways from the car's own heading.
        /// </summary>
        public static NudgeResult ComputeNudge(
            float normalX, float normalZ,
            float forwardX, float forwardZ,
            float steerInput,
            int attempt)
        {
            var scale = NudgeScaleForAttempt(attempt);
            var normalLength = (float)Math.Sqrt(normalX * normalX + normalZ * normalZ);
            float nx, nz;
            if (normalLength > 0.0001f)
            {
                nx = normalX / normalLength;
                nz = normalZ / normalLength;
            }
            else
            {
                // No usable planar normal (balanced on a rail top): push
                // back against the heading so throttle stops driving the
                // body further onto the rail.
                var forwardLength =
                    (float)Math.Sqrt(forwardX * forwardX + forwardZ * forwardZ);
                if (forwardLength <= 0.0001f)
                    return new NudgeResult(0f, 0f, 0f);
                nx = -forwardX / forwardLength;
                nz = -forwardZ / forwardLength;
            }

            // Barrier tangent candidates; pick the escape side.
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
            var velocityX = (nx * NudgePushbackSpeedMetersPerSecond +
                             escapeX * NudgeEscapeSpeedMetersPerSecond) * scale;
            var velocityZ = (nz * NudgePushbackSpeedMetersPerSecond +
                             escapeZ * NudgeEscapeSpeedMetersPerSecond) * scale;

            // Push-off direction: mostly off the barrier, partly along it.
            var pushX = nx + escapeX * 0.6f;
            var pushZ = nz + escapeZ * 0.6f;
            var pushLength = (float)Math.Sqrt(pushX * pushX + pushZ * pushZ);
            var pushOff = NudgePushOffMeters * scale;
            pushX = pushX / pushLength * pushOff;
            pushZ = pushZ / pushLength * pushOff;

            // Yaw sign: Unity +Y rotation maps forward (fx,fz) to
            // (fx·cos + fz·sin, -fx·sin + fz·cos), i.e. +yaw turns the nose
            // toward the car's right (same convention as steer input).
            // cross > 0 exactly when escape is to the right of forward
            // (forward +Z, escape +X gives cross = 1), so yaw follows cross.
            var cross = forwardZ * escapeX - forwardX * escapeZ;
            var yaw = (cross >= 0f ? NudgeYawDegrees : -NudgeYawDegrees) *
                      Math.Min(scale, 1.35f);
            return new NudgeResult(
                velocityX, velocityZ, yaw, pushX, pushZ, NudgeLiftMeters * scale);
        }
    }
}
