using System;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>
    /// Q2 powertrain/class contract (NFS §3): Hyper class, RPM/gear/
    /// shift model, launch/burnout, brake-reverse + ABS + braking
    /// distances, data-driven taper/reverse, NaN safety, and the
    /// grip-curve/combined-slip + nitro-signal integration hooks.
    /// Code contract only — gate PASS still needs owner-judged
    /// real-device video.
    /// </summary>
    public sealed class Q2PowertrainContractTests
    {
        private const float Dt = 1f / 60f;

        private static ConditionedDriveInput Input(
            float steer = 0f, float throttle = 0f, float brake = 0f,
            bool handbrake = false, bool nitro = false)
        {
            return new ConditionedDriveInput(steer, throttle, brake, handbrake, nitro);
        }

        private static HandlingStepResult Step(
            HandlingState state, float forwardSpeed, ConditionedDriveInput input,
            CarClass carClass = CarClass.Street,
            HandlingSurface surface = HandlingSurface.Asphalt,
            float lateralSpeed = 0f,
            HandlingExternalSignals? signals = null)
        {
            return HandlingStepPolicy.Step(
                state,
                CarClassTuningProfile.ForClass(carClass),
                new HandlingVehicleState(forwardSpeed, lateralSpeed, 0f, true, surface),
                input,
                signals ?? HandlingExternalSignals.None,
                Dt);
        }

        [Test]
        public void Hyper_AppendedWithoutRenumbering_AndTopsTheTable()
        {
            Assert.That((int)CarClass.Muscle, Is.EqualTo(3));
            Assert.That((int)CarClass.DriftTuned, Is.EqualTo(4));
            Assert.That((int)CarClass.Hyper, Is.EqualTo(5));

            var hyper = CarClassTuningProfile.ForClass(CarClass.Hyper);
            var super = CarClassTuningProfile.ForClass(CarClass.Super);
            Assert.That(hyper.MaxSpeedMetersPerSecond,
                Is.GreaterThan(super.MaxSpeedMetersPerSecond));
            Assert.That(hyper.AccelerationMetersPerSecondSquared,
                Is.GreaterThan(super.AccelerationMetersPerSecondSquared));
            Assert.That(hyper.BrakeDecelerationMetersPerSecondSquared,
                Is.GreaterThan(super.BrakeDecelerationMetersPerSecondSquared));
            Assert.That(hyper.GripPerSecond, Is.GreaterThan(super.GripPerSecond));
            Assert.That(hyper.Powertrain.GearCount,
                Is.GreaterThan(super.Powertrain.GearCount));
            Assert.That(hyper.Powertrain.ShiftDurationSeconds,
                Is.LessThan(super.Powertrain.ShiftDurationSeconds));
            Assert.That(hyper.DriftGripPerSecond, Is.LessThan(hyper.GripPerSecond));
        }

        [Test]
        public void EveryClass_GearLadderMonotonic_AndBrakingDistanceOrdered()
        {
            foreach (CarClass carClass in Enum.GetValues(typeof(CarClass)))
            {
                var profile = CarClassTuningProfile.ForClass(carClass);
                var previous = 0f;
                for (var gear = 1; gear <= profile.Powertrain.GearCount; gear++)
                {
                    var top = HandlingStepPolicy.GearTopSpeedRatio(profile, gear);
                    Assert.That(top, Is.GreaterThan(previous), carClass.ToString());
                    previous = top;
                }
                Assert.That(previous, Is.EqualTo(1f).Within(0.0001f));
            }

            // Same speed: Hyper stops shortest, Muscle longest.
            var hyper = HandlingStepPolicy.BrakingDistanceMeters(
                CarClassTuningProfile.ForClass(CarClass.Hyper), 40f);
            var street = HandlingStepPolicy.BrakingDistanceMeters(
                CarClassTuningProfile.ForClass(CarClass.Street), 40f);
            var muscle = HandlingStepPolicy.BrakingDistanceMeters(
                CarClassTuningProfile.ForClass(CarClass.Muscle), 40f);
            Assert.That(hyper, Is.LessThan(street));
            Assert.That(muscle, Is.GreaterThan(street));
            // Wet surface stretches the distance; formula is v^2/(2a).
            var wet = HandlingStepPolicy.BrakingDistanceMeters(
                CarClassTuningProfile.ForClass(CarClass.Street), 40f, 0.72f);
            Assert.That(wet, Is.EqualTo(street / 0.72f).Within(0.01f));
            Assert.That(HandlingStepPolicy.BrakingDistanceMeters(
                CarClassTuningProfile.ForClass(CarClass.Street), 0f), Is.EqualTo(0f));
        }

        [Test]
        public void RpmAndGear_ProgressWithSpeed_WithShiftCut()
        {
            var state = HandlingState.Fresh();
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var sawShift = false;
            var sawTorqueCut = false;
            var lastGear = 0;
            HandlingStepResult result = default;
            for (var speed = 0f; speed <= 47f; speed += 0.25f)
            {
                // Hold each speed briefly so RPM/shift state settles.
                for (var i = 0; i < 4; i++)
                {
                    result = Step(state, speed, Input(throttle: 1f));
                    state = result.State;
                    sawShift |= result.Powertrain.JustShiftedUp;
                    sawTorqueCut |= result.Powertrain.IsShifting
                                    && result.Powertrain.DriveTorqueScale < 1f;
                }
                Assert.That(result.Powertrain.Gear, Is.GreaterThanOrEqualTo(lastGear));
                Assert.That(result.Powertrain.EngineRpm,
                    Is.InRange(profile.Powertrain.IdleRpm * 0.5f,
                        profile.Powertrain.RedlineRpm));
                lastGear = result.Powertrain.Gear;
            }
            Assert.That(lastGear, Is.EqualTo(profile.Powertrain.GearCount));
            Assert.That(sawShift, Is.True);
            Assert.That(sawTorqueCut, Is.True);
            Assert.That(result.Powertrain.RpmFraction, Is.GreaterThan(0.8f));
        }

        [Test]
        public void SpawnAtSpeed_SnapsGearInsteadOfShiftingUp()
        {
            var result = Step(HandlingState.Fresh(), 40f, Input(throttle: 1f));
            Assert.That(result.Powertrain.Gear, Is.GreaterThan(3));
            Assert.That(result.Powertrain.JustShifted, Is.False);
        }

        [Test]
        public void PlainLaunch_TorqueRampsFromInitialScale()
        {
            var state = HandlingState.Fresh();
            var first = Step(state, 0f, Input(throttle: 1f));
            state = first.State;
            Assert.That(first.Powertrain.LaunchPhase, Is.EqualTo(LaunchPhase.Launching));
            Assert.That(first.Powertrain.DriveTorqueScale, Is.LessThan(1f));

            HandlingStepResult result = first;
            for (var i = 0; i < 90; i++)
            {
                result = Step(state, 2f, Input(throttle: 1f));
                state = result.State;
            }
            Assert.That(result.Powertrain.DriveTorqueScale, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void Burnout_ChargesWithoutReversing_ThenLaunchBoosts()
        {
            var state = HandlingState.Fresh();
            HandlingStepResult result = default;
            for (var i = 0; i < 120; i++)
            {
                result = Step(state, 0f, Input(throttle: 1f, brake: 1f));
                state = result.State;
            }
            Assert.That(result.Powertrain.IsBurningOut, Is.True);
            Assert.That(result.Powertrain.BurnoutCharge01, Is.GreaterThan(0.9f));
            Assert.That(result.Powertrain.Wheelspin01, Is.GreaterThan(0.5f));
            Assert.That(result.Powertrain.ReverseEngaged, Is.False);
            Assert.That(result.LongitudinalAccelerationMetersPerSecondSquared,
                Is.GreaterThanOrEqualTo(0f));
            var street = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(result.Powertrain.EngineRpm,
                Is.GreaterThan(street.Powertrain.LaunchRpm));

            // Release the brake, keep the throttle: boost payout.
            var launch = Step(state, 0f, Input(throttle: 1f));
            Assert.That(launch.Powertrain.LaunchPhase, Is.EqualTo(LaunchPhase.Launching));
            Assert.That(launch.Powertrain.DriveTorqueScale, Is.GreaterThan(1f));
        }

        [Test]
        public void BrakeReverseTransition_BrakesThenReverses_AndBrakesReverse()
        {
            var braking = Step(HandlingState.Fresh(), 25f, Input(brake: 1f));
            Assert.That(braking.Powertrain.ReverseEngaged, Is.False);
            Assert.That(braking.LongitudinalAccelerationMetersPerSecondSquared,
                Is.LessThan(-10f));

            var reversing = Step(HandlingState.Fresh(), 0f, Input(brake: 1f));
            Assert.That(reversing.Powertrain.ReverseEngaged, Is.True);
            Assert.That(reversing.Powertrain.Gear, Is.EqualTo(-1));
            Assert.That(reversing.LongitudinalAccelerationMetersPerSecondSquared,
                Is.LessThan(0f));

            var stoppingReverse = Step(HandlingState.Fresh(), -6f, Input(brake: 1f));
            Assert.That(stoppingReverse.LongitudinalAccelerationMetersPerSecondSquared,
                Is.GreaterThan(0f));
        }

        [Test]
        public void Abs_OnlyOnLowGripSurface()
        {
            var dry = Step(HandlingState.Fresh(), 30f, Input(brake: 1f));
            Assert.That(dry.Powertrain.AbsActive, Is.False);

            var wet = Step(HandlingState.Fresh(), 30f, Input(brake: 1f),
                surface: HandlingSurface.WetAsphalt);
            Assert.That(wet.Powertrain.AbsActive, Is.True);
            Assert.That(wet.Powertrain.AbsPulse01, Is.InRange(0f, 1f));
            Assert.That(wet.Powertrain.EstimatedBrakingDistanceMeters,
                Is.GreaterThan(dry.Powertrain.EstimatedBrakingDistanceMeters));
        }

        [Test]
        public void TaperAndReverse_AreDataDriven_StreetPreservesLegacy()
        {
            var street = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(HandlingStepPolicy.AccelerationTaper(0f),
                Is.EqualTo(1.18f).Within(0.0001f));
            Assert.That(HandlingStepPolicy.AccelerationTaper(1f),
                Is.EqualTo(0.38f).Within(0.0001f));
            Assert.That(street.Powertrain.ReverseAccelerationScale,
                Is.EqualTo(0.45f).Within(0.0001f));

            var muscle = CarClassTuningProfile.ForClass(CarClass.Muscle);
            Assert.That(HandlingStepPolicy.AccelerationTaper(muscle, 0f),
                Is.GreaterThan(HandlingStepPolicy.AccelerationTaper(street, 0f)));
            Assert.That(muscle.Powertrain.ReverseAccelerationScale,
                Is.Not.EqualTo(street.Powertrain.ReverseAccelerationScale));

            // Scaled copies keep their powertrain table.
            var scaled = street.WithGarageScales(1.2f, 1.1f, 1f, 1f, 1f, 1f, 1f, 1f);
            Assert.That(scaled.Powertrain.RedlineRpm,
                Is.EqualTo(street.Powertrain.RedlineRpm));
        }

        [Test]
        public void NaN_FailsSafeEverywhere()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new CarClassTuningProfile(
                    CarClass.Street, float.NaN, 2.65f, 1.55f, 0.52f, 0.55f,
                    48f, 30f, 34f, 14f, 95f, 38f, 6.5f, 9f,
                    8f, 2.2f, 28f, 0.55f, 0.10f,
                    22f, 1.20f, 0.22f, 0.05f, 16f, 0.30f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CarClassTuningProfile.ForClass((CarClass)99));

            var neutral = CarClassTuningProfile.FromNormalizedStats(
                CarClass.Street, float.NaN, float.NaN, float.NaN, float.NaN);
            Assert.That(neutral.MaxSpeedMetersPerSecond,
                Is.EqualTo(CarClassTuningProfile.ForClass(CarClass.Street)
                    .MaxSpeedMetersPerSecond).Within(0.01f));

            var result = HandlingStepPolicy.Step(
                HandlingState.Fresh(),
                CarClassTuningProfile.ForClass(CarClass.Street),
                new HandlingVehicleState(float.NaN, float.NaN, float.NaN, true,
                    (HandlingSurface)99),
                new ConditionedDriveInput(float.NaN, float.NaN, float.NaN, false, false),
                new HandlingExternalSignals(float.NaN, float.NaN),
                float.NaN);
            Assert.That(float.IsNaN(result.LongitudinalAccelerationMetersPerSecondSquared),
                Is.False);
            Assert.That(float.IsNaN(result.YawRateDegreesPerSecond), Is.False);
            Assert.That(float.IsNaN(result.LateralGripPerSecond), Is.False);
            Assert.That(float.IsNaN(result.Powertrain.EngineRpm), Is.False);

            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(HandlingStepPolicy.SlewSteer(profile, float.NaN, float.NaN, Dt),
                Is.EqualTo(0f));
        }

        [Test]
        public void GripCurveAndCombinedSlip_AreWired()
        {
            var straight = Step(HandlingState.Fresh(), 25f, Input(throttle: 0.5f));
            Assert.That(straight.Powertrain.GripCurveScale, Is.EqualTo(1f));
            Assert.That(straight.Powertrain.CombinedSlipScale, Is.EqualTo(1f));

            // Big slip angle without drift initiation: past the tyre
            // peak, decay grip falls toward the residual floor.
            var sliding = Step(HandlingState.Fresh(), 25f, Input(),
                lateralSpeed: 15f);
            Assert.That(sliding.Powertrain.GripCurveScale, Is.LessThan(0.8f));
            Assert.That(sliding.LateralGripPerSecond,
                Is.LessThan(straight.LateralGripPerSecond));

            // Braking while cornering hard exceeds the friction circle.
            var combined = Step(HandlingState.Fresh(), 30f,
                Input(steer: 1f, brake: 1f));
            Assert.That(combined.Powertrain.CombinedSlipScale, Is.LessThan(1f));
            Assert.That(combined.Powertrain.CombinedSlipScale, Is.GreaterThan(0f));
        }

        [Test]
        public void BrakeTapDrift_AndNitroSignals_AreForwarded()
        {
            var state = HandlingState.Fresh();
            state.Drift.PreviousSteer = 0.8f;
            state.Drift.PreviousBrake = 0f;
            var tapped = Step(state, 25f, Input(steer: 0.8f, throttle: 0.5f, brake: 1f));
            Assert.That(tapped.Drift.Initiation, Is.EqualTo(DriftInitiation.BrakeTap));

            var plain = Step(HandlingState.Fresh(), 40f, Input());
            var drafted = Step(HandlingState.Fresh(), 40f, Input(),
                signals: new HandlingExternalSignals(10f, 1f));
            Assert.That(drafted.SlipstreamStrength01, Is.EqualTo(1f));
            Assert.That(drafted.NitroMeterBonusRefillPerSecond, Is.GreaterThan(0f));
            Assert.That(drafted.LongitudinalAccelerationMetersPerSecondSquared,
                Is.GreaterThan(plain.LongitudinalAccelerationMetersPerSecondSquared));
            // Audio/streak forwarding mirrors the nitro sub-result.
            Assert.That(drafted.NitroAudioIntensity,
                Is.EqualTo(drafted.Nitro.AudioIntensity));
            Assert.That(drafted.LightStreakIntensity,
                Is.EqualTo(drafted.Nitro.LightStreakIntensity));
            Assert.That(drafted.NitroAudioPitchScale,
                Is.EqualTo(drafted.Nitro.AudioPitchScale));
        }

        [Test]
        public void FreshState_ResetsPowertrain()
        {
            var fresh = HandlingState.Fresh();
            Assert.That(fresh.Powertrain.Gear, Is.EqualTo(1));
            Assert.That(fresh.Powertrain.Initialised, Is.False);
            Assert.That(fresh.Powertrain.LaunchPhase, Is.EqualTo(LaunchPhase.None));
            Assert.That(fresh.Powertrain.BurnoutCharge01, Is.EqualTo(0f));
        }
    }
}
