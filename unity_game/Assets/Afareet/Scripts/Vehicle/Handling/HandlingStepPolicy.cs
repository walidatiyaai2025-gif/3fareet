using System;

namespace Afareet.Vehicle.Handling
{
    /// <summary>Everything the handling step needs to know about the car now.</summary>
    public readonly struct HandlingVehicleState
    {
        public HandlingVehicleState(
            float forwardSpeedMetersPerSecond,
            float lateralSpeedMetersPerSecond,
            float verticalSpeedMetersPerSecond,
            bool grounded,
            HandlingSurface surface)
        {
            ForwardSpeedMetersPerSecond = forwardSpeedMetersPerSecond;
            LateralSpeedMetersPerSecond = lateralSpeedMetersPerSecond;
            VerticalSpeedMetersPerSecond = verticalSpeedMetersPerSecond;
            Grounded = grounded;
            Surface = surface;
        }

        /// <summary>Signed, car-local: + forward.</summary>
        public float ForwardSpeedMetersPerSecond { get; }
        /// <summary>Signed, car-local: + sliding toward car's right.</summary>
        public float LateralSpeedMetersPerSecond { get; }
        public float VerticalSpeedMetersPerSecond { get; }
        public bool Grounded { get; }
        public HandlingSurface Surface { get; }
    }

    /// <summary>
    /// Persistent handling state carried between physics steps. Owned by
    /// the adapter (one per car); policies mutate a copy and return it.
    /// </summary>
    public struct HandlingState
    {
        public DriftState Drift;
        public NitroState Nitro;
        public AirborneState Air;
        public float HandbrakeEngagement;
        public float SmoothedSteer;
        public float ControlLockRemainingSeconds;
        public float ExitBoostRemainingSeconds;
        /// <summary>Last step's accelerations, feeding weight transfer.</summary>
        public float LastLongitudinalAcceleration;
        public float LastLateralAcceleration;
        public SurfaceResponse BlendedSurface;
        public bool SurfaceInitialised;

        public static HandlingState Fresh()
        {
            return new HandlingState
            {
                Drift = DriftState.Neutral(),
                Nitro = NitroState.Full(),
                Air = AirborneState.Grounded(),
                HandbrakeEngagement = 0f,
                SmoothedSteer = 0f,
                ControlLockRemainingSeconds = 0f,
                ExitBoostRemainingSeconds = 0f,
                LastLongitudinalAcceleration = 0f,
                LastLateralAcceleration = 0f,
                SurfaceInitialised = false
            };
        }
    }

    public readonly struct HandlingStepResult
    {
        public HandlingStepResult(
            HandlingState state,
            float longitudinalAccelerationMetersPerSecondSquared,
            float yawRateDegreesPerSecond,
            float lateralGripPerSecond,
            float effectiveTopSpeedMetersPerSecond,
            AxleLoads loads,
            float slipAngleDegrees,
            float fovDeltaDegrees,
            float shakeAmplitude,
            float exhaustIntensity,
            float sprayIntensity,
            DriftStepResult drift,
            NitroStepResult nitro,
            AirborneStepResult air,
            HandbrakeStepResult handbrake)
        {
            State = state;
            LongitudinalAccelerationMetersPerSecondSquared = longitudinalAccelerationMetersPerSecondSquared;
            YawRateDegreesPerSecond = yawRateDegreesPerSecond;
            LateralGripPerSecond = lateralGripPerSecond;
            EffectiveTopSpeedMetersPerSecond = effectiveTopSpeedMetersPerSecond;
            Loads = loads;
            SlipAngleDegrees = slipAngleDegrees;
            FovDeltaDegrees = fovDeltaDegrees;
            ShakeAmplitude = shakeAmplitude;
            ExhaustIntensity = exhaustIntensity;
            SprayIntensity = sprayIntensity;
            Drift = drift;
            Nitro = nitro;
            Air = air;
            Handbrake = handbrake;
        }

        public HandlingState State { get; }
        /// <summary>Apply along car forward (ForceMode.Acceleration).</summary>
        public float LongitudinalAccelerationMetersPerSecondSquared { get; }
        /// <summary>Rotate the car by this rate around Y (degrees/second).</summary>
        public float YawRateDegreesPerSecond { get; }
        /// <summary>
        /// Decay local lateral velocity toward 0 at this rate (1/s):
        /// lateral *= exp(-grip * dt). This is the tyre model.
        /// </summary>
        public float LateralGripPerSecond { get; }
        public float EffectiveTopSpeedMetersPerSecond { get; }
        public AxleLoads Loads { get; }
        public float SlipAngleDegrees { get; }
        /// <summary>Presentation hooks for camera/post/VFX layers.</summary>
        public float FovDeltaDegrees { get; }
        public float ShakeAmplitude { get; }
        public float ExhaustIntensity { get; }
        public float SprayIntensity { get; }
        public DriftStepResult Drift { get; }
        public NitroStepResult Nitro { get; }
        public AirborneStepResult Air { get; }
        public HandbrakeStepResult Handbrake { get; }
        public bool IsDrifting => Drift.IsDrifting;
        public bool NitroActive => Nitro.IsActive;
    }

    /// <summary>
    /// The arcade-sim hybrid step: weight transfer feeds traction and
    /// steering bite, the drift/handbrake/nitro/airborne policies compose
    /// into one longitudinal acceleration, one yaw rate and one lateral
    /// grip rate. Pure and deterministic — same inputs, same outputs — so
    /// AI rivals and replays can run the identical model as the player.
    /// </summary>
    public static class HandlingStepPolicy
    {
        public const float ExitBoostForceMetersPerSecondSquared = 11f;
        public const float ExitBoostSeconds = 0.7f;
        public const float ExitBoostNitroGrant = 0.08f;
        /// <summary>Engine-braking decel with the throttle released
        /// (m/s^2 at a crawl, plus a speed-proportional term). Zero
        /// throttle must bring the car to a stop on the flat: surface
        /// rolling drag alone (0.4 on asphalt) let it roll on almost
        /// forever, which read as the car driving itself.</summary>
        public const float CoastDecelerationBase = 3.2f;
        public const float CoastDecelerationPerSpeed = 0.09f;

        public static float CoastDeceleration(float speedMetersPerSecond)
        {
            return CoastDecelerationBase
                   + CoastDecelerationPerSpeed
                   * Math.Abs(speedMetersPerSecond);
        }

        /// <summary>Extra FOV at top speed even without nitro.</summary>
        public const float SpeedFovDeltaDegrees = 4f;

        /// <summary>
        /// Steering slew using profile rates. Callers feeding raw binary
        /// input (touch buttons, AI waypoints) run steer through this;
        /// analogue devices may pass their conditioned value directly and
        /// skip it.
        /// </summary>
        public static float SlewSteer(
            CarClassTuningProfile profile,
            float current,
            float target,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (deltaTime <= 0f)
                return HandlingMath.Clamp(current, -1f, 1f);
            var clampedTarget = HandlingMath.Clamp(target, -1f, 1f);
            var winding = Math.Abs(clampedTarget) > Math.Abs(current)
                          || HandlingMath.Sign(clampedTarget) != HandlingMath.Sign(current);
            var rate = winding ? profile.SteerAttackPerSecond : profile.SteerReleasePerSecond;
            return HandlingMath.MoveTowards(current, clampedTarget, rate * deltaTime);
        }

        public static HandlingStepResult Step(
            HandlingState state,
            CarClassTuningProfile profile,
            HandlingVehicleState vehicle,
            ConditionedDriveInput input,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (deltaTime <= 0f)
                deltaTime = 0f;

            var forwardSpeed = vehicle.ForwardSpeedMetersPerSecond;
            var speed = Math.Abs(forwardSpeed);
            var speedRatio = HandlingMath.Clamp01(speed / profile.MaxSpeedMetersPerSecond);
            var slipAngle = DriftModelPolicy.SlipAngleDegrees(
                vehicle.LateralSpeedMetersPerSecond, forwardSpeed);

            // ---- Surface (blended across edges) -------------------------
            var targetSurface = SurfaceGripPolicy.ResponseAtSpeed(vehicle.Surface, forwardSpeed);
            if (!state.SurfaceInitialised)
            {
                state.BlendedSurface = targetSurface;
                state.SurfaceInitialised = true;
            }
            else if (deltaTime > 0f)
            {
                var blendT = HandlingMath.Clamp01(deltaTime / SurfaceGripPolicy.SurfaceBlendSeconds);
                state.BlendedSurface = SurfaceGripPolicy.Blend(state.BlendedSurface, targetSurface, blendT);
            }
            var surface = state.BlendedSurface;

            // ---- Control lock (crash/landing recovery) ------------------
            var controlScale = 1f;
            if (state.ControlLockRemainingSeconds > 0f)
            {
                state.ControlLockRemainingSeconds =
                    Math.Max(state.ControlLockRemainingSeconds - deltaTime, 0f);
                controlScale = 0.25f;
            }
            var steer = HandlingMath.Clamp(input.Steer, -1f, 1f) * controlScale;
            var throttle = HandlingMath.Clamp(input.Throttle, -1f, 1f) * controlScale;
            var brake = HandlingMath.Clamp01(input.Brake);

            // ---- Weight transfer from last step's accelerations ---------
            var loads = WeightTransferPolicy.ComputeLoads(
                profile,
                state.LastLongitudinalAcceleration,
                state.LastLateralAcceleration);

            // ---- Airborne ------------------------------------------------
            var air = AirbornePolicy.Step(
                state.Air,
                vehicle.Grounded,
                vehicle.VerticalSpeedMetersPerSecond,
                slipAngle,
                steer,
                throttle,
                brake > 0.5f,
                deltaTime);
            state.Air = air.State;
            if (air.ControlLockSeconds > 0f)
                state.ControlLockRemainingSeconds =
                    Math.Max(state.ControlLockRemainingSeconds, air.ControlLockSeconds);

            // ---- Handbrake ----------------------------------------------
            state.HandbrakeEngagement = HandbrakePolicy.AdvanceEngagement(
                state.HandbrakeEngagement, input.Handbrake && vehicle.Grounded, deltaTime);
            var handbrake = HandbrakePolicy.Step(
                profile, state.HandbrakeEngagement, forwardSpeed, steer, surface.GripMultiplier);

            // ---- Drift ----------------------------------------------------
            var drift = DriftModelPolicy.Step(
                state.Drift,
                profile,
                forwardSpeed,
                slipAngle,
                steer,
                throttle,
                handbrake.RearLocked || (input.Handbrake && vehicle.Grounded),
                surface.GripMultiplier,
                surface.DriftEase,
                vehicle.Grounded ? deltaTime : 0f);
            state.Drift = drift.State;
            if (drift.ExitBoostEligible)
            {
                state.ExitBoostRemainingSeconds = ExitBoostSeconds;
                if (state.Nitro.Phase == NitroPhase.Ready)
                    state.Nitro.Energy = HandlingMath.Clamp01(state.Nitro.Energy + ExitBoostNitroGrant);
            }

            // ---- Nitro ----------------------------------------------------
            var refillBonus = NitroBoostPolicy.DriftRefillPerSecond(drift.ScoreRatePerSecond);
            var nitro = NitroBoostPolicy.Step(
                state.Nitro,
                profile,
                input.Nitro,
                vehicle.Grounded,
                forwardSpeed,
                refillBonus,
                deltaTime);
            state.Nitro = nitro.State;
            if (air.JustLanded && state.Nitro.Phase == NitroPhase.Ready)
            {
                // Airtime bonus, gated on landing quality by the policy.
                state.Nitro.Energy = HandlingMath.Clamp01(
                    state.Nitro.Energy + AirbornePolicy.AirtimeRefill(state.Air.LastAirSeconds, air.Landing));
            }

            // ---- Longitudinal ---------------------------------------------
            var longitudinal = 0f;
            if (vehicle.Grounded)
            {
                if (throttle > 0f)
                {
                    // Launch-strong, tapering to top speed; traction from
                    // rear load; surface scales the shove.
                    var taper = AccelerationTaper(speedRatio);
                    var traction = WeightTransferPolicy.LongitudinalTractionScale(profile, loads, true);
                    longitudinal += throttle
                                    * profile.AccelerationMetersPerSecondSquared
                                    * taper
                                    * traction
                                    * surface.AccelerationMultiplier;
                }
                else if (throttle < 0f)
                {
                    // Reverse drive, capped by reverse top speed upstream.
                    longitudinal += throttle * profile.AccelerationMetersPerSecondSquared * 0.45f;
                }

                if (brake > 0f && forwardSpeed > 0.1f)
                {
                    var brakeTraction = WeightTransferPolicy.LongitudinalTractionScale(profile, loads, false);
                    longitudinal -= brake
                                    * profile.BrakeDecelerationMetersPerSecondSquared
                                    * brakeTraction
                                    * surface.BrakeMultiplier;
                }

                longitudinal -= HandlingMath.Sign(forwardSpeed) * handbrake.DecelerationMetersPerSecondSquared;
                longitudinal -= HandlingMath.Sign(forwardSpeed) * drift.SpeedScrubMetersPerSecondSquared;
                longitudinal -= HandlingMath.Sign(forwardSpeed)
                                * surface.RollingDragMetersPerSecondSquared
                                * HandlingMath.InverseLerp(0f, 3f, speed);
                if (throttle == 0f && brake == 0f && !nitro.IsActive)
                {
                    // Released pedals = engine braking to a full stop,
                    // scaled in over the first metres so lifting off at
                    // a crawl is not a jolt, and never strong enough to
                    // push the car backwards through zero (the adapter
                    // standstill hold finishes the stop).
                    longitudinal -= HandlingMath.Sign(forwardSpeed)
                                    * CoastDeceleration(forwardSpeed)
                                    * HandlingMath.InverseLerp(0f, 2f, speed);
                }
            }

            longitudinal += nitro.ForceMetersPerSecondSquared;
            if (state.ExitBoostRemainingSeconds > 0f && vehicle.Grounded)
            {
                longitudinal += ExitBoostForceMetersPerSecondSquared;
                state.ExitBoostRemainingSeconds =
                    Math.Max(state.ExitBoostRemainingSeconds - deltaTime, 0f);
            }

            // ---- Yaw --------------------------------------------------------
            var yawRate = 0f;
            if (vehicle.Grounded)
            {
                var bite = WeightTransferPolicy.SteeringBiteScale(profile, loads);
                var direction = forwardSpeed < -0.5f ? -1f : 1f;
                // No turn-in-place at a standstill, full authority rolling.
                var rollingScale = HandlingMath.InverseLerp(0.4f, 3.5f, speed);
                yawRate += steer
                           * profile.YawRateDegreesPerSecond(speedRatio)
                           * bite
                           * surface.SteeringMultiplier
                           * direction
                           * rollingScale;
                yawRate += drift.YawRateDegreesPerSecond;
                // Handbrake kick only adds rotation the drift model hasn't
                // already asked for, avoiding double-counting the flick.
                if (!drift.IsDrifting)
                    yawRate += handbrake.YawKickDegreesPerSecond;
                yawRate *= Math.Max(air.GripScale, 0.35f);
            }
            else
            {
                yawRate = air.YawRateDegreesPerSecond;
            }

            // ---- Lateral grip ----------------------------------------------
            var downforce = 1f + (profile.DownforceGripAtTopSpeed * speedRatio * speedRatio);
            var grip = drift.GripPerSecond * downforce * air.GripScale;
            if (!drift.IsDrifting && handbrake.Engagement > 0.05f)
                grip *= HandlingMath.Lerp(1f, handbrake.RearGripScale, 0.55f);

            // ---- Remember accelerations for weight transfer -----------------
            state.LastLongitudinalAcceleration = longitudinal;
            state.LastLateralAcceleration =
                HandlingMath.DegreesToRadians(yawRate) * forwardSpeed;

            var topSpeed = profile.MaxSpeedMetersPerSecond * nitro.TopSpeedMultiplier;
            var fovDelta = nitro.FovDeltaDegrees
                           + (SpeedFovDeltaDegrees * speedRatio * speedRatio);
            var shake = Math.Max(nitro.ShakeAmplitude, air.LandingShake);

            return new HandlingStepResult(
                state,
                longitudinal,
                yawRate,
                grip,
                topSpeed,
                loads,
                slipAngle,
                fovDelta,
                shake,
                nitro.ExhaustIntensity,
                vehicle.Grounded ? surface.SprayIntensity * HandlingMath.InverseLerp(2f, 14f, speed) : 0f,
                drift,
                nitro,
                air,
                handbrake);
        }

        /// <summary>
        /// Acceleration taper shared with tests/AI: strong launch fading
        /// toward top speed instead of slamming into the speed clamp.
        /// </summary>
        public static float AccelerationTaper(float speedRatio)
        {
            var t = HandlingMath.Clamp01(speedRatio);
            // 1.12 launch -> 0.40 at top speed: eager off the line,
            // no wall of force mid-range, still pulling at the top.
            return 1.12f - (0.72f * t * t);
        }
    }
}
