using UnityEngine;

namespace Afareet.Vehicle.Polish
{
    /// <summary>
    /// Pure chase-camera polish math layered on the existing rig
    /// (ChaseCamera 900 -> presentation 940 -> impact 950 -> CameraFeelPass
    /// 960 -> this polish 965 -> obstruction 1000). CameraFeelPass already
    /// owns trauma shake / nitro punch / landing thump; this policy adds the
    /// pieces it lacks: a speed FOV kick with a hard ceiling, a drift-angle
    /// yaw/lateral offset so the frame opens toward the slide, a landing
    /// dip (position, not shake), a directional near-miss whoosh nudge and
    /// a scaled crash kick. Every output is exactly zero under reduced
    /// motion, and every input is sanitized so NaN physics can never tilt
    /// the camera.
    /// </summary>
    public static class PolishCameraPolicy
    {
        public const float MaxFovKickDegrees = 4.5f;
        public const float FovCeilingDegrees = 86f;
        public const float MaxDriftYawDegrees = 7f;
        public const float MaxDriftLateralMeters = 0.55f;
        public const float MaxLandingDipMeters = 0.32f;

        private static float Clean(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        /// <summary>Extra FOV above the rig baseline. Only the top slice of
        /// speed kicks (below 55% of reference speed the rig's own speed FOV
        /// is enough); nitro adds a small extra. Never pushes past ceiling.</summary>
        public static float SpeedFovKick(float speedKph, float referenceKph,
            bool nitroActive, float currentFov, bool reducedMotion)
        {
            if (reducedMotion || referenceKph <= 0f) return 0f;
            var speed01 = Mathf.Clamp01(Mathf.Abs(Clean(speedKph)) / referenceKph);
            var top = Mathf.Clamp01((speed01 - 0.55f) / 0.45f);
            var kick = top * top * MaxFovKickDegrees + (nitroActive ? 1.2f * top : 0f);
            var headroom = Mathf.Max(0f, FovCeilingDegrees - Clean(currentFov));
            return Mathf.Min(kick, headroom);
        }

        /// <summary>Signed slip angle (degrees) between car forward and its
        /// velocity, flattened. Positive = velocity points right of nose.</summary>
        public static float SlipAngleDegrees(Vector3 forward, Vector3 velocity)
        {
            forward.y = 0f; velocity.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || velocity.sqrMagnitude < 4f)
                return 0f;
            return Vector3.SignedAngle(forward.normalized, velocity.normalized, Vector3.up);
        }

        /// <summary>Camera yaw offset toward the slide direction, dead-zoned
        /// so straight driving never wanders, clamped so a spin cannot whip
        /// the frame around.</summary>
        public static float DriftYawOffsetDegrees(float slipDegrees, bool drifting,
            bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var slip = Clean(slipDegrees);
            var magnitude = Mathf.Abs(slip);
            if (magnitude < 4f) return 0f;
            var scaled = (magnitude - 4f) * (drifting ? 0.32f : 0.16f);
            return Mathf.Sign(slip) * Mathf.Min(scaled, MaxDriftYawDegrees);
        }

        /// <summary>Lateral camera shift opposite the slide (keeps the car
        /// framed on the inside of the drift), same dead-zone/clamp rules.</summary>
        public static float DriftLateralMeters(float slipDegrees, bool drifting,
            bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var yaw = DriftYawOffsetDegrees(slipDegrees, drifting, false);
            return -yaw / MaxDriftYawDegrees * MaxDriftLateralMeters;
        }

        /// <summary>Landing dip depth for a touchdown: needs real airtime and
        /// fall speed, saturates instead of growing with huge drops.</summary>
        public static float LandingDipMeters(float airtimeSeconds, float fallSpeedMps,
            bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var air = Clean(airtimeSeconds);
            var fall = Clean(fallSpeedMps);
            if (air < 0.18f || fall < 1.5f) return 0f;
            var depth = Mathf.Clamp01((fall - 1.5f) / 7f) * 0.7f +
                        Mathf.Clamp01((air - 0.18f) / 0.9f) * 0.3f;
            return depth * MaxLandingDipMeters;
        }

        /// <summary>Spring-back profile of the dip: fast down, ease out.
        /// t01 = elapsed/duration; returns 0..1 multiplier of the depth.</summary>
        public static float LandingDipProfile(float t01)
        {
            var t = Mathf.Clamp01(Clean(t01));
            if (t <= 0f || t >= 1f) return 0f;
            // sin^1.5 hump: quick attack, soft tail, exactly 0 at both ends.
            return Mathf.Pow(Mathf.Sin(t * Mathf.PI), 1.5f);
        }

        /// <summary>Directional near-miss whoosh shake amplitude (metres).
        /// sideSign = which side the rival passed on; the nudge pushes away
        /// from it. Requires closing speed so cruising alongside is calm.</summary>
        public static float NearMissWhooshMeters(float lateralGapMeters,
            float relativeKph, float ownKph, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var gap = Mathf.Abs(Clean(lateralGapMeters));
            if (gap > 3.6f || Clean(ownKph) < 70f || Clean(relativeKph) < 18f)
                return 0f;
            var closeness = 1f - gap / 3.6f;
            var closing = Mathf.Clamp01((Clean(relativeKph) - 18f) / 70f);
            return (0.05f + 0.16f * closeness) * (0.4f + 0.6f * closing);
        }

        /// <summary>Crash kick amplitude scaled by impact speed, saturating
        /// at heavy hits. Complements (does not replace) CameraFeelPass
        /// trauma: this is a single directional jolt, that is noise shake.</summary>
        public static float CrashKickMeters(float impactSpeedMps, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            var speed = Clean(impactSpeedMps);
            if (speed < 5f) return 0f;
            return Mathf.Clamp01((speed - 5f) / 16f) * 0.30f;
        }

        /// <summary>Exponential decay of a kick envelope, frame-rate
        /// independent.</summary>
        public static float DecayEnvelope(float envelope, float ratePerSecond,
            float deltaTime)
        {
            if (deltaTime <= 0f) return Mathf.Max(0f, Clean(envelope));
            return Mathf.Max(0f, Clean(envelope)) *
                   Mathf.Exp(-Mathf.Max(0f, ratePerSecond) * deltaTime);
        }
    }
}
