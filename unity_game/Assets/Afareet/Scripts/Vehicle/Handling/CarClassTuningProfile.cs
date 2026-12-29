using System;

namespace Afareet.Vehicle.Handling
{
    /// <summary>
    /// Handling character classes. Original 3Fareet archetypes; a catalog car
    /// maps onto one class and its normalised stats scale the class preset.
    /// </summary>
    public enum CarClass
    {
        /// <summary>Balanced city car: forgiving, moderate everything.</summary>
        Street = 0,
        /// <summary>Sharper steering, stronger brakes, eager rotation.</summary>
        Sport = 1,
        /// <summary>Very fast, high grip, heavy downforce, twitchy at the limit.</summary>
        Super = 2,
        /// <summary>Heavy, huge straight-line shove, lazy turn-in, slides wide.</summary>
        Muscle = 3,
        /// <summary>Built to slide: low rear grip, big counter-steer window.</summary>
        DriftTuned = 4,
        /// <summary>Appended (never renumber above: serialized prefabs and
        /// saves store the integer). Beyond Super: highest top speed,
        /// shortest shifts, most downforce, least forgiving at the limit.</summary>
        Hyper = 5
    }

    /// <summary>
    /// Data-driven powertrain + driven-tyre tuning for one class (Q2):
    /// RPM/gear model, shift cut, launch/burnout, reverse and accel
    /// taper, brake-reverse transition, ABS, and the tyre grip-curve
    /// shape consumed via HandlingMath.TireGripCurveScale /
    /// CombinedSlipScale. One table per class in
    /// <see cref="DefaultFor"/>; policies contain no per-class magic.
    /// </summary>
    public readonly struct PowertrainTuning
    {
        public PowertrainTuning(
            float idleRpm, float redlineRpm, int gearCount,
            float firstGearTopSpeedRatio, float downshiftRpmFraction,
            float shiftDurationSeconds, float shiftTorqueScale,
            float rpmResponsePerSecond,
            float launchRpm, float launchInitialTorqueScale,
            float launchRampSeconds, float launchBoostTorqueScale,
            float launchBoostSeconds, float burnoutChargeSeconds,
            float burnoutTorqueScale,
            float reverseAccelerationScale,
            float accelerationTaperAtLaunch,
            float accelerationTaperAtTopSpeed,
            float brakeReverseTransitionSpeedMetersPerSecond,
            float absMinimumSpeedMetersPerSecond,
            float absPulseFrequencyHz, float absModulationDepth,
            float absSurfaceGripThreshold,
            float tirePeakSlipAngleDegrees,
            float tireResidualSlipAngleDegrees,
            float tireResidualGripFraction,
            float tireLateralCapacityMetersPerSecondSquared)
        {
            IdleRpm = idleRpm;
            RedlineRpm = redlineRpm;
            GearCount = gearCount;
            FirstGearTopSpeedRatio = firstGearTopSpeedRatio;
            DownshiftRpmFraction = downshiftRpmFraction;
            ShiftDurationSeconds = shiftDurationSeconds;
            ShiftTorqueScale = shiftTorqueScale;
            RpmResponsePerSecond = rpmResponsePerSecond;
            LaunchRpm = launchRpm;
            LaunchInitialTorqueScale = launchInitialTorqueScale;
            LaunchRampSeconds = launchRampSeconds;
            LaunchBoostTorqueScale = launchBoostTorqueScale;
            LaunchBoostSeconds = launchBoostSeconds;
            BurnoutChargeSeconds = burnoutChargeSeconds;
            BurnoutTorqueScale = burnoutTorqueScale;
            ReverseAccelerationScale = reverseAccelerationScale;
            AccelerationTaperAtLaunch = accelerationTaperAtLaunch;
            AccelerationTaperAtTopSpeed = accelerationTaperAtTopSpeed;
            BrakeReverseTransitionSpeedMetersPerSecond =
                brakeReverseTransitionSpeedMetersPerSecond;
            AbsMinimumSpeedMetersPerSecond = absMinimumSpeedMetersPerSecond;
            AbsPulseFrequencyHz = absPulseFrequencyHz;
            AbsModulationDepth = absModulationDepth;
            AbsSurfaceGripThreshold = absSurfaceGripThreshold;
            TirePeakSlipAngleDegrees = tirePeakSlipAngleDegrees;
            TireResidualSlipAngleDegrees = tireResidualSlipAngleDegrees;
            TireResidualGripFraction = tireResidualGripFraction;
            TireLateralCapacityMetersPerSecondSquared =
                tireLateralCapacityMetersPerSecondSquared;
            Validate();
        }

        public float IdleRpm { get; }
        public float RedlineRpm { get; }
        public int GearCount { get; }
        /// <summary>Gear tops form a geometric ladder from this fraction
        /// of top speed (1st) to 1.0 (top gear).</summary>
        public float FirstGearTopSpeedRatio { get; }
        /// <summary>RPM fraction (of redline) the engine drops to after an
        /// upshift; also the in-gear entry fraction above 1st.</summary>
        public float DownshiftRpmFraction { get; }
        public float ShiftDurationSeconds { get; }
        /// <summary>Drive torque retained while shifting, 0..1.</summary>
        public float ShiftTorqueScale { get; }
        public float RpmResponsePerSecond { get; }
        /// <summary>Rev target while holding a burnout / launch.</summary>
        public float LaunchRpm { get; }
        /// <summary>Torque scale at the first instant of a plain launch;
        /// ramps to 1 over <see cref="LaunchRampSeconds"/> (traction).</summary>
        public float LaunchInitialTorqueScale { get; }
        public float LaunchRampSeconds { get; }
        /// <summary>Torque scale after releasing a charged burnout.</summary>
        public float LaunchBoostTorqueScale { get; }
        public float LaunchBoostSeconds { get; }
        /// <summary>Seconds of held burnout to reach full charge.</summary>
        public float BurnoutChargeSeconds { get; }
        /// <summary>Drive retained while burning out (mostly wheelspin).</summary>
        public float BurnoutTorqueScale { get; }
        /// <summary>Reverse drive as a fraction of forward acceleration.
        /// Replaces the old hard-coded 0.45 in the step policy.</summary>
        public float ReverseAccelerationScale { get; }
        public float AccelerationTaperAtLaunch { get; }
        public float AccelerationTaperAtTopSpeed { get; }
        /// <summary>At/below this forward speed the brake pedal becomes
        /// reverse drive (one-button brake/reverse); above it, braking.</summary>
        public float BrakeReverseTransitionSpeedMetersPerSecond { get; }
        public float AbsMinimumSpeedMetersPerSecond { get; }
        public float AbsPulseFrequencyHz { get; }
        /// <summary>Peak brake-force modulation depth under ABS, 0..1.</summary>
        public float AbsModulationDepth { get; }
        /// <summary>ABS only intervenes when surface grip multiplier is
        /// below this (lock risk); dry asphalt braking is untouched.</summary>
        public float AbsSurfaceGripThreshold { get; }
        public float TirePeakSlipAngleDegrees { get; }
        public float TireResidualSlipAngleDegrees { get; }
        public float TireResidualGripFraction { get; }
        /// <summary>Lateral-acceleration capacity for the friction
        /// circle (combined-slip) denominator, m/s^2.</summary>
        public float TireLateralCapacityMetersPerSecondSquared { get; }

        public void Validate()
        {
            RequireFinite(IdleRpm, nameof(IdleRpm));
            RequireFinite(RedlineRpm, nameof(RedlineRpm));
            if (IdleRpm <= 0f || RedlineRpm <= IdleRpm)
                throw new ArgumentOutOfRangeException(nameof(RedlineRpm));
            if (GearCount < 1 || GearCount > 10)
                throw new ArgumentOutOfRangeException(nameof(GearCount));
            RequireRange(FirstGearTopSpeedRatio, 0.02f, 1f,
                nameof(FirstGearTopSpeedRatio));
            if (GearCount > 1 && FirstGearTopSpeedRatio >= 1f)
                throw new ArgumentOutOfRangeException(nameof(FirstGearTopSpeedRatio));
            RequireRange(DownshiftRpmFraction, 0.1f, 0.95f,
                nameof(DownshiftRpmFraction));
            RequireRange(ShiftDurationSeconds, 0f, 2f, nameof(ShiftDurationSeconds));
            RequireRange(ShiftTorqueScale, 0f, 1f, nameof(ShiftTorqueScale));
            RequirePositive(RpmResponsePerSecond, nameof(RpmResponsePerSecond));
            RequireRange(LaunchRpm, IdleRpm, RedlineRpm, nameof(LaunchRpm));
            RequireRange(LaunchInitialTorqueScale, 0f, 1.5f,
                nameof(LaunchInitialTorqueScale));
            RequireRange(LaunchRampSeconds, 0f, 5f, nameof(LaunchRampSeconds));
            RequireRange(LaunchBoostTorqueScale, 0f, 2f,
                nameof(LaunchBoostTorqueScale));
            RequireRange(LaunchBoostSeconds, 0f, 5f, nameof(LaunchBoostSeconds));
            RequirePositive(BurnoutChargeSeconds, nameof(BurnoutChargeSeconds));
            RequireRange(BurnoutTorqueScale, 0f, 1f, nameof(BurnoutTorqueScale));
            RequireRange(ReverseAccelerationScale, 0f, 1f,
                nameof(ReverseAccelerationScale));
            RequirePositive(AccelerationTaperAtLaunch,
                nameof(AccelerationTaperAtLaunch));
            RequireRange(AccelerationTaperAtTopSpeed, 0f,
                AccelerationTaperAtLaunch, nameof(AccelerationTaperAtTopSpeed));
            RequireRange(BrakeReverseTransitionSpeedMetersPerSecond, 0f, 10f,
                nameof(BrakeReverseTransitionSpeedMetersPerSecond));
            RequireRange(AbsMinimumSpeedMetersPerSecond, 0f, 50f,
                nameof(AbsMinimumSpeedMetersPerSecond));
            RequirePositive(AbsPulseFrequencyHz, nameof(AbsPulseFrequencyHz));
            RequireRange(AbsModulationDepth, 0f, 0.9f, nameof(AbsModulationDepth));
            RequireRange(AbsSurfaceGripThreshold, 0f, 2f,
                nameof(AbsSurfaceGripThreshold));
            RequirePositive(TirePeakSlipAngleDegrees,
                nameof(TirePeakSlipAngleDegrees));
            RequireFinite(TireResidualSlipAngleDegrees,
                nameof(TireResidualSlipAngleDegrees));
            if (TireResidualSlipAngleDegrees <= TirePeakSlipAngleDegrees)
                throw new ArgumentOutOfRangeException(
                    nameof(TireResidualSlipAngleDegrees));
            RequireRange(TireResidualGripFraction, 0f, 1f,
                nameof(TireResidualGripFraction));
            RequirePositive(TireLateralCapacityMetersPerSecondSquared,
                nameof(TireLateralCapacityMetersPerSecondSquared));
        }

        internal static void RequireFinite(float value, string name)
        {
            // NaN fails every range comparison, so finiteness is checked
            // explicitly first everywhere in this file.
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name);
        }

        private static void RequirePositive(float value, string name)
        {
            RequireFinite(value, name);
            if (value <= 0f) throw new ArgumentOutOfRangeException(name);
        }

        private static void RequireRange(float value, float min, float max, string name)
        {
            RequireFinite(value, name);
            if (value < min || value > max)
                throw new ArgumentOutOfRangeException(name);
        }

        /// <summary>Per-class powertrain table. Street preserves the
        /// legacy constants exactly (taper 1.18-&gt;0.38, reverse 0.45).</summary>
        public static PowertrainTuning DefaultFor(CarClass carClass)
        {
            switch (carClass)
            {
                case CarClass.Sport:
                    return new PowertrainTuning(
                        950f, 7200f, 7, 0.16f, 0.58f, 0.22f, 0.30f, 7.5f,
                        3800f, 0.85f, 0.42f, 1.20f, 0.8f, 1.0f, 0.15f,
                        0.45f, 1.20f, 0.40f, 1.2f, 6f, 10f, 0.16f, 0.85f,
                        7.5f, 26f, 0.58f, 28f);
                case CarClass.Super:
                    return new PowertrainTuning(
                        1000f, 8200f, 7, 0.15f, 0.60f, 0.18f, 0.35f, 9f,
                        4500f, 0.88f, 0.35f, 1.22f, 0.7f, 0.9f, 0.12f,
                        0.42f, 1.22f, 0.42f, 1.2f, 6f, 11f, 0.15f, 0.85f,
                        7f, 24f, 0.62f, 34f);
                case CarClass.Muscle:
                    // Low redline, long lazy shifts, burnout king.
                    return new PowertrainTuning(
                        750f, 5800f, 6, 0.20f, 0.52f, 0.32f, 0.20f, 5f,
                        3000f, 0.78f, 0.60f, 1.25f, 1.0f, 1.4f, 0.10f,
                        0.48f, 1.25f, 0.36f, 1.2f, 6f, 8f, 0.20f, 0.85f,
                        9f, 32f, 0.50f, 22f);
                case CarClass.DriftTuned:
                    return new PowertrainTuning(
                        900f, 7000f, 6, 0.17f, 0.57f, 0.24f, 0.28f, 7f,
                        4000f, 0.84f, 0.45f, 1.18f, 0.8f, 1.0f, 0.18f,
                        0.45f, 1.18f, 0.38f, 1.2f, 6f, 10f, 0.16f, 0.85f,
                        10f, 38f, 0.45f, 26f);
                case CarClass.Hyper:
                    return new PowertrainTuning(
                        1100f, 9000f, 8, 0.13f, 0.62f, 0.14f, 0.40f, 10.5f,
                        5200f, 0.90f, 0.30f, 1.24f, 0.65f, 0.8f, 0.12f,
                        0.40f, 1.24f, 0.45f, 1.2f, 6f, 12f, 0.14f, 0.85f,
                        6.5f, 22f, 0.66f, 40f);
                case CarClass.Street:
                default:
                    // Unknown values fall back to Street powertrain data;
                    // the profile constructor rejects undefined classes.
                    return new PowertrainTuning(
                        900f, 6500f, 6, 0.18f, 0.55f, 0.28f, 0.25f, 6f,
                        3200f, 0.82f, 0.50f, 1.18f, 0.8f, 1.2f, 0.15f,
                        0.45f, 1.18f, 0.38f, 1.2f, 6f, 9f, 0.18f, 0.85f,
                        8f, 28f, 0.55f, 24f);
            }
        }
    }

    /// <summary>
    /// Immutable tuning set for one car. All values are SI-ish arcade units:
    /// metres, seconds, degrees where named. Policies read this; nothing
    /// mutates it at runtime, so a profile can be shared by every rival of
    /// the same class.
    /// </summary>
    public sealed class CarClassTuningProfile
    {
        public CarClass Class { get; }
        public float MassKilograms { get; }
        public float WheelbaseMeters { get; }
        public float TrackWidthMeters { get; }
        public float CenterOfGravityHeightMeters { get; }
        /// <summary>Static front-axle load share, 0..1 (0.55 = nose-heavy).</summary>
        public float StaticFrontLoadShare { get; }

        public float MaxSpeedMetersPerSecond { get; }
        public float AccelerationMetersPerSecondSquared { get; }
        public float BrakeDecelerationMetersPerSecondSquared { get; }
        public float ReverseMaxSpeedMetersPerSecond { get; }

        /// <summary>Yaw rate at full lock at parking speeds, degrees/second.</summary>
        public float LowSpeedYawRateDegreesPerSecond { get; }
        /// <summary>Yaw rate at full lock near top speed, degrees/second.</summary>
        public float HighSpeedYawRateDegreesPerSecond { get; }
        /// <summary>How fast steering input may travel, input units/second.</summary>
        public float SteerAttackPerSecond { get; }
        public float SteerReleasePerSecond { get; }

        /// <summary>Lateral-slip decay rate (1/s) at full grip. Higher = planted.</summary>
        public float GripPerSecond { get; }
        /// <summary>Lateral-slip decay rate while fully drifting.</summary>
        public float DriftGripPerSecond { get; }
        /// <summary>Slip angle the drift model tries to hold, degrees.</summary>
        public float DriftTargetSlipAngleDegrees { get; }
        /// <summary>Extra yaw authority while counter-steering a drift, 0..1.</summary>
        public float CounterSteerAuthority { get; }
        /// <summary>Downforce grip bonus at top speed, as a grip multiplier add-on.</summary>
        public float DownforceGripAtTopSpeed { get; }

        public float NitroForceMetersPerSecondSquared { get; }
        /// <summary>Top-speed multiplier while nitro is active (&gt; 1).</summary>
        public float NitroTopSpeedMultiplier { get; }
        public float NitroConsumptionPerSecond { get; }
        public float NitroRefillPerSecond { get; }

        public float HandbrakeDecelerationMetersPerSecondSquared { get; }
        /// <summary>Rear grip retained while the handbrake is held, 0..1.</summary>
        public float HandbrakeRearGripScale { get; }
        /// <summary>RPM/gear/launch/brake/tyre-curve tuning (Q2).</summary>
        public PowertrainTuning Powertrain { get; }

        public CarClassTuningProfile(
            CarClass carClass,
            float massKilograms,
            float wheelbaseMeters,
            float trackWidthMeters,
            float centerOfGravityHeightMeters,
            float staticFrontLoadShare,
            float maxSpeedMetersPerSecond,
            float accelerationMetersPerSecondSquared,
            float brakeDecelerationMetersPerSecondSquared,
            float reverseMaxSpeedMetersPerSecond,
            float lowSpeedYawRateDegreesPerSecond,
            float highSpeedYawRateDegreesPerSecond,
            float steerAttackPerSecond,
            float steerReleasePerSecond,
            float gripPerSecond,
            float driftGripPerSecond,
            float driftTargetSlipAngleDegrees,
            float counterSteerAuthority,
            float downforceGripAtTopSpeed,
            float nitroForceMetersPerSecondSquared,
            float nitroTopSpeedMultiplier,
            float nitroConsumptionPerSecond,
            float nitroRefillPerSecond,
            float handbrakeDecelerationMetersPerSecondSquared,
            float handbrakeRearGripScale,
            PowertrainTuning? powertrain = null)
        {
            Class = carClass;
            MassKilograms = massKilograms;
            WheelbaseMeters = wheelbaseMeters;
            TrackWidthMeters = trackWidthMeters;
            CenterOfGravityHeightMeters = centerOfGravityHeightMeters;
            StaticFrontLoadShare = staticFrontLoadShare;
            MaxSpeedMetersPerSecond = maxSpeedMetersPerSecond;
            AccelerationMetersPerSecondSquared = accelerationMetersPerSecondSquared;
            BrakeDecelerationMetersPerSecondSquared = brakeDecelerationMetersPerSecondSquared;
            ReverseMaxSpeedMetersPerSecond = reverseMaxSpeedMetersPerSecond;
            LowSpeedYawRateDegreesPerSecond = lowSpeedYawRateDegreesPerSecond;
            HighSpeedYawRateDegreesPerSecond = highSpeedYawRateDegreesPerSecond;
            SteerAttackPerSecond = steerAttackPerSecond;
            SteerReleasePerSecond = steerReleasePerSecond;
            GripPerSecond = gripPerSecond;
            DriftGripPerSecond = driftGripPerSecond;
            DriftTargetSlipAngleDegrees = driftTargetSlipAngleDegrees;
            CounterSteerAuthority = counterSteerAuthority;
            DownforceGripAtTopSpeed = downforceGripAtTopSpeed;
            NitroForceMetersPerSecondSquared = nitroForceMetersPerSecondSquared;
            NitroTopSpeedMultiplier = nitroTopSpeedMultiplier;
            NitroConsumptionPerSecond = nitroConsumptionPerSecond;
            NitroRefillPerSecond = nitroRefillPerSecond;
            HandbrakeDecelerationMetersPerSecondSquared = handbrakeDecelerationMetersPerSecondSquared;
            HandbrakeRearGripScale = handbrakeRearGripScale;
            Powertrain = powertrain ?? PowertrainTuning.DefaultFor(carClass);
            Validate();
        }

        public void Validate()
        {
            if (Class < CarClass.Street || Class > CarClass.Hyper)
                throw new ArgumentOutOfRangeException(nameof(Class));
            // NaN/Infinity slip through every comparison below; reject
            // them explicitly for every numeric field.
            PowertrainTuning.RequireFinite(MassKilograms, nameof(MassKilograms));
            PowertrainTuning.RequireFinite(WheelbaseMeters, nameof(WheelbaseMeters));
            PowertrainTuning.RequireFinite(TrackWidthMeters, nameof(TrackWidthMeters));
            PowertrainTuning.RequireFinite(CenterOfGravityHeightMeters, nameof(CenterOfGravityHeightMeters));
            PowertrainTuning.RequireFinite(StaticFrontLoadShare, nameof(StaticFrontLoadShare));
            PowertrainTuning.RequireFinite(MaxSpeedMetersPerSecond, nameof(MaxSpeedMetersPerSecond));
            PowertrainTuning.RequireFinite(AccelerationMetersPerSecondSquared, nameof(AccelerationMetersPerSecondSquared));
            PowertrainTuning.RequireFinite(BrakeDecelerationMetersPerSecondSquared, nameof(BrakeDecelerationMetersPerSecondSquared));
            PowertrainTuning.RequireFinite(ReverseMaxSpeedMetersPerSecond, nameof(ReverseMaxSpeedMetersPerSecond));
            PowertrainTuning.RequireFinite(LowSpeedYawRateDegreesPerSecond, nameof(LowSpeedYawRateDegreesPerSecond));
            PowertrainTuning.RequireFinite(HighSpeedYawRateDegreesPerSecond, nameof(HighSpeedYawRateDegreesPerSecond));
            PowertrainTuning.RequireFinite(SteerAttackPerSecond, nameof(SteerAttackPerSecond));
            PowertrainTuning.RequireFinite(SteerReleasePerSecond, nameof(SteerReleasePerSecond));
            PowertrainTuning.RequireFinite(GripPerSecond, nameof(GripPerSecond));
            PowertrainTuning.RequireFinite(DriftGripPerSecond, nameof(DriftGripPerSecond));
            PowertrainTuning.RequireFinite(DriftTargetSlipAngleDegrees, nameof(DriftTargetSlipAngleDegrees));
            PowertrainTuning.RequireFinite(CounterSteerAuthority, nameof(CounterSteerAuthority));
            PowertrainTuning.RequireFinite(DownforceGripAtTopSpeed, nameof(DownforceGripAtTopSpeed));
            PowertrainTuning.RequireFinite(NitroForceMetersPerSecondSquared, nameof(NitroForceMetersPerSecondSquared));
            PowertrainTuning.RequireFinite(NitroTopSpeedMultiplier, nameof(NitroTopSpeedMultiplier));
            PowertrainTuning.RequireFinite(NitroConsumptionPerSecond, nameof(NitroConsumptionPerSecond));
            PowertrainTuning.RequireFinite(NitroRefillPerSecond, nameof(NitroRefillPerSecond));
            PowertrainTuning.RequireFinite(HandbrakeDecelerationMetersPerSecondSquared, nameof(HandbrakeDecelerationMetersPerSecondSquared));
            PowertrainTuning.RequireFinite(HandbrakeRearGripScale, nameof(HandbrakeRearGripScale));
            Powertrain.Validate();
            if (MassKilograms <= 0f) throw new ArgumentOutOfRangeException(nameof(MassKilograms));
            if (WheelbaseMeters <= 0f) throw new ArgumentOutOfRangeException(nameof(WheelbaseMeters));
            if (TrackWidthMeters <= 0f) throw new ArgumentOutOfRangeException(nameof(TrackWidthMeters));
            if (CenterOfGravityHeightMeters < 0f)
                throw new ArgumentOutOfRangeException(nameof(CenterOfGravityHeightMeters));
            if (StaticFrontLoadShare < 0.2f || StaticFrontLoadShare > 0.8f)
                throw new ArgumentOutOfRangeException(nameof(StaticFrontLoadShare));
            if (MaxSpeedMetersPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(MaxSpeedMetersPerSecond));
            if (AccelerationMetersPerSecondSquared <= 0f)
                throw new ArgumentOutOfRangeException(nameof(AccelerationMetersPerSecondSquared));
            if (BrakeDecelerationMetersPerSecondSquared <= 0f)
                throw new ArgumentOutOfRangeException(nameof(BrakeDecelerationMetersPerSecondSquared));
            if (ReverseMaxSpeedMetersPerSecond < 0f ||
                ReverseMaxSpeedMetersPerSecond > MaxSpeedMetersPerSecond)
                throw new ArgumentOutOfRangeException(nameof(ReverseMaxSpeedMetersPerSecond));
            if (LowSpeedYawRateDegreesPerSecond <= 0f || HighSpeedYawRateDegreesPerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(LowSpeedYawRateDegreesPerSecond));
            if (SteerAttackPerSecond <= 0f || SteerReleasePerSecond <= 0f)
                throw new ArgumentOutOfRangeException(nameof(SteerAttackPerSecond));
            if (GripPerSecond <= 0f) throw new ArgumentOutOfRangeException(nameof(GripPerSecond));
            if (DriftGripPerSecond <= 0f || DriftGripPerSecond >= GripPerSecond)
                throw new ArgumentOutOfRangeException(nameof(DriftGripPerSecond));
            if (DriftTargetSlipAngleDegrees < 5f || DriftTargetSlipAngleDegrees > 60f)
                throw new ArgumentOutOfRangeException(nameof(DriftTargetSlipAngleDegrees));
            if (CounterSteerAuthority < 0f || CounterSteerAuthority > 1f)
                throw new ArgumentOutOfRangeException(nameof(CounterSteerAuthority));
            if (DownforceGripAtTopSpeed < 0f)
                throw new ArgumentOutOfRangeException(nameof(DownforceGripAtTopSpeed));
            if (NitroForceMetersPerSecondSquared < 0f)
                throw new ArgumentOutOfRangeException(nameof(NitroForceMetersPerSecondSquared));
            if (NitroTopSpeedMultiplier < 1f || NitroTopSpeedMultiplier > 1.6f)
                throw new ArgumentOutOfRangeException(nameof(NitroTopSpeedMultiplier));
            if (NitroConsumptionPerSecond <= 0f || NitroRefillPerSecond < 0f)
                throw new ArgumentOutOfRangeException(nameof(NitroConsumptionPerSecond));
            if (HandbrakeDecelerationMetersPerSecondSquared < 0f)
                throw new ArgumentOutOfRangeException(nameof(HandbrakeDecelerationMetersPerSecondSquared));
            if (HandbrakeRearGripScale < 0f || HandbrakeRearGripScale > 1f)
                throw new ArgumentOutOfRangeException(nameof(HandbrakeRearGripScale));
        }

        /// <summary>Yaw-rate authority interpolated by speed ratio (0..1 of top speed).</summary>
        public float YawRateDegreesPerSecond(float speedRatio)
        {
            // Authority falls with speed so a full-lock tap at 200 km/h is a
            // lane change, not a spin; the curve keeps mid-speed agility.
            var t = HandlingMath.SmoothStep01(speedRatio);
            return HandlingMath.Lerp(LowSpeedYawRateDegreesPerSecond, HighSpeedYawRateDegreesPerSecond, t);
        }

        public static CarClassTuningProfile ForClass(CarClass carClass)
        {
            switch (carClass)
            {
                case CarClass.Street:
                    return new CarClassTuningProfile(
                        carClass, 1180f, 2.65f, 1.55f, 0.52f, 0.55f,
                        48f, 30f, 34f, 14f,
                        95f, 38f, 6.5f, 9f,
                        8.0f, 2.2f, 28f, 0.55f, 0.10f,
                        22f, 1.20f, 0.22f, 0.05f,
                        16f, 0.30f);
                case CarClass.Sport:
                    return new CarClassTuningProfile(
                        carClass, 1280f, 2.70f, 1.60f, 0.48f, 0.53f,
                        56f, 36f, 42f, 15f,
                        105f, 42f, 7.5f, 10f,
                        9.0f, 2.4f, 32f, 0.65f, 0.18f,
                        26f, 1.22f, 0.24f, 0.05f,
                        18f, 0.26f);
                case CarClass.Super:
                    return new CarClassTuningProfile(
                        carClass, 1380f, 2.75f, 1.68f, 0.42f, 0.46f,
                        68f, 44f, 52f, 16f,
                        100f, 36f, 8.5f, 11f,
                        10.5f, 3.0f, 30f, 0.60f, 0.35f,
                        32f, 1.25f, 0.28f, 0.045f,
                        20f, 0.32f);
                case CarClass.Muscle:
                    return new CarClassTuningProfile(
                        carClass, 1650f, 2.85f, 1.62f, 0.55f, 0.56f,
                        54f, 38f, 32f, 14f,
                        82f, 32f, 5.5f, 8f,
                        7.0f, 1.8f, 36f, 0.50f, 0.06f,
                        30f, 1.24f, 0.26f, 0.055f,
                        15f, 0.24f);
                case CarClass.DriftTuned:
                    return new CarClassTuningProfile(
                        carClass, 1120f, 2.60f, 1.58f, 0.46f, 0.52f,
                        52f, 34f, 38f, 15f,
                        115f, 48f, 8f, 11f,
                        8.5f, 1.6f, 42f, 0.85f, 0.12f,
                        24f, 1.20f, 0.20f, 0.07f,
                        19f, 0.18f);
                case CarClass.Hyper:
                    return new CarClassTuningProfile(
                        carClass, 1420f, 2.80f, 1.72f, 0.40f, 0.45f,
                        78f, 52f, 60f, 17f,
                        98f, 34f, 9f, 11.5f,
                        11.5f, 3.2f, 29f, 0.58f, 0.45f,
                        38f, 1.27f, 0.32f, 0.04f,
                        21f, 0.34f);
                default:
                    throw new ArgumentOutOfRangeException(nameof(carClass), carClass, null);
            }
        }

        /// <summary>
        /// Scales a class preset by a catalog car's normalised 0..1 stats
        /// (VehicleDefinition.TopSpeed / Acceleration / Handling / Drift).
        /// 0.5 is neutral; the full stat range moves a value by about ±20%,
        /// so class character always dominates individual cars.
        /// </summary>
        public static CarClassTuningProfile FromNormalizedStats(
            CarClass carClass,
            float topSpeedStat,
            float accelerationStat,
            float handlingStat,
            float driftStat)
        {
            var b = ForClass(carClass);
            var speedScale = StatScale(topSpeedStat);
            var accelScale = StatScale(accelerationStat);
            var handlingScale = StatScale(handlingStat);
            var driftScale = StatScale(driftStat);
            return new CarClassTuningProfile(
                carClass,
                b.MassKilograms,
                b.WheelbaseMeters,
                b.TrackWidthMeters,
                b.CenterOfGravityHeightMeters,
                b.StaticFrontLoadShare,
                b.MaxSpeedMetersPerSecond * speedScale,
                b.AccelerationMetersPerSecondSquared * accelScale,
                b.BrakeDecelerationMetersPerSecondSquared * handlingScale,
                b.ReverseMaxSpeedMetersPerSecond,
                b.LowSpeedYawRateDegreesPerSecond * handlingScale,
                b.HighSpeedYawRateDegreesPerSecond * handlingScale,
                b.SteerAttackPerSecond * handlingScale,
                b.SteerReleasePerSecond,
                b.GripPerSecond * handlingScale,
                // A higher drift stat slides more easily: lower drift grip,
                // but never at/above the (also scaled) normal grip.
                Math.Min(b.DriftGripPerSecond / driftScale, b.GripPerSecond * handlingScale * 0.9f),
                HandlingMath.Clamp(b.DriftTargetSlipAngleDegrees * driftScale, 5f, 60f),
                HandlingMath.Clamp01(b.CounterSteerAuthority * driftScale),
                b.DownforceGripAtTopSpeed,
                b.NitroForceMetersPerSecondSquared * accelScale,
                b.NitroTopSpeedMultiplier,
                b.NitroConsumptionPerSecond,
                b.NitroRefillPerSecond * driftScale,
                b.HandbrakeDecelerationMetersPerSecondSquared,
                b.HandbrakeRearGripScale,
                b.Powertrain);
        }

        /// <summary>
        /// Garage upgrade scaling for the authority handling model.
        /// Without this, engine/tires/nitro purchases only scaled the
        /// legacy ArcadeCarConfig, which the default authority adapter
        /// never reads — paid upgrades did nothing. Scales are the
        /// GarageEffects multipliers (1 = stock); invalid scales fall
        /// back to 1 so a bad caller cannot brick the car.
        /// </summary>
        public CarClassTuningProfile WithGarageScales(
            float accelerationScale, float maxSpeedScale,
            float gripScale, float driftGripScale, float steerScale,
            float nitroForceScale, float nitroConsumptionScale,
            float nitroRechargeScale)
        {
            var accel = ValidScale(accelerationScale);
            var topSpeed = ValidScale(maxSpeedScale);
            var grip = ValidScale(gripScale);
            var driftGrip = ValidScale(driftGripScale);
            var steer = ValidScale(steerScale);
            return new CarClassTuningProfile(
                Class,
                MassKilograms, WheelbaseMeters, TrackWidthMeters,
                CenterOfGravityHeightMeters, StaticFrontLoadShare,
                MaxSpeedMetersPerSecond * topSpeed,
                AccelerationMetersPerSecondSquared * accel,
                BrakeDecelerationMetersPerSecondSquared,
                ReverseMaxSpeedMetersPerSecond,
                LowSpeedYawRateDegreesPerSecond * steer,
                HighSpeedYawRateDegreesPerSecond * steer,
                SteerAttackPerSecond, SteerReleasePerSecond,
                GripPerSecond * grip,
                // Drift grip must stay below normal grip (Validate).
                Math.Min(DriftGripPerSecond * driftGrip,
                         GripPerSecond * grip * 0.9f),
                DriftTargetSlipAngleDegrees, CounterSteerAuthority,
                DownforceGripAtTopSpeed,
                NitroForceMetersPerSecondSquared * ValidScale(nitroForceScale),
                NitroTopSpeedMultiplier,
                NitroConsumptionPerSecond * ValidScale(nitroConsumptionScale),
                NitroRefillPerSecond * ValidScale(nitroRechargeScale),
                HandbrakeDecelerationMetersPerSecondSquared,
                HandbrakeRearGripScale,
                Powertrain);
        }

        private static float ValidScale(float scale) =>
            float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f
                ? 1f
                : Math.Max(0.5f, Math.Min(1.5f, scale));

        private static float StatScale(float stat)
        {
            // A corrupt/NaN catalog stat is neutral (0.5), not minimum.
            var safe = float.IsNaN(stat) || float.IsInfinity(stat) ? 0.5f : stat;
            return 0.8f + (0.4f * HandlingMath.Clamp01(safe));
        }
    }
}
