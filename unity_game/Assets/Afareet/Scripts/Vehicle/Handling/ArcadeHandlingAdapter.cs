using System;
using UnityEngine;

namespace Afareet.Vehicle.Handling
{
    /// <summary>
    /// Thin MonoBehaviour bridge between <see cref="HandlingStepPolicy"/>
    /// and a live car. It reads the existing <see cref="ArcadeCarController"/>
    /// public state (speed, inputs, grounded, surface) and runs the pure
    /// handling step every physics tick.
    ///
    /// Two modes:
    /// - Observe (default, <see cref="PhysicsAuthority"/> = false): the
    ///   existing controller keeps driving the car exactly as today; this
    ///   adapter only publishes presentation values (FOV delta, shake,
    ///   body roll/pitch, exhaust/spray) and events (drift, nitro,
    ///   landing, impact). Safe to add to any car prefab with zero
    ///   gameplay change.
    /// - Authority (<see cref="PhysicsAuthority"/> = true): the adapter
    ///   applies the step's longitudinal acceleration, yaw rate and
    ///   lateral-grip decay to the Rigidbody. Only enable this together
    ///   with the controller merge point documented in
    ///   HANDLING_MERGE_NOTES.md, otherwise both systems drive at once.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class ArcadeHandlingAdapter : MonoBehaviour
    {
        private const float ImpactShakeDecayPerSecond = 1.8f;
        private const float YawApplyEpsilonDegreesPerSecond = 0.001f;
        [SerializeField] private CarClass carClass = CarClass.Street;
        [SerializeField] private bool physicsAuthority;
        [SerializeField] private bool wetConditions;

        private Rigidbody body;
        private ArcadeCarController controller;
        private CarClassTuningProfile profile;
        private HandlingState state = HandlingState.Fresh();

        private bool handbrakeInput;
        private bool nitroInput;
        private float impactShakeImpulse;
        // Caller-measured nitro-meter signals (Q2 integration): clean
        // streak timer ticks here, drafting is measured by race logic
        // (opponent proximity) and forwarded each step.
        private float secondsSinceContact;
        private float draftingStrength01;
        private bool slipstreamMeasured;
        private float slipstreamGapMeters;
        private float slipstreamLateralOffsetMeters;

        public bool PhysicsAuthority
        {
            get => physicsAuthority;
            set => physicsAuthority = value;
        }

        public bool WetConditions
        {
            get => wetConditions;
            set => wetConditions = value;
        }

        public CarClassTuningProfile Profile => profile;
        public HandlingStepResult LastResult { get; private set; }
        public bool HasResult { get; private set; }

        // Presentation values for camera / post / VFX layers to consume.
        public float FovDeltaDegrees => HasResult ? LastResult.FovDeltaDegrees : 0f;
        public float ShakeAmplitude =>
            Math.Max(HasResult ? LastResult.ShakeAmplitude : 0f, impactShakeImpulse);
        public float BodyRollDegrees => HasResult ? LastResult.Loads.RollDegrees : 0f;
        public float BodyPitchDegrees => HasResult ? LastResult.Loads.PitchDegrees : 0f;
        public float ExhaustIntensity => HasResult ? LastResult.ExhaustIntensity : 0f;
        public float SprayIntensity => HasResult ? LastResult.SprayIntensity : 0f;
        public bool IsDrifting => HasResult && LastResult.IsDrifting;
        public float DriftScore => state.Drift.Score;
        public float NitroEnergy => state.Nitro.Energy;
        public bool NitroActive => state.Nitro.Phase == NitroPhase.Active;
        public bool NitroReady => state.Nitro.Phase == NitroPhase.Ready
            && state.Nitro.Energy >= NitroBoostPolicy.MinimumActivationEnergy
            && (controller == null || controller.IsGrounded)
            && (body == null || Math.Abs(transform.InverseTransformDirection(body.linearVelocity).z)
                >= NitroBoostPolicy.MinimumActivationSpeedMetersPerSecond);
        public float NitroCooldownRemaining =>
            state.Nitro.Phase == NitroPhase.Cooldown
                ? Math.Max(state.Nitro.CooldownRemainingSeconds, 0f) : 0f;
        // Powertrain hooks for engine audio / HUD / VFX (values only).
        public int Gear => HasResult ? LastResult.Powertrain.Gear : 1;
        public float EngineRpm => HasResult ? LastResult.Powertrain.EngineRpm : 0f;
        public float EngineRpmFraction =>
            HasResult ? LastResult.Powertrain.RpmFraction : 0f;
        public bool IsShifting => HasResult && LastResult.Powertrain.IsShifting;
        public float ShiftKick01 =>
            HasResult ? LastResult.Powertrain.ShiftKick01 : 0f;
        public LaunchPhase LaunchPhase =>
            HasResult ? LastResult.Powertrain.LaunchPhase : LaunchPhase.None;
        public bool IsBurningOut =>
            HasResult && LastResult.Powertrain.IsBurningOut;
        public float BurnoutCharge01 =>
            HasResult ? LastResult.Powertrain.BurnoutCharge01 : 0f;
        public float Wheelspin01 =>
            HasResult ? LastResult.Powertrain.Wheelspin01 : 0f;
        public bool ReverseEngaged =>
            HasResult && LastResult.Powertrain.ReverseEngaged;
        public bool AbsActive => HasResult && LastResult.Powertrain.AbsActive;
        public float EstimatedBrakingDistanceMeters =>
            HasResult ? LastResult.Powertrain.EstimatedBrakingDistanceMeters : 0f;
        public float CombinedSlipScale =>
            HasResult ? LastResult.Powertrain.CombinedSlipScale : 1f;
        public float GripCurveScale =>
            HasResult ? LastResult.Powertrain.GripCurveScale : 1f;
        // Nitro presentation forwarding (audio rise / light streaks).
        public float NitroAudioIntensity =>
            HasResult ? LastResult.NitroAudioIntensity : 0f;
        public float NitroAudioPitchScale =>
            HasResult ? LastResult.NitroAudioPitchScale : 1f;
        public float LightStreakIntensity =>
            HasResult ? LastResult.LightStreakIntensity : 0f;
        public float SlipstreamStrength01 =>
            HasResult ? LastResult.SlipstreamStrength01 : draftingStrength01;
        public float SecondsSinceContact => secondsSinceContact;

        public event Action DriftEntered;
        public event Action<bool> DriftExited; // arg: exit boost earned
        public event Action NitroStarted;
        public event Action NitroEnded;
        public event Action<LandingKind> Landed;
        public event Action TookOff;
        public event Action<ImpactResult> ImpactClassified;
        /// <summary>Gear changed: (new gear, shifted up). Audio/HUD kick.</summary>
        public event Action<int, bool> GearShifted;
        public event Action BurnoutStarted;
        public event Action LaunchStarted;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            controller = GetComponent<ArcadeCarController>();
            controller?.RegisterHandlingAdapter(this);
            if (profile == null)
                profile = CarClassTuningProfile.ForClass(carClass);
        }

        /// <summary>Assign a class preset (e.g. from the selected catalog car).</summary>
        public void SetCarClass(CarClass value)
        {
            carClass = value;
            profile = CarClassTuningProfile.ForClass(value);
            // Gear count/redline may differ: re-snap powertrain next step.
            state.Powertrain = PowertrainState.Fresh();
        }

        /// <summary>Assign a fully built profile (catalog-stat scaled).</summary>
        public void Configure(CarClassTuningProfile tuningProfile)
        {
            profile = tuningProfile ?? throw new ArgumentNullException(nameof(tuningProfile));
            carClass = tuningProfile.Class;
            state.Powertrain = PowertrainState.Fresh();
        }

        /// <summary>
        /// Handbrake/nitro buttons are not exposed by ArcadeCarController,
        /// so the input layer forwards them here (see merge notes).
        /// </summary>
        public void SetHandbrakeInput(bool held)
        {
            handbrakeInput = held;
        }

        public void SetNitroInput(bool held)
        {
            nitroInput = held;
        }

        /// <summary>Drafting strength 0..1 measured by race logic
        /// (NitroBoostPolicy.DraftingStrength). Forwarded into the
        /// nitro meter and slipstream acceleration each step.</summary>
        public void SetDraftingStrength01(float strength01)
        {
            draftingStrength01 = float.IsNaN(strength01)
                                  || float.IsInfinity(strength01)
                ? 0f
                : Math.Max(0f, Math.Min(1f, strength01));
            slipstreamMeasured = false;
        }

        /// <summary>Raw slipstream geometry to the car ahead; strength
        /// is resolved against live speed/profile each physics step.
        /// Pass a negative gap to clear.</summary>
        public void SetSlipstreamGeometry(float gapMeters, float lateralOffsetMeters)
        {
            slipstreamMeasured = gapMeters >= 0f
                                 && !float.IsNaN(gapMeters)
                                 && !float.IsInfinity(gapMeters);
            slipstreamGapMeters = slipstreamMeasured ? gapMeters : 0f;
            slipstreamLateralOffsetMeters =
                float.IsNaN(lateralOffsetMeters)
                || float.IsInfinity(lateralOffsetMeters)
                    ? float.MaxValue
                    : lateralOffsetMeters;
            if (!slipstreamMeasured)
                draftingStrength01 = 0f;
        }

        /// <summary>Contact (wall/car) resets the clean-racing streak
        /// that feeds the nitro meter.</summary>
        public void NotifyContact()
        {
            secondsSinceContact = 0f;
        }

        /// <summary>Seed the clean-racing streak (e.g. race start).</summary>
        public void SetSecondsSinceContact(float seconds)
        {
            secondsSinceContact = float.IsNaN(seconds)
                                  || float.IsInfinity(seconds)
                ? 0f
                : Math.Max(seconds, 0f);
        }

        /// <summary>Clear drift/nitro/air state at race start or recovery.</summary>
        public void ResetHandlingState()
        {
            // Full reset incl. powertrain (Fresh re-snaps gear/RPM),
            // forwarded inputs and meter signals: a stale held
            // handbrake/nitro or drafting value must not leak into
            // the next race/recovery.
            state = HandlingState.Fresh();
            handbrakeInput = false;
            nitroInput = false;
            impactShakeImpulse = 0f;
            secondsSinceContact = 0f;
            draftingStrength01 = 0f;
            slipstreamMeasured = false;
            HasResult = false;
        }

        /// <summary>Recovery teleport: end active nitro/drift transients,
        /// preserve earned tank, impose nitro cooldown if it was firing.</summary>
        public void NotifyRecovered()
        {
            var wasActive = state.Nitro.Phase == NitroPhase.Active;
            var energy = state.Nitro.Energy;
            state = HandlingState.Fresh();
            state.Nitro.Energy = energy;
            if (wasActive)
            {
                state.Nitro.Phase = NitroPhase.Cooldown;
                state.Nitro.CooldownRemainingSeconds = NitroBoostPolicy.CooldownSeconds;
            }
            state.Nitro.BoostBlend = 0f;
            handbrakeInput = false;
            nitroInput = false;
            impactShakeImpulse = 0f;
            secondsSinceContact = 0f;
            draftingStrength01 = 0f;
            slipstreamMeasured = false;
            HasResult = false;
        }

        private void FixedUpdate()
        {
            if (body == null || profile == null)
                return;

            var localVelocity = transform.InverseTransformDirection(body.linearVelocity);
            var grounded = controller != null ? controller.IsGrounded : true;
            var surface = controller != null
                ? controller.CurrentHandlingSurface
                : HandlingSurface.Asphalt;
            if (wetConditions && surface == HandlingSurface.Asphalt)
                surface = HandlingSurface.Wet;

            // Steering: controller input is raw (-1..1, possibly binary
            // touch), so run it through the profile slew. Throttle is
            // signed on the controller; split into throttle/brake pedals.
            var rawSteer = controller != null ? controller.CurrentSteerInput : 0f;
            state.SmoothedSteer = HandlingStepPolicy.SlewSteer(
                profile, state.SmoothedSteer, rawSteer, Time.fixedDeltaTime);
            var rawThrottle = controller != null ? controller.CurrentThrottleInput : 0f;
            var brakeHeld = controller != null && controller.CurrentBrakeInput;
            var input = new ConditionedDriveInput(
                state.SmoothedSteer,
                rawThrottle,
                brakeHeld ? 1f : 0f,
                handbrakeInput,
                nitroInput || (controller != null && controller.CurrentNitroInput));

            var vehicle = new HandlingVehicleState(
                localVelocity.z,
                localVelocity.x,
                body.linearVelocity.y,
                grounded,
                surface);

            secondsSinceContact += Time.fixedDeltaTime;
            if (slipstreamMeasured)
            {
                draftingStrength01 = NitroBoostPolicy.DraftingStrength(
                    slipstreamGapMeters,
                    slipstreamLateralOffsetMeters,
                    localVelocity.z,
                    profile.MaxSpeedMetersPerSecond);
            }
            var previousLaunchPhase = state.Powertrain.LaunchPhase;
            var result = HandlingStepPolicy.Step(
                state, profile, vehicle, input,
                new HandlingExternalSignals(secondsSinceContact, draftingStrength01),
                Time.fixedDeltaTime);
            state = result.State;
            LastResult = result;
            HasResult = true;

            impactShakeImpulse = Mathf.Max(
                0f, impactShakeImpulse - (Time.fixedDeltaTime * ImpactShakeDecayPerSecond));

            if (result.Drift.JustEntered) DriftEntered?.Invoke();
            if (result.Drift.JustExited) DriftExited?.Invoke(result.Drift.ExitBoostEligible);
            if (result.Nitro.JustStarted) NitroStarted?.Invoke();
            if (result.Nitro.JustEnded) NitroEnded?.Invoke();
            if (result.Air.JustTookOff) TookOff?.Invoke();
            if (result.Air.JustLanded) Landed?.Invoke(result.Air.Landing);
            if (result.Powertrain.JustShifted)
                GearShifted?.Invoke(
                    result.Powertrain.Gear, result.Powertrain.JustShiftedUp);
            if (result.Powertrain.LaunchPhase == LaunchPhase.Burnout
                && previousLaunchPhase != LaunchPhase.Burnout)
                BurnoutStarted?.Invoke();
            if (result.Powertrain.LaunchPhase == LaunchPhase.Launching
                && previousLaunchPhase != LaunchPhase.Launching)
                LaunchStarted?.Invoke();

            if (physicsAuthority)
                ApplyAuthority(result, localVelocity);
        }

        private void ApplyAuthority(HandlingStepResult result, Vector3 localVelocity)
        {
            // Longitudinal drive/brake/scrub as acceleration.
            body.AddForce(
                transform.forward * result.LongitudinalAccelerationMetersPerSecondSquared,
                ForceMode.Acceleration);

            // Yaw: kinematic rotation like the existing controller, so
            // steering feel is identical in character, richer in model.
            if (Mathf.Abs(result.YawRateDegreesPerSecond) > YawApplyEpsilonDegreesPerSecond)
            {
                body.MoveRotation(body.rotation * Quaternion.Euler(
                    0f,
                    result.YawRateDegreesPerSecond * Time.fixedDeltaTime,
                    0f));
            }

            // Lateral tyre grip: exponential decay of sideways velocity,
            // plus landing speed retention on touchdown.
            var updatedLocal = transform.InverseTransformDirection(body.linearVelocity);
            var decay = Mathf.Exp(-result.LateralGripPerSecond * Time.fixedDeltaTime);
            updatedLocal.x *= decay;
            if (result.Air.JustLanded)
            {
                updatedLocal.x *= result.Air.LandingSpeedRetention;
                updatedLocal.z *= result.Air.LandingSpeedRetention;
            }
            updatedLocal.z = Mathf.Clamp(
                updatedLocal.z,
                -profile.ReverseMaxSpeedMetersPerSecond,
                result.EffectiveTopSpeedMetersPerSecond);
            body.linearVelocity = transform.TransformDirection(updatedLocal);
            _ = localVelocity;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (body == null || collision.contactCount == 0)
                return;
            // relativeVelocity is other-minus-self in Unity; the car's
            // pre-impact velocity is approximated by current velocity plus
            // the closing component the solver is about to remove. Using
            // relative velocity against a static wall gives the closing
            // speed directly, which is what classification needs.
            var contact = collision.GetContact(0);
            var velocity = body.linearVelocity;
            var result = ImpactClassificationPolicy.Classify(
                velocity.x, velocity.z, contact.normal.x, contact.normal.z);
            if (result.Kind == ImpactKind.None)
            {
                // Solver may already have cancelled the closing component;
                // fall back to relative velocity for classification only.
                var relative = -collision.relativeVelocity;
                result = ImpactClassificationPolicy.Classify(
                    relative.x, relative.z, contact.normal.x, contact.normal.z);
            }
            if (result.Kind == ImpactKind.None)
                return;

            impactShakeImpulse = Mathf.Max(impactShakeImpulse, result.ShakeAmplitude);
            NotifyContact();
            if (result.ControlLockSeconds > 0f)
            {
                state.ControlLockRemainingSeconds = Math.Max(
                    state.ControlLockRemainingSeconds, result.ControlLockSeconds);
            }
            if (result.InterruptsNitro && state.Nitro.Phase == NitroPhase.Active)
            {
                state.Nitro.Phase = NitroPhase.Cooldown;
                state.Nitro.CooldownRemainingSeconds = NitroBoostPolicy.CooldownSeconds;
                NitroEnded?.Invoke();
            }
            ImpactClassified?.Invoke(result);
        }
    }
}
