using System;
using System.Collections.Generic;
using Afareet.Vehicle.Handling;
using UnityEngine;

namespace Afareet.Vehicle
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ArcadeCarController : MonoBehaviour
    {
        private ArcadeCarConfig config;

        private Rigidbody body;
        private TrailRenderer[] trails;
        private ArcadeGroundSurfaceSensor surfaceSensor;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private float steerInput;
        private float smoothedSteerInput;
        private float throttleInput;
        private bool driftInput;
        private bool nitroInput;
        private bool brakeInput;
        private bool nitroWasActive;
        private float nitroCooldownRemaining;
        private float stuckDriveSeconds;
        private float wedgeSeconds;
        private float flippedSeconds;
        private float fallingSeconds;
        private float offRoadBoggedSeconds;
        private float tiltedSeconds;
        private int wedgeNudgeAttempts;
        private float lastWedgeNudgeAtTime = -100f;
        private float ghostRemaining;
        private CrashResponseRelay crashRelay;
        private readonly List<(Collider, Collider)> ghostIgnoredPairs = new();
        private float recoveryInputLockRemaining;
        private ArcadeDriveModifier externalDriveModifier = ArcadeDriveModifier.Neutral();
        private ArcadeHandlingAdapter handlingAdapter;

        /// <summary>
        /// AAA handling adapter on this car, if any (player only today).
        /// Registered by the adapter itself in Awake because CarFactory
        /// adds the controller first, so a GetComponent in our Awake
        /// would miss it.
        /// </summary>
        public ArcadeHandlingAdapter HandlingAdapter => handlingAdapter;

        /// <summary>
        /// True while the handling adapter owns physics for this car.
        /// While true this controller reads input, runs stuck/recovery
        /// and emits trails, but applies NO drive/brake/nitro force,
        /// yaw, grip or speed clamp of its own, and its nitro/drift
        /// presentation properties delegate to the adapter so HUD, VFX,
        /// audio, haptics and camera all read one nitro source.
        /// </summary>
        public bool HandlingAuthorityActive =>
            handlingAdapter != null && handlingAdapter.PhysicsAuthority;

        public void RegisterHandlingAdapter(ArcadeHandlingAdapter adapter)
        {
            handlingAdapter = adapter;
        }

        public bool AcceptsPlayerInput { get; set; }
        public float SpeedKph => body == null ? 0f : Vector3.Dot(body.linearVelocity, transform.forward) * 3.6f;
        /// <summary>World velocity (zero before Awake). Wrong-way
        /// detection reads direction from this, not signed SpeedKph,
        /// so reversing slowly never reads as wrong-way driving.</summary>
        public Vector3 Velocity => body == null ? Vector3.zero : body.linearVelocity;
        public bool IsDrifting => HandlingAuthorityActive
            ? handlingAdapter.IsDrifting
            : DriftChargeActive;
        public bool IsGrounded => surfaceSensor != null && surfaceSensor.IsGrounded;
        public ArcadeSurfaceKind CurrentSurface => surfaceSensor == null ? ArcadeSurfaceKind.Asphalt : surfaceSensor.CurrentSurface;
        public bool NitroActive => HandlingAuthorityActive
            ? handlingAdapter.NitroActive
            : config != null &&
              (surfaceSensor == null || surfaceSensor.IsGrounded) &&
              VehicleSpiritPolicy.CanActivateNitro(
                  nitroInput,
                  LegacyNitroEnergy,
                  nitroCooldownRemaining,
                  Mathf.Abs(SpeedKph),
                  config.nitroMinimumActivationEnergy,
                  config.nitroMinimumSpeedKph);
        public bool NitroReady => HandlingAuthorityActive
            ? handlingAdapter.NitroReady
            : config != null && VehicleSpiritPolicy.CanActivateNitro(
                true,
                LegacyNitroEnergy,
                nitroCooldownRemaining,
                Mathf.Abs(SpeedKph),
                config.nitroMinimumActivationEnergy,
                config.nitroMinimumSpeedKph);

        /// <summary>Single nitro tank: adapter's under authority, legacy otherwise.</summary>
        public float NitroEnergy => HandlingAuthorityActive
            ? handlingAdapter.NitroEnergy
            : LegacyNitroEnergy;
        private float LegacyNitroEnergy { get; set; } = 1f;
        public float NitroCooldownRemaining => HandlingAuthorityActive
            ? handlingAdapter.NitroCooldownRemaining
            : nitroCooldownRemaining;
        public float DriftEnergy { get; private set; }
        public bool DriftChargeActive { get; private set; }
        public float CurrentSteerInput => steerInput;
        public float CurrentThrottleInput => throttleInput;
        public bool CurrentBrakeInput => brakeInput;
        /// <summary>Raw held inputs, for the handling adapter. Distinct
        /// from NitroActive (which is gated by tank/speed/cooldown and,
        /// under authority, is the adapter's own output).</summary>
        public bool CurrentNitroInput => nitroInput;
        public bool CurrentDriftInput => driftInput;
        public float RecoveryInputLockRemaining => recoveryInputLockRemaining;

        /// <summary>True during the post-respawn ghost window (no car-car collision).</summary>
        public bool IsGhosting => ghostRemaining > 0f;

        /// <summary>
        /// Minimal HUD hook (no layout here): true once the car has been
        /// stuck/wedged long enough that a "stuck — recovering" prompt should
        /// show. Wrong-way prompt already exists via RaceDirector/HUD.
        /// </summary>
        public bool StuckPromptActive =>
            stuckDriveSeconds >= VehicleRecoveryPolicy.StuckPromptAfterSeconds ||
            wedgeSeconds >= VehicleRecoveryPolicy.StuckPromptAfterSeconds ||
            tiltedSeconds >= VehicleRecoveryPolicy.StuckPromptAfterSeconds;

        /// <summary>Raised on every recovery teleport with its reason string.</summary>
        public event Action<string> RecoveryTriggered;
        public ArcadeDriveModifier ExternalDriveModifier => externalDriveModifier;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            trails = GetComponentsInChildren<TrailRenderer>();
            surfaceSensor = GetComponent<ArcadeGroundSurfaceSensor>();
            if (surfaceSensor == null)
                surfaceSensor = gameObject.AddComponent<ArcadeGroundSurfaceSensor>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            ApplySlideMaterial();
        }

        // Drive/grip are force-modelled in FixedUpdate, so collider friction
        // only ever hurt: with the default 0.6 material a wall scrape friction-
        // locked the car to a stop. A near-frictionless body material lets
        // CollisionSlidePolicy own the impact response (slide, don't stick).
        private static PhysicsMaterial slideMaterial;

        private void ApplySlideMaterial()
        {
            if (slideMaterial == null)
            {
                slideMaterial = new PhysicsMaterial("AfareetCarSlide")
                {
                    dynamicFriction = 0.05f,
                    staticFriction = 0.05f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }

            foreach (var bodyCollider in GetComponents<Collider>())
                if (!bodyCollider.isTrigger)
                    bodyCollider.sharedMaterial = slideMaterial;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.R)) ResetToSpawn();
        }

        private void FixedUpdate()
        {
            if (config == null) return;
#if UNITY_EDITOR || UNITY_STANDALONE
            if (AcceptsPlayerInput) ReadDesktopInput();
#endif
            var grounded = surfaceSensor.IsGrounded;
            AdvanceGhost(Time.fixedDeltaTime);
            if (AcceptsPlayerInput)
            {
                recoveryInputLockRemaining = Mathf.Max(0f, recoveryInputLockRemaining - Time.fixedDeltaTime);
                if (recoveryInputLockRemaining > 0f)
                    ClearDriveInputs();

                if (UpdateRecoveryState(grounded))
                    return; // respawned this step; drive resumes next step
            }
            else
            {
                // Never carry partially accumulated recovery timers across countdown, pause,
                // results or restart boundaries. A later recovery must be earned by a fresh
                // continuous window.
                stuckDriveSeconds = 0f;
                wedgeSeconds = 0f;
                flippedSeconds = 0f;
                fallingSeconds = 0f;
                offRoadBoggedSeconds = 0f;
                tiltedSeconds = 0f;
                wedgeNudgeAttempts = 0;
            }

            if (HandlingAuthorityActive)
            {
                // Adapter owns drive/brake/handbrake/nitro/yaw/grip/clamp
                // and the drift+nitro bookkeeping. Trails still follow
                // the (delegated) drift/nitro state.
                foreach (var trail in trails)
                    trail.emitting = IsDrifting || NitroActive;
                return;
            }

            var surfaceResponse = config.SurfaceResponseFor(surfaceSensor.CurrentSurface);
            var driveModifier = externalDriveModifier;
            nitroCooldownRemaining = VehicleSpiritPolicy.AdvanceCooldown(nitroCooldownRemaining, Time.fixedDeltaTime);

            var localVelocity = transform.InverseTransformDirection(body.linearVelocity);
            var forwardSpeed = localVelocity.z;
            var lateralSlip = localVelocity.x;

            var driftRequestedOnGround = driftInput && grounded;
            DriftChargeActive = VehicleSpiritPolicy.CanChargeDrift(
                driftRequestedOnGround,
                steerInput,
                SpeedKph,
                lateralSlip,
                config.driftEnergyMinimumSteer,
                config.driftEnergyMinimumSpeedKph,
                config.driftEnergyMinimumSlipMetersPerSecond);
            DriftEnergy = VehicleSpiritPolicy.StepDriftEnergy(
                DriftEnergy,
                driftRequestedOnGround,
                steerInput,
                SpeedKph,
                lateralSlip,
                Time.fixedDeltaTime,
                config.driftEnergyGainPerSecond,
                config.driftEnergyDecayPerSecond,
                config.driftEnergyMinimumSteer,
                config.driftEnergyMinimumSpeedKph,
                config.driftEnergyMinimumSlipMetersPerSecond,
                config.driftEnergyFullGainSlipMetersPerSecond);

            if (grounded && brakeInput && forwardSpeed > .25f)
            {
                localVelocity.z = Mathf.MoveTowards(localVelocity.z, 0f, 34f * Time.fixedDeltaTime);
                body.linearVelocity = transform.TransformDirection(localVelocity);
                forwardSpeed = localVelocity.z;
            }

            var tractionDrive = VehicleHandlingPolicy.LimitDriveForTraction(
                throttleInput,
                lateralSlip,
                config.tractionSlipThresholdMetersPerSecond,
                config.tractionStrength);
            var accelerating = (tractionDrive >= 0f ? config.acceleration : config.reverseAcceleration) *
                               surfaceResponse.AccelerationMultiplier *
                               (float)driveModifier.AccelerationMultiplier;
            var surfaceMaxSpeed = config.maxSpeedMetersPerSecond *
                                  surfaceResponse.MaxSpeedMultiplier *
                                  (float)driveModifier.MaxSpeedMultiplier;
            if (tractionDrive > 0f && surfaceMaxSpeed > 0f)
                accelerating *= VehicleHandlingPolicy.AccelerationScale(
                    Mathf.Abs(forwardSpeed) / surfaceMaxSpeed);
            if (grounded &&
                (Mathf.Abs(forwardSpeed) < surfaceMaxSpeed || Mathf.Sign(tractionDrive) != Mathf.Sign(forwardSpeed)))
            {
                body.AddForce(transform.forward * (tractionDrive * accelerating), ForceMode.Acceleration);
            }

            var nitroActive = NitroActive;
            if (nitroWasActive && !nitroActive)
                nitroCooldownRemaining = Mathf.Max(nitroCooldownRemaining, config.nitroCooldownSeconds);

            if (nitroActive)
            {
                var forceScale = VehicleSpiritPolicy.NitroForceScale(
                    forwardSpeed,
                    config.maxSpeedMetersPerSecond,
                    config.nitroLowSpeedForceScale,
                    config.nitroFullForceSpeedRatio);
                body.AddForce(transform.forward * (config.nitroForce * forceScale), ForceMode.Acceleration);
                LegacyNitroEnergy = VehicleSpiritPolicy.StepNitroEnergy(
                    LegacyNitroEnergy,
                    true,
                    false,
                    Time.fixedDeltaTime,
                    config.nitroConsumptionPerSecond,
                    config.nitroRechargePerSecond);

                if (LegacyNitroEnergy <= 0f)
                {
                    nitroActive = false;
                    nitroCooldownRemaining = Mathf.Max(nitroCooldownRemaining, config.nitroCooldownSeconds);
                }
            }
            else
            {
                LegacyNitroEnergy = VehicleSpiritPolicy.StepNitroEnergy(
                    LegacyNitroEnergy,
                    false,
                    nitroCooldownRemaining <= 0f,
                    Time.fixedDeltaTime,
                    config.nitroConsumptionPerSecond,
                    config.nitroRechargePerSecond);
            }
            nitroWasActive = nitroActive;

            // Binary touch buttons would otherwise apply full lock in one
            // physics step. AI steering is already continuous, so only the
            // player's input is slew-limited.
            smoothedSteerInput = AcceptsPlayerInput
                ? VehicleHandlingPolicy.SmoothSteer(smoothedSteerInput, steerInput, Time.fixedDeltaTime)
                : steerInput;

            if (grounded)
            {
                var speedFactor = VehicleHandlingPolicy.SteeringSpeedFactor(forwardSpeed);
                var direction = forwardSpeed < -0.5f ? -1f : 1f;
                body.MoveRotation(body.rotation * Quaternion.Euler(
                    0f,
                    smoothedSteerInput * config.steerStrengthDegrees * speedFactor * direction *
                    (float)driveModifier.SteeringAuthorityMultiplier * Time.fixedDeltaTime,
                    0f));

                var driftBlend = VehicleHandlingPolicy.DriftBlend(
                    driftInput,
                    steerInput,
                    lateralSlip,
                    config.driftGripMinimumSteer,
                    config.driftGripFullSlipMetersPerSecond);
                var effectiveGrip = VehicleHandlingPolicy.EffectiveGrip(
                                        config.grip,
                                        config.driftGrip,
                                        driftBlend,
                                        surfaceResponse.GripMultiplier) *
                                    (float)driveModifier.GripMultiplier;
                localVelocity.x = Mathf.Lerp(localVelocity.x, 0f, effectiveGrip * Time.fixedDeltaTime);
            }

            // Zero throttle = engine braking to a stop (parity with the
            // handling-authority coast model); the old legacy path had
            // no coast decel at all beyond body damping, so the car
            // rolled on with no input.
            if (grounded && Mathf.Abs(throttleInput) < 0.01f &&
                !brakeInput && !nitroActive)
            {
                var coast = Handling.HandlingStepPolicy
                    .CoastDeceleration(forwardSpeed);
                localVelocity.z = Mathf.MoveTowards(
                    localVelocity.z, 0f, coast * Time.fixedDeltaTime);
                if (Mathf.Abs(localVelocity.z) < 0.45f &&
                    Mathf.Abs(localVelocity.x) < 0.45f)
                {
                    localVelocity.x = 0f;
                    localVelocity.z = 0f;
                }
            }

            var maxForwardSpeed = config.maxSpeedMetersPerSecond *
                                  (grounded ? surfaceResponse.MaxSpeedMultiplier : 1f) *
                                  (nitroActive ? 1.22f : 1f) *
                                  (float)driveModifier.MaxSpeedMultiplier;
            localVelocity.z = Mathf.Clamp(localVelocity.z, -config.maxSpeedMetersPerSecond * 0.3f, maxForwardSpeed);
            body.linearVelocity = transform.TransformDirection(localVelocity);

            foreach (var trail in trails) trail.emitting = IsDrifting || nitroActive;
        }

        /// <summary>
        /// Anti-wedge + recovery evaluation (player only; rivals use
        /// RivalResetController). Returns true when a respawn teleport
        /// happened. The nudge writes velocity/rotation exactly once and
        /// touches neither nitro nor drive force, so it composes with both
        /// the legacy controller and the handling-authority adapter (which
        /// simply reads the new velocity next step) — no double application.
        /// </summary>
        private bool UpdateRecoveryState(bool grounded)
        {
            var dt = Time.fixedDeltaTime;
            var velocity = body.linearVelocity;
            var planarSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            var upDot = Vector3.Dot(transform.up, Vector3.up);
            var driveIntent = Mathf.Abs(throttleInput) >=
                              AntiWedgePolicy.WedgedThrottleThreshold;

            // A pinned body can sleep, which stops OnCollisionStay and
            // freezes the very contact signal anti-wedge needs.
            if (driveIntent && planarSpeed < AntiWedgePolicy.WedgedSpeedMetersPerSecond)
                body.WakeUp();

            if (crashRelay == null)
                crashRelay = GetComponent<CrashResponseRelay>();
            var hasContact = crashRelay != null && crashRelay.HasFreshContact;
            var hasSupportContact = crashRelay != null && crashRelay.HasFreshSupportContact;
            var perched = AntiWedgePolicy.IsPerchedWedged(
                planarSpeed, throttleInput, hasSupportContact, upDot);

            // Stuck: planar (not signed-forward) speed in the 000-006 km/h
            // creep band, grounded OR perched/tilted (ground ray can miss
            // on a rail). Decays instead of resetting on one bad step.
            stuckDriveSeconds = VehicleRecoveryPolicy.AdvanceStuckTimer(
                stuckDriveSeconds,
                grounded || perched || AntiWedgePolicy.IsTilted(upDot),
                planarSpeed * 3.6f, throttleInput, brakeInput, dt);

            var normalDotDrive = 0f;
            if (hasContact)
            {
                var driveDirection = transform.forward * Mathf.Sign(throttleInput);
                driveDirection.y = 0f;
                if (driveDirection.sqrMagnitude > 0.0001f)
                    normalDotDrive = Vector3.Dot(
                        crashRelay.LastContactNormal, driveDirection.normalized);
            }

            var wedged = perched || AntiWedgePolicy.IsWedged(
                planarSpeed, throttleInput, hasContact, normalDotDrive);
            wedgeSeconds = AntiWedgePolicy.AdvanceWedgeTimer(wedgeSeconds, wedged, dt);
            if (!wedged && wedgeSeconds <= 0f)
                wedgeNudgeAttempts = 0;

            flippedSeconds = VehicleRecoveryPolicy.AdvanceConditionTimer(
                flippedSeconds,
                VehicleRecoveryPolicy.IsFlipped(upDot),
                dt);
            // Severely tilted at creep speed with drive intent, even if no
            // contact ever registered (balanced/hooked on a rail).
            tiltedSeconds = VehicleRecoveryPolicy.AdvanceConditionTimer(
                tiltedSeconds,
                VehicleRecoveryPolicy.IsTiltedForRecovery(upDot) &&
                planarSpeed < AntiWedgePolicy.WedgedSpeedMetersPerSecond &&
                driveIntent,
                dt);
            fallingSeconds = VehicleRecoveryPolicy.AdvanceConditionTimer(
                fallingSeconds,
                VehicleRecoveryPolicy.IsFalling(velocity.y, grounded),
                dt);
            offRoadBoggedSeconds = VehicleRecoveryPolicy.AdvanceConditionTimer(
                offRoadBoggedSeconds,
                VehicleRecoveryPolicy.IsOffRoadBogged(
                    surfaceSensor.CurrentSurface == ArcadeSurfaceKind.OffRoad,
                    grounded, planarSpeed),
                dt);

            var trigger = VehicleRecoveryPolicy.EvaluateRespawn(
                stuckDriveSeconds, wedgeSeconds, flippedSeconds, fallingSeconds,
                offRoadBoggedSeconds,
                VehicleRecoveryPolicy.IsInVoid(transform.position.y - spawnPosition.y),
                tiltedSeconds);
            if (trigger != VehicleRecoveryPolicy.RespawnTrigger.None)
            {
                RecoverToTrack("auto-" + trigger);
                return true;
            }

            // Continuous un-tilt: a slow, touching, tilted car is rotated
            // back upright (heading preserved) before it can settle into
            // the pinned-on-a-rail pose. Yaw-only target, so steering feel
            // and heading are untouched.
            // Gate on wall contact or perched, not mere road support, so
            // slow driving on a ramp/banking is never fought.
            if (AntiWedgePolicy.ShouldUnTilt(
                    upDot, planarSpeed, hasContact || perched))
            {
                var upright = Quaternion.Euler(0f,
                    AntiWedgePolicy.UprightYawDegrees(
                        transform.forward.x, transform.forward.z), 0f);
                body.MoveRotation(Quaternion.Slerp(
                    body.rotation, upright, AntiWedgePolicy.UnTiltBlend(dt)));
                var angular = body.angularVelocity;
                body.angularVelocity = new Vector3(0f, angular.y * 0.5f, 0f);
            }

            // Stage 1 anti-wedge: escalating slide/push-off/un-tilt nudge
            // before any teleport is earned.
            if ((hasContact || hasSupportContact) &&
                AntiWedgePolicy.Evaluate(wedgeSeconds, Time.time - lastWedgeNudgeAtTime) ==
                AntiWedgePolicy.WedgeAction.Nudge)
            {
                // Perched: push off the rail along the synthesized support
                // direction; wall wedge: along the contact normal.
                var normal = perched && !hasContact
                    ? crashRelay.LastSupportNormal
                    : crashRelay.LastContactNormal;
                var nudge = AntiWedgePolicy.ComputeNudge(
                    normal.x, normal.z,
                    transform.forward.x, transform.forward.z,
                    steerInput, wedgeNudgeAttempts);
                wedgeNudgeAttempts++;
                body.WakeUp();
                // Depenetrate + lift first: velocity alone is cancelled by
                // the solver while the tilted body still overlaps the rail.
                body.position += new Vector3(
                    nudge.PushOffX, nudge.LiftMeters, nudge.PushOffZ);
                // Un-tilt fully and yaw the nose toward the escape side.
                var uprightYaw = AntiWedgePolicy.UprightYawDegrees(
                    transform.forward.x, transform.forward.z);
                body.MoveRotation(Quaternion.Euler(
                    0f, uprightYaw + nudge.YawDegrees, 0f));
                body.linearVelocity = new Vector3(
                    nudge.VelocityX,
                    Mathf.Max(body.linearVelocity.y,
                        AntiWedgePolicy.NudgeLiftSpeedMetersPerSecond),
                    nudge.VelocityZ);
                body.angularVelocity = Vector3.zero;
                lastWedgeNudgeAtTime = Time.time;
                Debug.Log($"AFAREET_ANTI_WEDGE_NUDGE wedge={wedgeSeconds:0.00}s attempt={wedgeNudgeAttempts} perched={perched} yaw={nudge.YawDegrees:0}deg");
            }

            return false;
        }

        private void AdvanceGhost(float deltaTime)
        {
            if (ghostRemaining <= 0f)
                return;
            ghostRemaining -= deltaTime;
            if (ghostRemaining <= 0f)
                EndGhost();
        }

        private void BeginGhost()
        {
            EndGhost();
            ghostRemaining = VehicleRecoveryPolicy.PostRecoveryGhostSeconds;
            var ownColliders = GetComponentsInChildren<Collider>();
            foreach (var other in FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None))
            {
                if (other == this)
                    continue;
                foreach (var own in ownColliders)
                {
                    if (own.isTrigger)
                        continue;
                    foreach (var theirs in other.GetComponentsInChildren<Collider>())
                    {
                        if (theirs.isTrigger)
                            continue;
                        Physics.IgnoreCollision(own, theirs, true);
                        ghostIgnoredPairs.Add((own, theirs));
                    }
                }
            }
        }

        private void EndGhost()
        {
            ghostRemaining = 0f;
            foreach (var (own, theirs) in ghostIgnoredPairs)
            {
                if (own != null && theirs != null)
                    Physics.IgnoreCollision(own, theirs, false);
            }

            ghostIgnoredPairs.Clear();
        }

        private void OnDisable()
        {
            EndGhost();
        }

        private void ReadDesktopInput()
        {
            throttleInput = Input.GetAxisRaw("Vertical");
            steerInput = Input.GetAxisRaw("Horizontal");
            driftInput = Input.GetKey(KeyCode.Space);
            nitroInput = Input.GetKey(KeyCode.LeftShift);
            brakeInput = Input.GetKey(KeyCode.DownArrow);
        }

        public void SetPlayerInput(float throttle, float steer, bool drift, bool nitro, bool brake)
        {
            if (recoveryInputLockRemaining > 0f)
            {
                ClearDriveInputs();
                return;
            }

            throttleInput = Mathf.Clamp(throttle, -1f, 1f);
            steerInput = Mathf.Clamp(steer, -1f, 1f);
            driftInput = drift;
            nitroInput = nitro;
            brakeInput = brake;
        }

        public void Configure(ArcadeCarConfig vehicleConfig)
        {
            if (vehicleConfig == null) throw new System.ArgumentNullException(nameof(vehicleConfig));
            if (!vehicleConfig.IsValid(out var error))
                throw new System.ArgumentException(error, nameof(vehicleConfig));

            config = vehicleConfig;
            ResetExternalDriveModifier();
            body.mass = config.massKilograms;
            body.linearDamping = config.linearDamping;
            body.angularDamping = config.angularDamping;
            body.centerOfMass = config.centerOfMass;
        }

        public void SetExternalDriveModifier(ArcadeDriveModifier modifier)
        {
            ArcadeDriveModifier.ValidateInitialized(modifier, nameof(modifier));
            externalDriveModifier = modifier;
        }

        public void ResetExternalDriveModifier()
        {
            externalDriveModifier = ArcadeDriveModifier.Neutral();
        }

        public void SetAiInput(float throttle, float steer, bool drift, bool nitro, bool brake = false)
        {
            throttleInput = Mathf.Clamp(throttle, -1f, 1f);
            steerInput = Mathf.Clamp(steer, -1f, 1f);
            driftInput = drift;
            nitroInput = nitro;
            brakeInput = brake;
        }

        public void ResetRaceTransientState()
        {
            ClearDriveInputs();
            smoothedSteerInput = 0f;
            LegacyNitroEnergy = 1f;
            handlingAdapter?.ResetHandlingState();
            nitroCooldownRemaining = 0f;
            nitroWasActive = false;
            DriftEnergy = 0f;
            DriftChargeActive = false;
            stuckDriveSeconds = 0f;
            wedgeSeconds = 0f;
            flippedSeconds = 0f;
            fallingSeconds = 0f;
            offRoadBoggedSeconds = 0f;
            tiltedSeconds = 0f;
            wedgeNudgeAttempts = 0;
            EndGhost();
            recoveryInputLockRemaining = 0f;

            foreach (var trail in trails)
                trail.emitting = false;

            GetComponent<VehicleGroundingPresentation>()?.ResetPresentation();
        }

        /// <summary>
        /// Pause kill-switch live toggle: when authority is switched off
        /// mid-race, seed the legacy tank/cooldown from the adapter so
        /// the HUD does not jump to a stale full/empty tank.
        /// </summary>
        public void SyncLegacySpiritFromAdapter()
        {
            if (handlingAdapter == null) return;
            LegacyNitroEnergy = handlingAdapter.NitroEnergy;
            nitroCooldownRemaining = handlingAdapter.NitroCooldownRemaining;
            nitroWasActive = false;
        }

        public void ResetToSpawn()
        {
            RecoverToTrack("manual");
        }

        private void RecoverToTrack(string reason)
        {
            // ResetToSpawn can be invoked before Awake initializes the cached
            // Rigidbody reference (for example from EditMode or another component).
            if (body == null)
            {
                body = GetComponent<Rigidbody>();
                if (body == null)
                    throw new MissingComponentException("ArcadeCarController requires a Rigidbody for recovery.");

                spawnPosition = transform.position;
                spawnRotation = transform.rotation;
            }

            var checkpoint = GetComponent<LastCheckpointTracker>();
            var source = "spawn";
            var targetPosition = spawnPosition + Vector3.up * VehicleRecoveryPolicy.RecoveryUpOffsetMeters;
            var targetRotation = spawnRotation;

            if (checkpoint != null)
            {
                var selected = VehicleRecoveryPolicy.SelectRespawnSource(
                    checkpoint.HasCheckpoint,
                    checkpoint.HasCheckpoint
                        ? PlanarDistance(transform.position, checkpoint.Position)
                        : -1f,
                    checkpoint.HasRespawnCandidate,
                    checkpoint.HasRespawnCandidate
                        ? PlanarDistance(transform.position, checkpoint.RespawnCandidatePosition)
                        : -1f,
                    checkpoint.RespawnCandidateAdvanceAllowed);
                if (selected == VehicleRecoveryPolicy.RespawnSource.NearestTrackPoint)
                {
                    targetPosition = checkpoint.RespawnCandidateRecoveryPosition;
                    targetRotation = checkpoint.RespawnCandidateRotation;
                    source = "nearest-track-point";
                }
                else if (selected == VehicleRecoveryPolicy.RespawnSource.LastCheckpoint)
                {
                    targetPosition = checkpoint.RecoveryPosition;
                    targetRotation = checkpoint.Rotation;
                    source = "checkpoint";
                }
            }

            // Teleport the physics body directly; using Transform.SetPositionAndRotation on
            // an interpolated dynamic Rigidbody can leave the physics pose/contact state one
            // simulation step behind the visual Transform.
            // Respawn upright: yaw-only rotation, never carrying the
            // barrier tilt (or a tilted checkpoint pose) into the respawn.
            var targetForward = targetRotation * Vector3.forward;
            targetRotation = Quaternion.Euler(0f,
                AntiWedgePolicy.UprightYawDegrees(targetForward.x, targetForward.z), 0f);
            body.WakeUp();
            body.position = targetPosition;
            body.rotation = targetRotation;
            if (crashRelay == null)
                crashRelay = GetComponent<CrashResponseRelay>();
            crashRelay?.ClearContacts();
            // Rolling start facing track direction (never back to 000), plus a
            // brief ghost window so respawning into traffic cannot instantly
            // re-wedge the car. Nitro is not refilled or re-triggered here;
            // the adapter is only notified to end any active boost cleanly.
            var facing = targetRotation * Vector3.forward;
            facing.y = 0f;
            body.linearVelocity = facing.sqrMagnitude > 0.0001f
                ? facing.normalized * VehicleRecoveryPolicy.RecoveryRollingSpeedMetersPerSecond
                : Vector3.zero;
            body.angularVelocity = Vector3.zero;
            BeginGhost();
            ClearDriveInputs();
            stuckDriveSeconds = 0f;
            wedgeSeconds = 0f;
            flippedSeconds = 0f;
            fallingSeconds = 0f;
            offRoadBoggedSeconds = 0f;
            tiltedSeconds = 0f;
            wedgeNudgeAttempts = 0;
            RecoveryTriggered?.Invoke(reason);
            recoveryInputLockRemaining = VehicleRecoveryPolicy.PostRecoveryInputLockSeconds;
            DriftEnergy = 0f;
            if (config != null && nitroWasActive)
                nitroCooldownRemaining = Mathf.Max(nitroCooldownRemaining, config.nitroCooldownSeconds);
            nitroWasActive = false;
            DriftChargeActive = false;
            handlingAdapter?.NotifyRecovered();
            GetComponent<VehicleGroundingPresentation>()?.ResetPresentation();

            Debug.Log(
                $"AFAREET_UVEH012_RECOVERY reason={reason} source={source} " +
                $"inputLock={VehicleRecoveryPolicy.PostRecoveryInputLockSeconds:0.00}s");
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void ClearDriveInputs()
        {
            throttleInput = 0f;
            steerInput = 0f;
            driftInput = false;
            nitroInput = false;
            brakeInput = false;
        }
    }
}
