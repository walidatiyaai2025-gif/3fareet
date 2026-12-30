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
    // After ArcadeCarController (order 0) so desktop input read in its
    // FixedUpdate and the recovery input-lock are already applied.
    [DefaultExecutionOrder(100)]
    public sealed class ArcadeHandlingAdapter : MonoBehaviour
    {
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
        public bool NitroReady =>
            state.Nitro.Phase == NitroPhase.Ready &&
            state.Nitro.Energy >= NitroBoostPolicy.MinimumActivationEnergy;
        public float NitroCooldownRemaining => state.Nitro.CooldownRemainingSeconds;

        public event Action DriftEntered;
        public event Action<bool> DriftExited; // arg: exit boost earned
        public event Action NitroStarted;
        public event Action NitroEnded;
        public event Action<LandingKind> Landed;
        public event Action TookOff;
        public event Action<ImpactResult> ImpactClassified;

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
        }

        /// <summary>Assign a fully built profile (catalog-stat scaled).</summary>
        public void Configure(CarClassTuningProfile tuningProfile)
        {
            profile = tuningProfile ?? throw new ArgumentNullException(nameof(tuningProfile));
            carClass = tuningProfile.Class;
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

        /// <summary>Clear drift/nitro/air state at race start.</summary>
        public void ResetHandlingState()
        {
            state = HandlingState.Fresh();
            handbrakeInput = false;
            nitroInput = false;
            impactShakeImpulse = 0f;
            HasResult = false;
        }

        /// <summary>
        /// Recovery teleport: clear drift/air/handbrake so the car does
        /// not land still sliding, but keep the nitro tank (recovery is
        /// not a refill) and end any active boost cleanly.
        /// </summary>
        public void NotifyRecovered()
        {
            var nitro = state.Nitro;
            if (nitro.Phase == NitroPhase.Active)
            {
                nitro.Phase = NitroPhase.Cooldown;
                nitro.CooldownRemainingSeconds = NitroBoostPolicy.CooldownSeconds;
                NitroEnded?.Invoke();
            }
            state = HandlingState.Fresh();
            state.Nitro = nitro;
            handbrakeInput = false;
            nitroInput = false;
            impactShakeImpulse = 0f;
            HasResult = false;
        }

        private void FixedUpdate()
        {
            if (body == null || profile == null)
                return;
            // Frozen on the grid / results (RaceDirector sets kinematic):
            // stepping would drain nitro behind the countdown and
            // MoveRotation would teleport a kinematic body. State is
            // reset by ResetRaceTransientState at lap start instead.
            if (body.isKinematic)
                return;

            var localVelocity = transform.InverseTransformDirection(body.linearVelocity);
            var grounded = controller != null ? controller.IsGrounded : true;
            var surfaceKind = controller != null
                ? controller.CurrentSurface
                : ArcadeSurfaceKind.Asphalt;
            // Wet stages/events: explicit pin OR the post layer's live
            // weather (stage default / settings override), so rain
            // stages get wet grip without extra wiring.
            var wet = wetConditions ||
                      AfareetPostFxPass.CurrentWeather != AfareetWeather.Dry;
            var surface = SurfaceGripPolicy.FromArcadeSurface(surfaceKind, wet);

            // Steering: controller input is raw (-1..1, possibly binary
            // touch), so run it through the profile slew. Throttle is
            // signed on the controller; split into throttle/brake pedals.
            var rawSteer = controller != null ? controller.CurrentSteerInput : 0f;
            state.SmoothedSteer = HandlingStepPolicy.SlewSteer(
                profile, state.SmoothedSteer, rawSteer, Time.fixedDeltaTime);
            var rawThrottle = controller != null ? controller.CurrentThrottleInput : 0f;
            var brakeHeld = controller != null && controller.CurrentBrakeInput;
            // Raw held buttons only. controller.NitroActive must NOT be
            // OR-ed in: under authority it delegates back to this
            // adapter, which would latch nitro on until the tank died.
            // The HUD drift button is the handbrake in this model.
            var input = new ConditionedDriveInput(
                state.SmoothedSteer,
                rawThrottle,
                brakeHeld ? 1f : 0f,
                handbrakeInput ||
                    (controller != null && controller.CurrentDriftInput),
                nitroInput ||
                    (controller != null && controller.CurrentNitroInput));

            var vehicle = new HandlingVehicleState(
                localVelocity.z,
                localVelocity.x,
                body.linearVelocity.y,
                grounded,
                surface);

            var result = HandlingStepPolicy.Step(
                state, profile, vehicle, input, Time.fixedDeltaTime);
            state = result.State;
            LastResult = result;
            HasResult = true;

            impactShakeImpulse = Mathf.Max(
                0f, impactShakeImpulse - (Time.fixedDeltaTime * 1.8f));

            if (result.Drift.JustEntered) DriftEntered?.Invoke();
            if (result.Drift.JustExited) DriftExited?.Invoke(result.Drift.ExitBoostEligible);
            if (result.Nitro.JustStarted) NitroStarted?.Invoke();
            if (result.Nitro.JustEnded) NitroEnded?.Invoke();
            if (result.Air.JustTookOff) TookOff?.Invoke();
            if (result.Air.JustLanded) Landed?.Invoke(result.Air.Landing);

            if (physicsAuthority)
                ApplyAuthority(result, localVelocity);
        }

        private void ApplyAuthority(HandlingStepResult result, Vector3 localVelocity)
        {
            // Power-up drive modifier (RaceDirector projection) must keep
            // working under authority exactly as it did on the legacy
            // controller: accel / top-speed / steering / grip scales.
            var modifier = controller != null
                ? controller.ExternalDriveModifier
                : ArcadeDriveModifier.Neutral();
            var accelScale = modifier.IsValid
                ? (float)modifier.AccelerationMultiplier : 1f;
            var topSpeedScale = modifier.IsValid
                ? (float)modifier.MaxSpeedMultiplier : 1f;
            var steerScale = modifier.IsValid
                ? (float)modifier.SteeringAuthorityMultiplier : 1f;
            var gripScale = modifier.IsValid
                ? (float)modifier.GripMultiplier : 1f;

            // Longitudinal drive/brake/scrub as acceleration.
            body.AddForce(
                transform.forward *
                (result.LongitudinalAccelerationMetersPerSecondSquared * accelScale),
                ForceMode.Acceleration);

            // Yaw: kinematic rotation like the existing controller, so
            // steering feel is identical in character, richer in model.
            var yawRate = result.YawRateDegreesPerSecond * steerScale;
            if (Mathf.Abs(yawRate) > 0.001f)
            {
                body.MoveRotation(body.rotation * Quaternion.Euler(
                    0f,
                    yawRate * Time.fixedDeltaTime,
                    0f));
            }

            // Lateral tyre grip: exponential decay of sideways velocity,
            // plus landing speed retention on touchdown.
            var updatedLocal = transform.InverseTransformDirection(body.linearVelocity);
            var decay = Mathf.Exp(
                -result.LateralGripPerSecond * gripScale * Time.fixedDeltaTime);
            updatedLocal.x *= decay;
            if (result.Air.JustLanded)
            {
                updatedLocal.x *= result.Air.LandingSpeedRetention;
                updatedLocal.z *= result.Air.LandingSpeedRetention;
            }
            updatedLocal.z = Mathf.Clamp(
                updatedLocal.z,
                -profile.ReverseMaxSpeedMetersPerSecond,
                result.EffectiveTopSpeedMetersPerSecond * topSpeedScale);
            // Standstill hold: no throttle/brake/handbrake/nitro and
            // barely rolling on the ground = fully stopped. Kills idle
            // creep and slow roll on near-flat ground (and any residual
            // one-sided drift) instead of letting the car wander.
            var noDriveInput = controller == null ||
                (Mathf.Abs(controller.CurrentThrottleInput) < 0.01f &&
                 !controller.CurrentBrakeInput &&
                 !controller.CurrentDriftInput &&
                 !controller.CurrentNitroInput && !nitroInput &&
                 !handbrakeInput);
            if (noDriveInput && controller != null &&
                controller.IsGrounded &&
                Mathf.Abs(updatedLocal.z) < 0.45f &&
                Mathf.Abs(updatedLocal.x) < 0.45f)
            {
                updatedLocal.x = 0f;
                updatedLocal.z = 0f;
            }
            body.linearVelocity = transform.TransformDirection(updatedLocal);
            _ = localVelocity;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (body == null || body.isKinematic || collision.contactCount == 0)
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
