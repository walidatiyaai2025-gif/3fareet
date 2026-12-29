using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Q3-CAMERA-001 view modes (NFS instructions section 4): Chase Near/Far
    /// plus hood/bumper. Photo mode is explicitly out of scope for Q3.
    /// </summary>
    public enum ChaseCameraViewMode
    {
        ChaseNear = 0,
        ChaseFar = 1,
        Hood = 2,
        Bumper = 3,
    }

    /// <summary>
    /// Q3-CAMERA-001 tuning table for the rig behaviour that
    /// <see cref="ChaseCameraConfig"/> does not carry yet. Every value lives
    /// here (no magic numbers scattered in the MonoBehaviour) so the
    /// integrator can lift the fields into ChaseCameraConfig + its .asset
    /// one-for-one; until then <see cref="Default"/> is the single source.
    /// Base chase offset, damping rates, look-ahead/height and the FOV
    /// ladder stay config-driven.
    /// </summary>
    public readonly struct ChaseCameraRigTuning
    {
        /// <summary>Chase Far sits this much further behind Chase Near.</summary>
        public readonly float FarExtraDistanceMeters;
        /// <summary>Chase Far sits this much higher than Chase Near.</summary>
        public readonly float FarExtraHeightMeters;
        /// <summary>
        /// Hood mount in car space. Hero car: hood top ~0.82-0.88 m around
        /// z 0.67-1.42, nose z +2.14, roof 1.49 m, so 1.02 m at z 0.85
        /// clears the hood and keeps it in the lower frame.
        /// </summary>
        public readonly Vector3 HoodOffset;
        /// <summary>Bumper mount in car space, just ahead of the +2.14 m nose.</summary>
        public readonly Vector3 BumperOffset;
        /// <summary>
        /// Critically-damped spring omega = config.positionDamping * this.
        /// A zeta=1 spring at omega = rate settles roughly twice as slowly
        /// as the old exponential lerp at the same rate, hence 2.
        /// </summary>
        public readonly float PositionSpringOmegaScale;
        /// <summary>Look-point spring omega = config.rotationDamping * this.</summary>
        public readonly float LookSpringOmegaScale;
        /// <summary>FOV spring omega = config.fieldOfViewDamping * this.</summary>
        public readonly float FieldOfViewSpringOmegaScale;
        /// <summary>Extra forward look-ahead at top speed, on top of config.</summary>
        public readonly float SpeedLookAheadExtraMeters;
        /// <summary>Look-target lateral shift at full steering lock (top speed).</summary>
        public readonly float SteerLookAheadMeters;
        /// <summary>Look-target lateral shift per m/s of lateral velocity.</summary>
        public readonly float VelocityLookAheadSeconds;
        /// <summary>Hard clamp for combined corner look-ahead lateral shift.</summary>
        public readonly float MaxLookAheadLateralMeters;
        /// <summary>Camera lateral offset per m/s of drift slip beyond deadzone.</summary>
        public readonly float DriftLateralGainSeconds;
        /// <summary>Slip (m/s) ignored before the drift offset engages.</summary>
        public readonly float DriftLateralDeadzoneMetersPerSecond;
        /// <summary>Hard clamp for the drift lateral camera offset.</summary>
        public readonly float DriftLateralMaxMeters;
        /// <summary>Exponential rate for the drift blend in/out (no pop on toggle).</summary>
        public readonly float DriftBlendRatePerSecond;
        /// <summary>Exponential rate smoothing raw (binary) steering for look-ahead.</summary>
        public readonly float SteerSmoothingRatePerSecond;
        /// <summary>Beyond this rig error (teleport/reset/photo exit) snap, do not swoop.</summary>
        public readonly float SnapDistanceMeters;

        public ChaseCameraRigTuning(
            float farExtraDistanceMeters,
            float farExtraHeightMeters,
            Vector3 hoodOffset,
            Vector3 bumperOffset,
            float positionSpringOmegaScale,
            float lookSpringOmegaScale,
            float fieldOfViewSpringOmegaScale,
            float speedLookAheadExtraMeters,
            float steerLookAheadMeters,
            float velocityLookAheadSeconds,
            float maxLookAheadLateralMeters,
            float driftLateralGainSeconds,
            float driftLateralDeadzoneMetersPerSecond,
            float driftLateralMaxMeters,
            float driftBlendRatePerSecond,
            float steerSmoothingRatePerSecond,
            float snapDistanceMeters)
        {
            FarExtraDistanceMeters = farExtraDistanceMeters;
            FarExtraHeightMeters = farExtraHeightMeters;
            HoodOffset = hoodOffset;
            BumperOffset = bumperOffset;
            PositionSpringOmegaScale = positionSpringOmegaScale;
            LookSpringOmegaScale = lookSpringOmegaScale;
            FieldOfViewSpringOmegaScale = fieldOfViewSpringOmegaScale;
            SpeedLookAheadExtraMeters = speedLookAheadExtraMeters;
            SteerLookAheadMeters = steerLookAheadMeters;
            VelocityLookAheadSeconds = velocityLookAheadSeconds;
            MaxLookAheadLateralMeters = maxLookAheadLateralMeters;
            DriftLateralGainSeconds = driftLateralGainSeconds;
            DriftLateralDeadzoneMetersPerSecond = driftLateralDeadzoneMetersPerSecond;
            DriftLateralMaxMeters = driftLateralMaxMeters;
            DriftBlendRatePerSecond = driftBlendRatePerSecond;
            SteerSmoothingRatePerSecond = steerSmoothingRatePerSecond;
            SnapDistanceMeters = snapDistanceMeters;
        }

        public static ChaseCameraRigTuning Default => new ChaseCameraRigTuning(
            farExtraDistanceMeters: 2.4f,
            farExtraHeightMeters: 0.7f,
            hoodOffset: new Vector3(0f, 1.02f, 0.85f),
            bumperOffset: new Vector3(0f, 0.55f, 2.30f),
            positionSpringOmegaScale: 2f,
            lookSpringOmegaScale: 1f,
            fieldOfViewSpringOmegaScale: 2f,
            speedLookAheadExtraMeters: 6f,
            steerLookAheadMeters: 2.4f,
            velocityLookAheadSeconds: 0.14f,
            maxLookAheadLateralMeters: 3.6f,
            driftLateralGainSeconds: 0.18f,
            driftLateralDeadzoneMetersPerSecond: 1.5f,
            driftLateralMaxMeters: 1.2f,
            driftBlendRatePerSecond: 5f,
            steerSmoothingRatePerSecond: 7f,
            snapDistanceMeters: 20f);
    }

    /// <summary>
    /// U3D-CAM-001/002 + Q3-CAMERA-001: pure chase-rig math, separated from
    /// the MonoBehaviour so the presentation rules can be unit-tested
    /// without a scene.
    ///
    /// Audit findings this closes:
    /// - The old rig inherited the vehicle's pitch/roll through
    ///   Transform.TransformPoint, so the frame rolled rigidly with the car body
    ///   and read as flat/rigid. Desired position is now built from a yaw-only
    ///   heading basis with world up (attached hood/bumper views excepted:
    ///   they are rigid mounts and use the full car orientation).
    /// - FOV only had a binary normal/nitro switch and used a frame-rate
    ///   dependent lerp factor. FOV is now speed-responsive (normal -> high
    ///   speed, nitro as the ceiling, small drift boost).
    /// - Obstruction pull-in snapped instantly and recovered instantly when the
    ///   occluder cleared. Distance is now pulled in fast and recovered slowly.
    /// - Q3: exponential position follow lagged speed/rate behind the desired
    ///   point (~6.9 m at the 48 m/s top speed with rate 7), so framing and
    ///   pull-back were mostly uncontrolled lag. Follow is now an exact
    ///   critically-damped (zeta=1) spring with target-velocity feedforward:
    ///   zero steady-state lag at constant velocity, no overshoot on offsets.
    /// - Q3: look-ahead was a fixed forward point. It now grows with speed
    ///   and shifts laterally with steering + lateral velocity (corner
    ///   look-ahead), and drifting offsets the camera laterally against the
    ///   slip so the travel direction stays framed.
    /// </summary>
    public static class ChaseCameraRigPolicy
    {
        /// <summary>NFS section 4 FOV ladder: rest value (config.normalFieldOfView).</summary>
        public const float NfsNormalFieldOfView = 62f;
        /// <summary>
        /// NFS section 4 FOV ladder: top-speed/nitro ceiling
        /// (config.highSpeedFieldOfView and config.nitroFieldOfView).
        /// </summary>
        public const float NfsTopSpeedFieldOfView = 78f;

        /// <summary>Frame-rate independent exponential damping factor in [0, 1].</summary>
        public static float DampingFactor(float ratePerSecond, float deltaTime)
        {
            if (ratePerSecond <= 0f || deltaTime <= 0f)
                return 0f;
            return 1f - Mathf.Exp(-ratePerSecond * deltaTime);
        }

        /// <summary>Absolute speed normalized against the tuning reference, in [0, 1].</summary>
        public static float Speed01(float speedKph, float referenceKph)
        {
            if (referenceKph <= 0f)
                return 0f;
            return Mathf.Clamp01(Mathf.Abs(speedKph) / referenceKph);
        }

        /// <summary>Next view in the cycle ChaseNear -> ChaseFar -> Hood -> Bumper.</summary>
        public static ChaseCameraViewMode NextMode(ChaseCameraViewMode mode)
        {
            switch (mode)
            {
                case ChaseCameraViewMode.ChaseNear: return ChaseCameraViewMode.ChaseFar;
                case ChaseCameraViewMode.ChaseFar: return ChaseCameraViewMode.Hood;
                case ChaseCameraViewMode.Hood: return ChaseCameraViewMode.Bumper;
                default: return ChaseCameraViewMode.ChaseNear;
            }
        }

        /// <summary>Hood/bumper are rigid car mounts, not sprung chase positions.</summary>
        public static bool IsAttachedView(ChaseCameraViewMode mode)
        {
            return mode == ChaseCameraViewMode.Hood || mode == ChaseCameraViewMode.Bumper;
        }

        /// <summary>
        /// Rig offset in car space for a view mode. Chase Near is exactly the
        /// config offset; Chase Far derives from it so config tuning still
        /// drives both chase views. Speed pull-back and drift offset are
        /// applied on top of chase offsets only (attached views never swim).
        /// </summary>
        public static Vector3 ResolveModeOffset(
            ChaseCameraViewMode mode,
            Vector3 configOffset,
            ChaseCameraRigTuning tuning)
        {
            switch (mode)
            {
                case ChaseCameraViewMode.ChaseFar:
                    return new Vector3(
                        configOffset.x,
                        configOffset.y + Mathf.Max(0f, tuning.FarExtraHeightMeters),
                        configOffset.z - Mathf.Max(0f, tuning.FarExtraDistanceMeters));
                case ChaseCameraViewMode.Hood:
                    return tuning.HoodOffset;
                case ChaseCameraViewMode.Bumper:
                    return tuning.BumperOffset;
                default:
                    return configOffset;
            }
        }

        /// <summary>
        /// Exact critically-damped (zeta=1) spring step toward a target
        /// moving at <paramref name="targetVelocity"/> (feedforward).
        /// <paramref name="target"/> is the desired point at the end of the
        /// step; the offset is measured against where that point was at the
        /// start of the step (target - targetVelocity * deltaTime), which
        /// is what makes the feedforward exact. The offset dynamics are
        /// analytic, so the step is frame-rate independent, never overshoots
        /// a stationary target, and has zero steady-state lag behind a
        /// constant-velocity target -- unlike the old exponential lerp,
        /// which trailed speed/rate metres behind.
        /// </summary>
        public static Vector3 CriticallyDampedStep(
            Vector3 current,
            Vector3 velocity,
            Vector3 target,
            Vector3 targetVelocity,
            float omega,
            float deltaTime,
            out Vector3 newVelocity)
        {
            newVelocity = velocity;
            if (omega <= 0f || deltaTime <= 0f)
                return current;

            var offset = current - (target - targetVelocity * deltaTime);
            var relativeVelocity = velocity - targetVelocity;
            var decay = Mathf.Exp(-omega * deltaTime);
            var temp = (relativeVelocity + offset * omega) * deltaTime;
            var newOffset = (offset + temp) * decay;
            newVelocity = targetVelocity + (relativeVelocity - temp * omega) * decay;
            return target + newOffset;
        }

        /// <summary>Scalar critically-damped spring step (FOV), zeta=1, no overshoot.</summary>
        public static float CriticallyDampedStep(
            float current,
            float velocity,
            float target,
            float omega,
            float deltaTime,
            out float newVelocity)
        {
            newVelocity = velocity;
            if (omega <= 0f || deltaTime <= 0f)
                return current;

            var offset = current - target;
            var decay = Mathf.Exp(-omega * deltaTime);
            var temp = (velocity + offset * omega) * deltaTime;
            newVelocity = (velocity - temp * omega) * decay;
            return target + (offset + temp) * decay;
        }

        /// <summary>
        /// Target FOV: normal at rest, easing to the high-speed value with speed,
        /// nitro raises the floor to the nitro value, drifting adds a small boost.
        /// The result never exceeds the nitro ceiling. With the NFS section 4
        /// ladder (62 -> 78) that is 62 at rest and 78 at top speed or nitro.
        /// </summary>
        public static float ResolveFieldOfView(
            float normalFieldOfView,
            float highSpeedFieldOfView,
            float nitroFieldOfView,
            float driftBoost,
            float speed01,
            bool nitroActive,
            bool drifting)
        {
            var eased = SmoothStep(Mathf.Clamp01(speed01));
            var target = Mathf.Lerp(normalFieldOfView, highSpeedFieldOfView, eased);
            if (nitroActive)
                target = Mathf.Max(target, nitroFieldOfView);
            if (drifting)
                target += Mathf.Max(0f, driftBoost);
            return Mathf.Min(target, nitroFieldOfView);
        }

        /// <summary>
        /// Speed stretches the rig slightly backwards and upwards so the vehicle
        /// stays framed with more road visible instead of filling the screen.
        /// </summary>
        public static Vector3 ResolveOffset(
            Vector3 baseOffset,
            float speed01,
            float highSpeedExtraDistance,
            float highSpeedExtraHeight)
        {
            var eased = SmoothStep(Mathf.Clamp01(speed01));
            return new Vector3(
                baseOffset.x,
                baseOffset.y + Mathf.Max(0f, highSpeedExtraHeight) * eased,
                baseOffset.z - Mathf.Max(0f, highSpeedExtraDistance) * eased);
        }

        /// <summary>
        /// Desired camera position from a yaw-only heading: vehicle pitch and
        /// roll never tilt the camera, only its heading steers the rig.
        /// </summary>
        public static Vector3 ResolveDesiredPosition(
            Vector3 targetPosition,
            Vector3 targetForward,
            Vector3 offset)
        {
            var forward = FlattenNormalized(targetForward);
            var right = RightOf(forward);
            return targetPosition
                + right * offset.x
                + Vector3.up * offset.y
                + forward * offset.z;
        }

        /// <summary>
        /// Desired position for attached (hood/bumper) views: rigid mount in
        /// full car orientation so the hood/nose stays fixed in frame.
        /// </summary>
        public static Vector3 ResolveAttachedPosition(
            Vector3 targetPosition,
            Quaternion targetRotation,
            Vector3 offset)
        {
            return targetPosition + targetRotation * offset;
        }

        /// <summary>Signed lateral velocity (m/s) in the yaw-only car basis; + is to the car's right.</summary>
        public static float LateralSlip(Vector3 velocity, Vector3 targetForward)
        {
            var forward = FlattenNormalized(targetForward);
            return Vector3.Dot(velocity, RightOf(forward));
        }

        /// <summary>
        /// Drift lateral camera offset (car-space x). The camera shifts
        /// against the slip -- toward the outside of the slide -- so it ends
        /// up behind the travel direction instead of behind the nose, and
        /// the road ahead stays framed while the car sits at a slip angle.
        /// <paramref name="driftBlend"/> (0..1) fades it with drift state so
        /// toggling IsDrifting never pops the rig sideways.
        /// </summary>
        public static float ResolveDriftLateralOffset(
            float lateralSlipMetersPerSecond,
            float driftBlend,
            ChaseCameraRigTuning tuning)
        {
            var excess = Mathf.Max(
                0f,
                Mathf.Abs(lateralSlipMetersPerSecond)
                    - Mathf.Max(0f, tuning.DriftLateralDeadzoneMetersPerSecond));
            var offset = -Mathf.Sign(lateralSlipMetersPerSecond)
                * excess
                * Mathf.Max(0f, tuning.DriftLateralGainSeconds)
                * Mathf.Clamp01(driftBlend);
            var max = Mathf.Max(0f, tuning.DriftLateralMaxMeters);
            return Mathf.Clamp(offset, -max, max);
        }

        /// <summary>Forward look-ahead distance: config base plus a speed stretch.</summary>
        public static float ResolveLookAheadMeters(
            float baseLookAheadMeters,
            float speed01,
            ChaseCameraRigTuning tuning)
        {
            var eased = SmoothStep(Mathf.Clamp01(speed01));
            return Mathf.Max(0f, baseLookAheadMeters)
                + Mathf.Max(0f, tuning.SpeedLookAheadExtraMeters) * eased;
        }

        /// <summary>
        /// Corner look-ahead lateral shift (car-space x, + looks right):
        /// steering anticipates the corner (scaled in with speed so lock at
        /// a standstill does not swing the frame) and lateral velocity looks
        /// toward where the car is actually travelling, which is what keeps
        /// the exit framed mid-drift. Combined shift is hard-clamped.
        /// </summary>
        public static float ResolveLookAheadLateral(
            float steerInput,
            float lateralVelocityMetersPerSecond,
            float speed01,
            ChaseCameraRigTuning tuning)
        {
            var speedScale = 0.35f + 0.65f * SmoothStep(Mathf.Clamp01(speed01));
            var lateral = Mathf.Clamp(steerInput, -1f, 1f)
                    * Mathf.Max(0f, tuning.SteerLookAheadMeters) * speedScale
                + lateralVelocityMetersPerSecond
                    * Mathf.Max(0f, tuning.VelocityLookAheadSeconds);
            var max = Mathf.Max(0f, tuning.MaxLookAheadLateralMeters);
            return Mathf.Clamp(lateral, -max, max);
        }

        /// <summary>Look target ahead of the vehicle, raised above its center.</summary>
        public static Vector3 ResolveLookTarget(
            Vector3 targetPosition,
            Vector3 targetForward,
            float lookAheadMeters,
            float lookHeightMeters)
        {
            return ResolveLookTarget(
                targetPosition, targetForward, lookAheadMeters, lookHeightMeters, 0f);
        }

        /// <summary>
        /// Look target ahead of the vehicle with a corner look-ahead lateral
        /// shift in the yaw-only car basis (+ shifts the gaze to the car's right).
        /// </summary>
        public static Vector3 ResolveLookTarget(
            Vector3 targetPosition,
            Vector3 targetForward,
            float lookAheadMeters,
            float lookHeightMeters,
            float lateralMeters)
        {
            var forward = FlattenNormalized(targetForward);
            return targetPosition
                + forward * Mathf.Max(0f, lookAheadMeters)
                + RightOf(forward) * lateralMeters
                + Vector3.up * lookHeightMeters;
        }

        /// <summary>
        /// Look target for attached views, in full car orientation so the
        /// gaze pitches with the car and the hood/nose stays fixed in frame.
        /// Height matches the mount height, keeping the gaze level with the car.
        /// </summary>
        public static Vector3 ResolveAttachedLookTarget(
            Vector3 targetPosition,
            Quaternion targetRotation,
            float lookAheadMeters,
            float mountHeightMeters,
            float lateralMeters)
        {
            return targetPosition + targetRotation * new Vector3(
                lateralMeters,
                mountHeightMeters,
                Mathf.Max(0f, lookAheadMeters));
        }

        /// <summary>
        /// Obstruction distance: pull in immediately so geometry never clips
        /// the near plane, recover slowly so clearing an occluder does not pop
        /// the camera backwards. A negative
        /// <paramref name="nearestHitDistance"/> means "no obstruction".
        /// </summary>
        public static float ResolveObstructedDistance(
            float currentDistance,
            float desiredDistance,
            float nearestHitDistance,
            float surfacePadding,
            float minimumDistance,
            float recoverRatePerSecond,
            float deltaTime)
        {
            var ceiling = Mathf.Max(minimumDistance, desiredDistance);
            var target = ceiling;
            if (nearestHitDistance >= 0f)
                target = Mathf.Clamp(nearestHitDistance - surfacePadding, minimumDistance, ceiling);

            var current = Mathf.Clamp(currentDistance, minimumDistance, ceiling);
            if (target < current)
                return target;
            return Mathf.Lerp(current, target, DampingFactor(recoverRatePerSecond, deltaTime));
        }

        private static float SmoothStep(float value)
        {
            return value * value * (3f - 2f * value);
        }

        private static Vector3 RightOf(Vector3 flatForward)
        {
            return new Vector3(flatForward.z, 0f, -flatForward.x);
        }

        private static Vector3 FlattenNormalized(Vector3 forward)
        {
            var flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude > 0.000001f ? flat.normalized : Vector3.forward;
        }
    }
}
