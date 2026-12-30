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
        DriftTuned = 4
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
            float handbrakeRearGripScale)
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
            Validate();
        }

        public void Validate()
        {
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
                        48f, 24f, 34f, 14f,
                        88f, 34f, 5.2f, 10f,
                        8.6f, 2.2f, 28f, 0.55f, 0.10f,
                        22f, 1.20f, 0.22f, 0.05f,
                        16f, 0.30f);
                case CarClass.Sport:
                    return new CarClassTuningProfile(
                        carClass, 1280f, 2.70f, 1.60f, 0.48f, 0.53f,
                        56f, 30f, 42f, 15f,
                        98f, 38f, 6.0f, 11f,
                        9.6f, 2.4f, 32f, 0.65f, 0.18f,
                        26f, 1.22f, 0.24f, 0.05f,
                        18f, 0.26f);
                case CarClass.Super:
                    return new CarClassTuningProfile(
                        carClass, 1380f, 2.75f, 1.68f, 0.42f, 0.46f,
                        68f, 38f, 52f, 16f,
                        94f, 33f, 6.8f, 12f,
                        10.5f, 3.0f, 30f, 0.60f, 0.35f,
                        32f, 1.25f, 0.28f, 0.045f,
                        20f, 0.32f);
                case CarClass.Muscle:
                    return new CarClassTuningProfile(
                        carClass, 1650f, 2.85f, 1.62f, 0.55f, 0.56f,
                        54f, 33f, 32f, 14f,
                        78f, 30f, 4.6f, 9f,
                        7.4f, 1.8f, 36f, 0.50f, 0.06f,
                        30f, 1.24f, 0.26f, 0.055f,
                        15f, 0.24f);
                case CarClass.DriftTuned:
                    return new CarClassTuningProfile(
                        carClass, 1120f, 2.60f, 1.58f, 0.46f, 0.52f,
                        52f, 29f, 38f, 15f,
                        108f, 44f, 6.4f, 12f,
                        8.5f, 1.6f, 42f, 0.85f, 0.12f,
                        24f, 1.20f, 0.20f, 0.07f,
                        19f, 0.18f);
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
                b.HandbrakeRearGripScale);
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
                HandbrakeRearGripScale);
        }

        private static float ValidScale(float scale) =>
            float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f
                ? 1f
                : Math.Max(0.5f, Math.Min(1.5f, scale));

        private static float StatScale(float stat)
        {
            return 0.8f + (0.4f * HandlingMath.Clamp01(stat));
        }
    }
}
