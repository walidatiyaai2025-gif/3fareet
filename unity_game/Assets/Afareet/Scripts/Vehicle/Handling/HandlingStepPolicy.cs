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

    /// <summary>Launch mini-game phase (Q2 powertrain).</summary>
    public enum LaunchPhase
    {
        None = 0,
        /// <summary>Brake/handbrake + throttle held at a standstill:
        /// revs climb, wheelspin/smoke build, charge accumulates.</summary>
        Burnout = 1,
        /// <summary>Released (or plain full-throttle start): torque
        /// ramps/boosts while wheelspin decays.</summary>
        Launching = 2
    }

    /// <summary>Persistent powertrain state carried between steps.</summary>
    public struct PowertrainState
    {
        /// <summary>Forward gear 1..GearCount (reverse is reported in the
        /// result, not stored, so returning to forward needs no shift).</summary>
        public int Gear;
        public float EngineRpm;
        public float ShiftRemainingSeconds;
        public LaunchPhase LaunchPhase;
        /// <summary>0..1 burnout charge; consumed by the launch boost.</summary>
        public float BurnoutCharge01;
        public float LaunchElapsedSeconds;
        public float LaunchRemainingSeconds;
        public float LaunchBoostScale;
        public float Wheelspin01;
        public float PreviousThrottle;
        public float AbsPulsePhase;
        /// <summary>False after Fresh/reset: first step snaps gear/RPM to
        /// road speed instead of shifting up from 1st at spawn speed.</summary>
        public bool Initialised;

        public static PowertrainState Fresh()
        {
            return new PowertrainState
            {
                Gear = 1,
                EngineRpm = 0f,
                LaunchBoostScale = 1f,
                Initialised = false
            };
        }
    }

    /// <summary>Powertrain/presentation values from one step: RPM and
    /// gear for audio/HUD, shift kick, launch/burnout, ABS, braking
    /// distance estimate, and the tyre-curve/combined-slip scales that
    /// were actually applied. Values only; presentation stays outside.</summary>
    public readonly struct PowertrainStepResult
    {
        public PowertrainStepResult(
            int gear, float engineRpm, float rpmFraction,
            bool isShifting, bool justShiftedUp, bool justShiftedDown,
            float shiftKick01, LaunchPhase launchPhase,
            float burnoutCharge01, float wheelspin01,
            float driveTorqueScale, bool reverseEngaged,
            bool absActive, float absPulse01,
            float estimatedBrakingDistanceMeters,
            float gripCurveScale, float combinedSlipScale)
        {
            Gear = gear;
            EngineRpm = engineRpm;
            RpmFraction = rpmFraction;
            IsShifting = isShifting;
            JustShiftedUp = justShiftedUp;
            JustShiftedDown = justShiftedDown;
            ShiftKick01 = shiftKick01;
            LaunchPhase = launchPhase;
            BurnoutCharge01 = burnoutCharge01;
            Wheelspin01 = wheelspin01;
            DriveTorqueScale = driveTorqueScale;
            ReverseEngaged = reverseEngaged;
            AbsActive = absActive;
            AbsPulse01 = absPulse01;
            EstimatedBrakingDistanceMeters = estimatedBrakingDistanceMeters;
            GripCurveScale = gripCurveScale;
            CombinedSlipScale = combinedSlipScale;
        }

        /// <summary>-1 reverse, 1..GearCount forward.</summary>
        public int Gear { get; }
        public float EngineRpm { get; }
        /// <summary>EngineRpm / redline, 0..1, for audio/HUD layers.</summary>
        public float RpmFraction { get; }
        public bool IsShifting { get; }
        public bool JustShiftedUp { get; }
        public bool JustShiftedDown { get; }
        /// <summary>1 at shift start decaying to 0: audio/visual kick.</summary>
        public float ShiftKick01 { get; }
        public LaunchPhase LaunchPhase { get; }
        public float BurnoutCharge01 { get; }
        /// <summary>0..1 tyre smoke / wheelspin presentation hook.</summary>
        public float Wheelspin01 { get; }
        /// <summary>Torque scale applied to forward drive this step
        /// (shift cut, launch ramp/boost, burnout).</summary>
        public float DriveTorqueScale { get; }
        public bool ReverseEngaged { get; }
        public bool AbsActive { get; }
        public float AbsPulse01 { get; }
        /// <summary>Full-brake stopping distance from current forward
        /// speed on the current surface, metres.</summary>
        public float EstimatedBrakingDistanceMeters { get; }
        /// <summary>Tyre grip-curve decay scale applied (1 inside the
        /// peak slip angle, falling to the residual past breakaway).</summary>
        public float GripCurveScale { get; }
        /// <summary>Friction-circle scale applied to longitudinal demand
        /// and lateral grip (1 inside the circle).</summary>
        public float CombinedSlipScale { get; }
        public bool JustShifted => JustShiftedUp || JustShiftedDown;
        public bool IsBurningOut => LaunchPhase == LaunchPhase.Burnout;
    }

    /// <summary>
    /// Caller-measured signals the handling step cannot know itself:
    /// clean-racing streak time and drafting/slipstream strength
    /// (opponent proximity). Forwarded into the nitro meter sources
    /// and slipstream acceleration; <see cref="None"/> preserves the
    /// legacy drift-only refill exactly.
    /// </summary>
    public readonly struct HandlingExternalSignals
    {
        public HandlingExternalSignals(
            float secondsSinceContact, float draftingStrength01)
        {
            SecondsSinceContact = secondsSinceContact;
            DraftingStrength01 = draftingStrength01;
        }

        public float SecondsSinceContact { get; }
        /// <summary>From NitroBoostPolicy.DraftingStrength, 0..1.</summary>
        public float DraftingStrength01 { get; }
        public static HandlingExternalSignals None =>
            new HandlingExternalSignals(0f, 0f);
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
        public PowertrainState Powertrain;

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
                SurfaceInitialised = false,
                Powertrain = PowertrainState.Fresh()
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
            : this(state, longitudinalAccelerationMetersPerSecondSquared,
                yawRateDegreesPerSecond, lateralGripPerSecond,
                effectiveTopSpeedMetersPerSecond, loads, slipAngleDegrees,
                fovDeltaDegrees, shakeAmplitude, exhaustIntensity,
                sprayIntensity, drift, nitro, air, handbrake,
                default, 0f, 0f)
        {
        }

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
            HandbrakeStepResult handbrake,
            PowertrainStepResult powertrain,
            float slipstreamStrength01,
            float nitroMeterBonusRefillPerSecond)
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
            Powertrain = powertrain;
            SlipstreamStrength01 = slipstreamStrength01;
            NitroMeterBonusRefillPerSecond = nitroMeterBonusRefillPerSecond;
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
        /// <summary>RPM/gear/shift/launch/ABS/braking-distance values.</summary>
        public PowertrainStepResult Powertrain { get; }
        /// <summary>Drafting strength forwarded this step, 0..1.</summary>
        public float SlipstreamStrength01 { get; }
        /// <summary>Capped bonus nitro income applied this step
        /// (drift + clean racing + drafting), energy/second.</summary>
        public float NitroMeterBonusRefillPerSecond { get; }
        // Nitro presentation forwarding (audio/streak layers read the
        // step result without reaching into the nitro sub-result).
        public float NitroAudioIntensity => Nitro.AudioIntensity;
        public float NitroAudioPitchScale => Nitro.AudioPitchScale;
        public float LightStreakIntensity => Nitro.LightStreakIntensity;
        public bool IsDrifting => Drift.IsDrifting;
        public bool NitroActive => Nitro.IsActive;
    }

    /// <summary>
    /// The arcade-sim hybrid step: weight transfer feeds traction and
    /// steering bite, the drift/handbrake/nitro/airborne policies compose
    /// into one longitudinal acceleration, one yaw rate and one lateral
    /// grip rate. Q2 adds the powertrain model (RPM/gear/shift cut,
    /// launch/burnout, brake-reverse transition, ABS, braking distance)
    /// and wires the tyre grip curve + combined-slip friction circle.
    /// Pure and deterministic — same inputs, same outputs — so AI rivals
    /// and replays can run the identical model as the player.
    /// Per-class numbers live in CarClassTuningProfile/PowertrainTuning;
    /// constants here are model shape shared by every class.
    /// </summary>
    public static class HandlingStepPolicy
    {
        public const float ExitBoostForceMetersPerSecondSquared = 11f;
        public const float ExitBoostSeconds = 0.7f;
        public const float ExitBoostNitroGrant = 0.08f;
        /// <summary>Extra FOV at top speed even without nitro.</summary>
        public const float SpeedFovDeltaDegrees = 4f;
        /// <summary>Input authority retained during crash/landing lock.</summary>
        public const float ControlLockInputScale = 0.25f;
        /// <summary>Brake pedal reading treated as held for air control.</summary>
        public const float AirborneBrakeHeldThreshold = 0.5f;
        public const float HandbrakeGripEngagementThreshold = 0.05f;
        /// <summary>How much of the handbrake rear-grip cut reaches the
        /// (whole-car) lateral grip rate when not drifting.</summary>
        public const float HandbrakeGripBlend = 0.55f;
        /// <summary>Yaw authority floor while grip is fading (landing).</summary>
        public const float AirGripYawFloor = 0.35f;
        /// <summary>Reverse steering flips only once truly rolling back.</summary>
        public const float ReverseYawSpeedThresholdMetersPerSecond = 0.5f;
        public const float YawRollingStartSpeedMetersPerSecond = 0.4f;
        public const float YawRollingFullSpeedMetersPerSecond = 3.5f;
        /// <summary>Surface rolling drag reaches full strength here.</summary>
        public const float RollingDragFullSpeedMetersPerSecond = 3f;
        public const float SprayStartSpeedMetersPerSecond = 2f;
        public const float SprayFullSpeedMetersPerSecond = 14f;
        /// <summary>Throttle needed to hold a burnout / trigger a launch.</summary>
        public const float LaunchThrottleThreshold = 0.65f;
        public const float BurnoutBrakeThreshold = 0.5f;
        /// <summary>Throttle below this arms the next launch trigger.</summary>
        public const float LaunchArmThrottleThreshold = 0.3f;
        /// <summary>Downshift only below the gear top by this fraction,
        /// so cruising at a shift point does not hunt between gears.</summary>
        public const float DownshiftHysteresisRatio = 0.08f;
        /// <summary>RPM fraction at full reverse speed.</summary>
        public const float ReverseRedlineFraction = 0.65f;
        /// <summary>Airborne rev target at full throttle, fraction of redline.</summary>
        public const float AirborneRevFraction = 0.75f;

        /// <summary>
        /// Steering slew using profile rates. Callers feeding raw binary
        /// input (touch buttons, AI waypoints) run steer through this;
        /// analogue devices may pass their conditioned value directly and
        /// skip it. Non-finite values fail safe to centre.
        /// </summary>
        public static float SlewSteer(
            CarClassTuningProfile profile,
            float current,
            float target,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var safeCurrent = HandlingMath.Clamp(
                HandlingMath.FiniteOr(current, 0f), -1f, 1f);
            if (!HandlingMath.IsFinite(deltaTime) || deltaTime <= 0f)
                return safeCurrent;
            var clampedTarget = HandlingMath.Clamp(
                HandlingMath.FiniteOr(target, 0f), -1f, 1f);
            var winding = Math.Abs(clampedTarget) > Math.Abs(safeCurrent)
                          || HandlingMath.Sign(clampedTarget) != HandlingMath.Sign(safeCurrent);
            var rate = winding ? profile.SteerAttackPerSecond : profile.SteerReleasePerSecond;
            return HandlingMath.MoveTowards(safeCurrent, clampedTarget, rate * deltaTime);
        }

        public static HandlingStepResult Step(
            HandlingState state,
            CarClassTuningProfile profile,
            HandlingVehicleState vehicle,
            ConditionedDriveInput input,
            float deltaTime)
        {
            return Step(state, profile, vehicle, input,
                HandlingExternalSignals.None, deltaTime);
        }

        public static HandlingStepResult Step(
            HandlingState state,
            CarClassTuningProfile profile,
            HandlingVehicleState vehicle,
            ConditionedDriveInput input,
            HandlingExternalSignals signals,
            float deltaTime)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            // Non-finite anything fails safe to neutral instead of
            // pinning a clamp (Clamp maps NaN to its minimum, which for
            // steer/throttle would be full lock / full reverse).
            if (!HandlingMath.IsFinite(deltaTime) || deltaTime < 0f)
                deltaTime = 0f;
            var powertrain = profile.Powertrain;

            var forwardSpeed = HandlingMath.FiniteOr(
                vehicle.ForwardSpeedMetersPerSecond, 0f);
            var lateralSpeed = HandlingMath.FiniteOr(
                vehicle.LateralSpeedMetersPerSecond, 0f);
            var verticalSpeed = HandlingMath.FiniteOr(
                vehicle.VerticalSpeedMetersPerSecond, 0f);
            var surfaceKind = vehicle.Surface >= HandlingSurface.Asphalt
                              && vehicle.Surface <= HandlingSurface.Slippery
                ? vehicle.Surface
                : HandlingSurface.Asphalt;
            var speed = Math.Abs(forwardSpeed);
            var speedRatio = HandlingMath.Clamp01(speed / profile.MaxSpeedMetersPerSecond);
            var slipAngle = DriftModelPolicy.SlipAngleDegrees(lateralSpeed, forwardSpeed);

            state.HandbrakeEngagement = HandlingMath.Clamp01(
                HandlingMath.FiniteOr(state.HandbrakeEngagement, 0f));
            state.SmoothedSteer = HandlingMath.Clamp(
                HandlingMath.FiniteOr(state.SmoothedSteer, 0f), -1f, 1f);
            state.ControlLockRemainingSeconds = Math.Max(
                HandlingMath.FiniteOr(state.ControlLockRemainingSeconds, 0f), 0f);
            state.ExitBoostRemainingSeconds = Math.Max(
                HandlingMath.FiniteOr(state.ExitBoostRemainingSeconds, 0f), 0f);
            state.LastLongitudinalAcceleration = HandlingMath.FiniteOr(
                state.LastLongitudinalAcceleration, 0f);
            state.LastLateralAcceleration = HandlingMath.FiniteOr(
                state.LastLateralAcceleration, 0f);

            // ---- Surface (blended across edges) -------------------------
            var targetSurface = SurfaceGripPolicy.ResponseAtSpeed(surfaceKind, forwardSpeed);
            if (!state.SurfaceInitialised || !IsFiniteSurface(state.BlendedSurface))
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
                controlScale = ControlLockInputScale;
            }
            var steer = HandlingMath.Clamp(
                HandlingMath.FiniteOr(input.Steer, 0f), -1f, 1f) * controlScale;
            var throttle = HandlingMath.Clamp(
                HandlingMath.FiniteOr(input.Throttle, 0f), -1f, 1f) * controlScale;
            var brake = HandlingMath.Clamp01(HandlingMath.FiniteOr(input.Brake, 0f));

            // ---- Weight transfer from last step's accelerations ---------
            var loads = WeightTransferPolicy.ComputeLoads(
                profile,
                state.LastLongitudinalAcceleration,
                state.LastLateralAcceleration);

            // ---- Airborne ------------------------------------------------
            var air = AirbornePolicy.Step(
                state.Air,
                vehicle.Grounded,
                verticalSpeed,
                slipAngle,
                steer,
                throttle,
                brake > AirborneBrakeHeldThreshold,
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

            // ---- Drift (brake forwarded: enables brake-tap initiation) --
            var drift = DriftModelPolicy.Step(
                state.Drift,
                profile,
                forwardSpeed,
                slipAngle,
                steer,
                throttle,
                handbrake.RearLocked || (input.Handbrake && vehicle.Grounded),
                brake,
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

            // ---- Nitro meter sources (drift + clean + drafting) ---------
            var draftingStrength = HandlingMath.Clamp01(
                HandlingMath.FiniteOr(signals.DraftingStrength01, 0f));
            var meterSources = new NitroMeterSources(
                drift.ScoreRatePerSecond,
                NitroBoostPolicy.CleanRacingRefillPerSecond(
                    forwardSpeed,
                    profile.MaxSpeedMetersPerSecond,
                    HandlingMath.FiniteOr(signals.SecondsSinceContact, 0f),
                    vehicle.Grounded),
                draftingStrength);
            var refillBonus = NitroBoostPolicy.BonusRefillPerSecond(meterSources);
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

            // ---- Powertrain (RPM/gear/launch/burnout) -------------------
            var drive = AdvancePowertrain(
                ref state, profile, vehicle.Grounded, forwardSpeed, speedRatio,
                throttle, brake, input.Handbrake, deltaTime);

            // ---- Longitudinal demand (before friction circle) -----------
            var demand = 0f;
            var reverseEngaged = false;
            var absActive = false;
            var absPulse = 0f;
            if (vehicle.Grounded)
            {
                var transition = powertrain.BrakeReverseTransitionSpeedMetersPerSecond;
                var burningOut = drive.LaunchPhase == LaunchPhase.Burnout;
                if (throttle > 0f)
                {
                    // Launch-strong, tapering to top speed; traction from
                    // rear load; surface scales the shove. Torque scale
                    // carries shift cut / launch ramp / burnout.
                    var traction = WeightTransferPolicy.LongitudinalTractionScale(profile, loads, true);
                    demand += throttle
                              * profile.AccelerationMetersPerSecondSquared
                              * AccelerationTaper(profile, speedRatio)
                              * traction
                              * surface.AccelerationMultiplier
                              * drive.TorqueScale;
                }
                else if (throttle < 0f)
                {
                    // Reverse drive (data-driven scale, fading at the
                    // reverse cap instead of slamming into the clamp).
                    reverseEngaged = forwardSpeed <= transition;
                    demand += throttle
                              * profile.AccelerationMetersPerSecondSquared
                              * powertrain.ReverseAccelerationScale
                              * ReverseTaper(profile, forwardSpeed);
                }

                if (brake > 0f && !burningOut)
                {
                    if (forwardSpeed > transition)
                    {
                        // Foot brake. ABS modulates only where lock is a
                        // risk (low-grip surface); dry asphalt is exact.
                        var brakeTraction = WeightTransferPolicy.LongitudinalTractionScale(profile, loads, false);
                        var absScale = 1f;
                        if (speed >= powertrain.AbsMinimumSpeedMetersPerSecond
                            && surface.GripMultiplier < powertrain.AbsSurfaceGripThreshold)
                        {
                            absActive = true;
                            state.Powertrain.AbsPulsePhase = PositiveModulo(
                                state.Powertrain.AbsPulsePhase
                                + (powertrain.AbsPulseFrequencyHz * deltaTime), 1f);
                            absPulse = 0.5f + (0.5f * (float)Math.Sin(
                                2d * Math.PI * state.Powertrain.AbsPulsePhase));
                            absScale = 1f - (powertrain.AbsModulationDepth * absPulse);
                        }
                        demand -= brake
                                  * profile.BrakeDecelerationMetersPerSecondSquared
                                  * brakeTraction
                                  * surface.BrakeMultiplier
                                  * absScale;
                    }
                    else if (forwardSpeed < -transition)
                    {
                        // Rolling backwards: the pedal brakes the reverse
                        // motion instead of accelerating it further.
                        demand += brake
                                  * profile.BrakeDecelerationMetersPerSecondSquared
                                  * surface.BrakeMultiplier;
                    }
                    else if (throttle <= 0f)
                    {
                        // Brake-reverse transition: at/below walking pace
                        // the held pedal becomes reverse drive.
                        reverseEngaged = true;
                        demand -= brake
                                  * profile.AccelerationMetersPerSecondSquared
                                  * powertrain.ReverseAccelerationScale
                                  * ReverseTaper(profile, forwardSpeed);
                    }
                }

                demand -= HandlingMath.Sign(forwardSpeed) * handbrake.DecelerationMetersPerSecondSquared;
                demand -= HandlingMath.Sign(forwardSpeed) * drift.SpeedScrubMetersPerSecondSquared;
                demand -= HandlingMath.Sign(forwardSpeed)
                          * surface.RollingDragMetersPerSecondSquared
                          * HandlingMath.InverseLerp(0f, RollingDragFullSpeedMetersPerSecond, speed);
            }

            // ---- Yaw --------------------------------------------------------
            var yawRate = 0f;
            if (vehicle.Grounded)
            {
                var bite = WeightTransferPolicy.SteeringBiteScale(profile, loads);
                var direction = forwardSpeed < -ReverseYawSpeedThresholdMetersPerSecond ? -1f : 1f;
                // No turn-in-place at a standstill, full authority rolling.
                var rollingScale = HandlingMath.InverseLerp(
                    YawRollingStartSpeedMetersPerSecond,
                    YawRollingFullSpeedMetersPerSecond, speed);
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
                yawRate *= Math.Max(air.GripScale, AirGripYawFloor);
            }
            else
            {
                yawRate = air.YawRateDegreesPerSecond;
            }

            // ---- Tyre grip curve + combined slip (friction circle) ------
            // Inside the peak slip angle the decay grip is untouched;
            // past breakaway it falls toward the residual floor. The
            // drift model owns grip while sliding, so the curve blends
            // out with drift blend instead of double-counting the slide.
            var curveScale = Math.Abs(slipAngle) <= powertrain.TirePeakSlipAngleDegrees
                ? 1f
                : HandlingMath.TireGripCurveScale(
                    slipAngle,
                    powertrain.TirePeakSlipAngleDegrees,
                    powertrain.TireResidualSlipAngleDegrees,
                    powertrain.TireResidualGripFraction);
            var gripCurveScale = HandlingMath.Lerp(
                curveScale, 1f, HandlingMath.Clamp01(state.Drift.Blend));
            var longitudinalCapacity = Math.Max(
                profile.AccelerationMetersPerSecondSquared
                    * powertrain.AccelerationTaperAtLaunch,
                profile.BrakeDecelerationMetersPerSecondSquared);
            var lateralAcceleration = HandlingMath.DegreesToRadians(yawRate) * forwardSpeed;
            var combinedSlipScale = vehicle.Grounded
                ? HandlingMath.CombinedSlipScale(
                    demand / longitudinalCapacity,
                    lateralAcceleration
                        / powertrain.TireLateralCapacityMetersPerSecondSquared)
                : 1f;

            var longitudinal = demand * combinedSlipScale;
            longitudinal += nitro.ForceMetersPerSecondSquared;
            if (vehicle.Grounded && forwardSpeed > 0f)
            {
                // Slipstream drag reduction, stacked after the friction
                // circle (it is reduced drag, not tyre force).
                longitudinal += NitroBoostPolicy
                    .SlipstreamAccelerationMetersPerSecondSquared(draftingStrength);
            }
            if (state.ExitBoostRemainingSeconds > 0f && vehicle.Grounded)
            {
                longitudinal += ExitBoostForceMetersPerSecondSquared;
                state.ExitBoostRemainingSeconds =
                    Math.Max(state.ExitBoostRemainingSeconds - deltaTime, 0f);
            }

            // ---- Lateral grip ----------------------------------------------
            var downforce = 1f + (profile.DownforceGripAtTopSpeed * speedRatio * speedRatio);
            var grip = drift.GripPerSecond * downforce * air.GripScale
                       * gripCurveScale * combinedSlipScale;
            if (!drift.IsDrifting && handbrake.Engagement > HandbrakeGripEngagementThreshold)
                grip *= HandlingMath.Lerp(1f, handbrake.RearGripScale, HandbrakeGripBlend);

            // ---- Remember accelerations for weight transfer -----------------
            state.LastLongitudinalAcceleration = longitudinal;
            state.LastLateralAcceleration = lateralAcceleration;

            var topSpeed = profile.MaxSpeedMetersPerSecond * nitro.TopSpeedMultiplier;
            var fovDelta = nitro.FovDeltaDegrees
                           + (SpeedFovDeltaDegrees * speedRatio * speedRatio);
            var shake = Math.Max(nitro.ShakeAmplitude, air.LandingShake);

            var powertrainResult = new PowertrainStepResult(
                reverseEngaged || forwardSpeed < -powertrain.BrakeReverseTransitionSpeedMetersPerSecond
                    ? -1
                    : state.Powertrain.Gear,
                state.Powertrain.EngineRpm,
                HandlingMath.Clamp01(state.Powertrain.EngineRpm / powertrain.RedlineRpm),
                state.Powertrain.ShiftRemainingSeconds > 0f,
                drive.JustShiftedUp,
                drive.JustShiftedDown,
                drive.ShiftKick01,
                state.Powertrain.LaunchPhase,
                state.Powertrain.BurnoutCharge01,
                state.Powertrain.Wheelspin01,
                drive.TorqueScale,
                reverseEngaged,
                absActive,
                absPulse,
                BrakingDistanceMeters(profile, forwardSpeed, surface.BrakeMultiplier),
                gripCurveScale,
                combinedSlipScale);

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
                vehicle.Grounded ? surface.SprayIntensity * HandlingMath.InverseLerp(SprayStartSpeedMetersPerSecond, SprayFullSpeedMetersPerSecond, speed) : 0f,
                drift,
                nitro,
                air,
                handbrake,
                powertrainResult,
                draftingStrength,
                refillBonus);
        }

        /// <summary>
        /// Acceleration taper shared with tests/AI: strong launch fading
        /// toward top speed instead of slamming into the speed clamp.
        /// Legacy Street shape (1.18 at launch, 0.38 at top speed); the
        /// step itself uses the per-class profile overload below — this
        /// is the single definition, not a duplicated formula.
        /// </summary>
        public static float AccelerationTaper(float speedRatio)
        {
            return AccelerationTaper(
                PowertrainTuning.DefaultFor(CarClass.Street), speedRatio);
        }

        public static float AccelerationTaper(
            CarClassTuningProfile profile, float speedRatio)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return AccelerationTaper(profile.Powertrain, speedRatio);
        }

        private static float AccelerationTaper(
            PowertrainTuning powertrain, float speedRatio)
        {
            var t = HandlingMath.Clamp01(HandlingMath.FiniteOr(speedRatio, 0f));
            return HandlingMath.Lerp(
                powertrain.AccelerationTaperAtLaunch,
                powertrain.AccelerationTaperAtTopSpeed,
                t * t);
        }

        /// <summary>Top-speed ratio at which <paramref name="gear"/>
        /// (1-based) runs out of revs; geometric ladder to 1.0.</summary>
        public static float GearTopSpeedRatio(
            CarClassTuningProfile profile, int gear)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var powertrain = profile.Powertrain;
            if (gear >= powertrain.GearCount) return 1f;
            if (gear <= 1 || powertrain.GearCount <= 1)
                return powertrain.FirstGearTopSpeedRatio;
            var step = Math.Pow(
                1d / powertrain.FirstGearTopSpeedRatio,
                1d / (powertrain.GearCount - 1));
            return (float)(powertrain.FirstGearTopSpeedRatio
                           * Math.Pow(step, gear - 1));
        }

        /// <summary>
        /// Full-brake stopping distance from a forward speed, metres:
        /// v^2 / (2a) with the class brake deceleration scaled by the
        /// surface and pedal. Per-class braking distances fall out of
        /// the tuning table (Hyper stops shortest, Muscle longest).
        /// </summary>
        public static float BrakingDistanceMeters(
            CarClassTuningProfile profile,
            float forwardSpeedMetersPerSecond,
            float surfaceBrakeMultiplier = 1f,
            float brakeInput = 1f)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var speed = Math.Max(
                HandlingMath.FiniteOr(forwardSpeedMetersPerSecond, 0f), 0f);
            var deceleration = profile.BrakeDecelerationMetersPerSecondSquared
                               * HandlingMath.Clamp(
                                   HandlingMath.FiniteOr(surfaceBrakeMultiplier, 1f), 0f, 2f)
                               * HandlingMath.Clamp01(
                                   HandlingMath.FiniteOr(brakeInput, 0f));
            if (deceleration <= HandlingMath.Epsilon)
                return speed <= 0f ? 0f : float.PositiveInfinity;
            return (speed * speed) / (2f * deceleration);
        }

        /// <summary>Full-brake time to stop from a forward speed, seconds.</summary>
        public static float BrakingTimeSeconds(
            CarClassTuningProfile profile,
            float forwardSpeedMetersPerSecond,
            float surfaceBrakeMultiplier = 1f,
            float brakeInput = 1f)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var speed = Math.Max(
                HandlingMath.FiniteOr(forwardSpeedMetersPerSecond, 0f), 0f);
            var deceleration = profile.BrakeDecelerationMetersPerSecondSquared
                               * HandlingMath.Clamp(
                                   HandlingMath.FiniteOr(surfaceBrakeMultiplier, 1f), 0f, 2f)
                               * HandlingMath.Clamp01(
                                   HandlingMath.FiniteOr(brakeInput, 0f));
            if (deceleration <= HandlingMath.Epsilon)
                return speed <= 0f ? 0f : float.PositiveInfinity;
            return speed / deceleration;
        }

        private struct DriveAdvance
        {
            public float TorqueScale;
            public LaunchPhase LaunchPhase;
            public bool JustShiftedUp;
            public bool JustShiftedDown;
            public float ShiftKick01;
        }

        private static DriveAdvance AdvancePowertrain(
            ref HandlingState state,
            CarClassTuningProfile profile,
            bool grounded,
            float forwardSpeed,
            float speedRatio,
            float throttle,
            float brake,
            bool handbrakeHeld,
            float deltaTime)
        {
            var powertrain = profile.Powertrain;
            var pt = state.Powertrain;
            pt.Gear = Math.Max(1, Math.Min(powertrain.GearCount, pt.Gear));
            pt.EngineRpm = HandlingMath.Clamp(
                HandlingMath.FiniteOr(pt.EngineRpm, powertrain.IdleRpm),
                0f, powertrain.RedlineRpm);
            pt.ShiftRemainingSeconds = Math.Max(
                HandlingMath.FiniteOr(pt.ShiftRemainingSeconds, 0f), 0f);
            pt.BurnoutCharge01 = HandlingMath.Clamp01(
                HandlingMath.FiniteOr(pt.BurnoutCharge01, 0f));
            pt.LaunchElapsedSeconds = Math.Max(
                HandlingMath.FiniteOr(pt.LaunchElapsedSeconds, 0f), 0f);
            pt.LaunchRemainingSeconds = Math.Max(
                HandlingMath.FiniteOr(pt.LaunchRemainingSeconds, 0f), 0f);
            pt.LaunchBoostScale = HandlingMath.Clamp(
                HandlingMath.FiniteOr(pt.LaunchBoostScale, 1f), 0f, 2f);
            pt.Wheelspin01 = HandlingMath.Clamp01(
                HandlingMath.FiniteOr(pt.Wheelspin01, 0f));
            pt.PreviousThrottle = HandlingMath.Clamp(
                HandlingMath.FiniteOr(pt.PreviousThrottle, 0f), -1f, 1f);
            pt.AbsPulsePhase = PositiveModulo(
                HandlingMath.FiniteOr(pt.AbsPulsePhase, 0f), 1f);
            if (pt.LaunchPhase < LaunchPhase.None
                || pt.LaunchPhase > LaunchPhase.Launching)
                pt.LaunchPhase = LaunchPhase.None;

            var transition = powertrain.BrakeReverseTransitionSpeedMetersPerSecond;
            var advance = new DriveAdvance { TorqueScale = 1f };

            if (!pt.Initialised)
            {
                // Spawn/reset at speed: snap to the right gear/revs
                // instead of audibly shifting up through the box.
                pt.Gear = DesiredGear(profile, pt.Gear, speedRatio);
                pt.EngineRpm = TargetRpm(profile, pt.Gear, forwardSpeed,
                    speedRatio, throttle, grounded);
                pt.Initialised = true;
            }

            // ---- Launch / burnout state machine -------------------------
            var burnoutHeld = grounded
                              && Math.Abs(forwardSpeed) <= transition
                              && throttle >= LaunchThrottleThreshold
                              && (brake >= BurnoutBrakeThreshold || handbrakeHeld);
            if (burnoutHeld)
            {
                pt.LaunchPhase = LaunchPhase.Burnout;
                pt.BurnoutCharge01 = HandlingMath.Clamp01(
                    pt.BurnoutCharge01 + (deltaTime / powertrain.BurnoutChargeSeconds));
                pt.Wheelspin01 = HandlingMath.MoveTowards(
                    pt.Wheelspin01, pt.BurnoutCharge01, deltaTime * 3f);
                advance.TorqueScale = powertrain.BurnoutTorqueScale;
            }
            else if (pt.LaunchPhase == LaunchPhase.Burnout)
            {
                // Released: charged burnout pays out as a launch boost;
                // a lifted throttle just fizzles.
                if (grounded && throttle >= LaunchArmThrottleThreshold
                    && Math.Abs(forwardSpeed) <= transition * 2f)
                {
                    pt.LaunchPhase = LaunchPhase.Launching;
                    pt.LaunchRemainingSeconds = powertrain.LaunchBoostSeconds;
                    pt.LaunchElapsedSeconds = 0f;
                    pt.LaunchBoostScale = HandlingMath.Lerp(
                        1f, powertrain.LaunchBoostTorqueScale, pt.BurnoutCharge01);
                    pt.Wheelspin01 = Math.Max(pt.Wheelspin01, pt.BurnoutCharge01);
                    advance.TorqueScale = pt.LaunchBoostScale;
                }
                else
                {
                    pt.LaunchPhase = LaunchPhase.None;
                    pt.BurnoutCharge01 = 0f;
                }
            }
            else if (pt.LaunchPhase == LaunchPhase.Launching
                     && pt.LaunchRemainingSeconds > 0f)
            {
                // Burnout-release boost, fading back to normal torque.
                var fade = powertrain.LaunchBoostSeconds > 0f
                    ? HandlingMath.Clamp01(
                        pt.LaunchRemainingSeconds / powertrain.LaunchBoostSeconds)
                    : 0f;
                advance.TorqueScale = HandlingMath.Lerp(1f, pt.LaunchBoostScale, fade);
                pt.LaunchRemainingSeconds = Math.Max(
                    pt.LaunchRemainingSeconds - deltaTime, 0f);
                pt.Wheelspin01 = HandlingMath.MoveTowards(
                    pt.Wheelspin01, 0f, deltaTime * 1.5f);
                if (pt.LaunchRemainingSeconds <= 0f)
                {
                    pt.LaunchPhase = LaunchPhase.None;
                    pt.BurnoutCharge01 = 0f;
                    pt.LaunchBoostScale = 1f;
                }
            }
            else if (pt.LaunchPhase == LaunchPhase.Launching)
            {
                // Plain launch ramp (traction control feel): torque
                // softened for the first moment, then full.
                pt.LaunchElapsedSeconds += deltaTime;
                var ramp = powertrain.LaunchRampSeconds > 0f
                    ? HandlingMath.SmoothStep01(
                        pt.LaunchElapsedSeconds / powertrain.LaunchRampSeconds)
                    : 1f;
                advance.TorqueScale = HandlingMath.Lerp(
                    powertrain.LaunchInitialTorqueScale, 1f, ramp);
                pt.Wheelspin01 = HandlingMath.MoveTowards(
                    pt.Wheelspin01, (1f - ramp) * 0.6f, deltaTime * 3f);
                if (ramp >= 1f || !grounded || throttle < LaunchArmThrottleThreshold)
                {
                    pt.LaunchPhase = LaunchPhase.None;
                    pt.Wheelspin01 = 0f;
                }
            }
            else
            {
                pt.Wheelspin01 = HandlingMath.MoveTowards(
                    pt.Wheelspin01, 0f, deltaTime * 2f);
                pt.BurnoutCharge01 = HandlingMath.MoveTowards(
                    pt.BurnoutCharge01, 0f, deltaTime);
                // Plain full-throttle start from a standstill.
                if (grounded
                    && Math.Abs(forwardSpeed) <= transition
                    && throttle >= LaunchThrottleThreshold
                    && pt.PreviousThrottle < LaunchThrottleThreshold)
                {
                    pt.LaunchPhase = LaunchPhase.Launching;
                    pt.LaunchElapsedSeconds = 0f;
                    pt.LaunchRemainingSeconds = 0f;
                    pt.LaunchBoostScale = 1f;
                    advance.TorqueScale = powertrain.LaunchInitialTorqueScale;
                }
            }
            advance.LaunchPhase = pt.LaunchPhase;

            // ---- Gear selection / shift cut -----------------------------
            if (grounded && deltaTime > 0f
                && pt.LaunchPhase != LaunchPhase.Burnout
                && forwardSpeed > -transition)
            {
                var desired = DesiredGear(profile, pt.Gear, speedRatio);
                if (desired != pt.Gear && pt.ShiftRemainingSeconds <= 0f)
                {
                    advance.JustShiftedUp = desired > pt.Gear;
                    advance.JustShiftedDown = desired < pt.Gear;
                    pt.Gear = desired;
                    pt.ShiftRemainingSeconds = powertrain.ShiftDurationSeconds;
                }
            }
            if (pt.ShiftRemainingSeconds > 0f)
            {
                advance.TorqueScale *= powertrain.ShiftTorqueScale;
                advance.ShiftKick01 = powertrain.ShiftDurationSeconds > 0f
                    ? HandlingMath.Clamp01(
                        pt.ShiftRemainingSeconds / powertrain.ShiftDurationSeconds)
                    : 0f;
                pt.ShiftRemainingSeconds = Math.Max(
                    pt.ShiftRemainingSeconds - deltaTime, 0f);
            }

            // ---- RPM ------------------------------------------------------
            var targetRpm = TargetRpm(profile, pt.Gear, forwardSpeed,
                speedRatio, throttle, grounded);
            if (pt.LaunchPhase == LaunchPhase.Burnout)
            {
                targetRpm = Math.Max(targetRpm, HandlingMath.Lerp(
                    powertrain.LaunchRpm,
                    powertrain.RedlineRpm * 0.92f,
                    pt.BurnoutCharge01 * HandlingMath.Clamp01(throttle)));
            }
            else if (pt.LaunchPhase == LaunchPhase.Launching
                     && Math.Abs(forwardSpeed) <= transition)
            {
                targetRpm = Math.Max(targetRpm, powertrain.LaunchRpm
                    * HandlingMath.Clamp01(throttle));
            }
            var response = powertrain.RpmResponsePerSecond
                           * (pt.ShiftRemainingSeconds > 0f ? 2f : 1f);
            pt.EngineRpm = deltaTime > 0f
                ? HandlingMath.ExpDamp(pt.EngineRpm, targetRpm, response, deltaTime)
                : pt.EngineRpm;
            pt.EngineRpm = HandlingMath.Clamp(
                pt.EngineRpm, powertrain.IdleRpm * 0.5f, powertrain.RedlineRpm);
            pt.PreviousThrottle = throttle;
            state.Powertrain = pt;
            return advance;
        }

        private static int DesiredGear(
            CarClassTuningProfile profile, int currentGear, float speedRatio)
        {
            var gear = Math.Max(1, Math.Min(profile.Powertrain.GearCount, currentGear));
            while (gear < profile.Powertrain.GearCount
                   && speedRatio >= GearTopSpeedRatio(profile, gear))
                gear++;
            while (gear > 1
                   && speedRatio < GearTopSpeedRatio(profile, gear - 1)
                       * (1f - DownshiftHysteresisRatio))
                gear--;
            return gear;
        }

        private static float TargetRpm(
            CarClassTuningProfile profile,
            int gear,
            float forwardSpeed,
            float speedRatio,
            float throttle,
            bool grounded)
        {
            var powertrain = profile.Powertrain;
            if (!grounded)
            {
                return HandlingMath.Lerp(
                    powertrain.IdleRpm,
                    powertrain.RedlineRpm * AirborneRevFraction,
                    HandlingMath.Clamp01(throttle));
            }
            if (forwardSpeed < -powertrain.BrakeReverseTransitionSpeedMetersPerSecond)
            {
                var reverseRatio = profile.ReverseMaxSpeedMetersPerSecond > 0f
                    ? HandlingMath.Clamp01(
                        Math.Abs(forwardSpeed) / profile.ReverseMaxSpeedMetersPerSecond)
                    : 0f;
                return HandlingMath.Lerp(
                    powertrain.IdleRpm,
                    powertrain.RedlineRpm * ReverseRedlineFraction,
                    reverseRatio);
            }
            var gearTop = GearTopSpeedRatio(profile, gear);
            var gearBottom = gear <= 1 ? 0f : GearTopSpeedRatio(profile, gear - 1);
            var entryFraction = gear <= 1
                ? powertrain.IdleRpm / powertrain.RedlineRpm
                : powertrain.DownshiftRpmFraction;
            var inGear = HandlingMath.InverseLerp(gearBottom, gearTop, speedRatio);
            return powertrain.RedlineRpm
                   * HandlingMath.Lerp(entryFraction, 1f, inGear);
        }

        /// <summary>Reverse drive fades as reverse speed nears its cap.</summary>
        private static float ReverseTaper(
            CarClassTuningProfile profile, float forwardSpeed)
        {
            if (forwardSpeed >= 0f || profile.ReverseMaxSpeedMetersPerSecond <= 0f)
                return 1f;
            return HandlingMath.Clamp01(
                1f - (Math.Abs(forwardSpeed) / profile.ReverseMaxSpeedMetersPerSecond));
        }

        private static bool IsFiniteSurface(SurfaceResponse surface)
        {
            return HandlingMath.IsFinite(surface.GripMultiplier)
                   && HandlingMath.IsFinite(surface.AccelerationMultiplier)
                   && HandlingMath.IsFinite(surface.BrakeMultiplier)
                   && HandlingMath.IsFinite(surface.SteeringMultiplier)
                   && HandlingMath.IsFinite(surface.DriftEase)
                   && HandlingMath.IsFinite(surface.RollingDragMetersPerSecondSquared)
                   && HandlingMath.IsFinite(surface.SprayIntensity);
        }

        private static float PositiveModulo(float value, float modulus)
        {
            var result = value % modulus;
            return result < 0f ? result + modulus : result;
        }
    }
}
