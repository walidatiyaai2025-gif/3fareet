using System;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class CarClassAndWeightTransferTests
    {
        [Test]
        public void EveryClassPreset_IsValid()
        {
            foreach (CarClass carClass in Enum.GetValues(typeof(CarClass)))
            {
                var profile = CarClassTuningProfile.ForClass(carClass);
                Assert.That(profile.Class, Is.EqualTo(carClass));
                Assert.That(profile.DriftGripPerSecond, Is.LessThan(profile.GripPerSecond));
                Assert.That(profile.NitroTopSpeedMultiplier, Is.GreaterThan(1f));
            }
        }

        [Test]
        public void ClassCharacter_RelationshipsHold()
        {
            var street = CarClassTuningProfile.ForClass(CarClass.Street);
            var sport = CarClassTuningProfile.ForClass(CarClass.Sport);
            var super = CarClassTuningProfile.ForClass(CarClass.Super);
            var muscle = CarClassTuningProfile.ForClass(CarClass.Muscle);
            var drift = CarClassTuningProfile.ForClass(CarClass.DriftTuned);

            Assert.That(super.MaxSpeedMetersPerSecond, Is.GreaterThan(street.MaxSpeedMetersPerSecond));
            Assert.That(super.GripPerSecond, Is.GreaterThan(street.GripPerSecond));
            Assert.That(muscle.MassKilograms, Is.GreaterThan(sport.MassKilograms));
            Assert.That(
                muscle.BrakeDecelerationMetersPerSecondSquared,
                Is.LessThan(sport.BrakeDecelerationMetersPerSecondSquared));
            Assert.That(
                drift.DriftTargetSlipAngleDegrees,
                Is.GreaterThan(street.DriftTargetSlipAngleDegrees));
            Assert.That(drift.CounterSteerAuthority, Is.GreaterThan(street.CounterSteerAuthority));
            Assert.That(drift.DriftGripPerSecond, Is.LessThan(street.DriftGripPerSecond));
        }

        [Test]
        public void YawAuthority_FallsWithSpeed()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Sport);
            Assert.That(
                profile.YawRateDegreesPerSecond(1f),
                Is.LessThan(profile.YawRateDegreesPerSecond(0f)));
            Assert.That(
                profile.YawRateDegreesPerSecond(0.5f),
                Is.InRange(
                    profile.YawRateDegreesPerSecond(1f),
                    profile.YawRateDegreesPerSecond(0f)));
        }

        [Test]
        public void NormalizedStats_NeutralIsPreset_HighStatsAreFaster()
        {
            var preset = CarClassTuningProfile.ForClass(CarClass.Street);
            var neutral = CarClassTuningProfile.FromNormalizedStats(
                CarClass.Street, 0.5f, 0.5f, 0.5f, 0.5f);
            Assert.That(
                neutral.MaxSpeedMetersPerSecond,
                Is.EqualTo(preset.MaxSpeedMetersPerSecond).Within(0.01f));

            var maxed = CarClassTuningProfile.FromNormalizedStats(
                CarClass.Street, 1f, 1f, 1f, 1f);
            Assert.That(maxed.MaxSpeedMetersPerSecond, Is.GreaterThan(preset.MaxSpeedMetersPerSecond));
            Assert.That(maxed.DriftGripPerSecond, Is.LessThan(preset.DriftGripPerSecond));
            Assert.That(maxed.DriftGripPerSecond, Is.LessThan(maxed.GripPerSecond));
        }

        [Test]
        public void Braking_LoadsFrontAxle_AccelerationLoadsRear()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var braking = WeightTransferPolicy.ComputeLoads(profile, -20f, 0f);
            var accelerating = WeightTransferPolicy.ComputeLoads(profile, 15f, 0f);

            Assert.That(braking.FrontAxleShare, Is.GreaterThan(profile.StaticFrontLoadShare));
            Assert.That(accelerating.FrontAxleShare, Is.LessThan(profile.StaticFrontLoadShare));
            Assert.That(braking.PitchDegrees, Is.GreaterThan(0f)); // nose dive
            Assert.That(accelerating.PitchDegrees, Is.LessThan(0f)); // squat
            Assert.That(
                braking.FrontAxleShare + braking.RearAxleShare, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void Cornering_LoadsOutsideTyres_AndCornersSumToOne()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Sport);
            // Lateral acceleration toward the right = cornering right,
            // load piles onto the left (outside) tyres.
            var loads = WeightTransferPolicy.ComputeLoads(profile, 0f, 12f);
            Assert.That(loads.LeftShare, Is.GreaterThan(0.5f));
            Assert.That(loads.RollDegrees, Is.GreaterThan(0f));

            var cornerSum = loads.CornerShare(true, true) + loads.CornerShare(true, false)
                            + loads.CornerShare(false, true) + loads.CornerShare(false, false);
            Assert.That(cornerSum, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void ExtremeAcceleration_NeverFullyUnloadsAnAxle()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Muscle);
            var loads = WeightTransferPolicy.ComputeLoads(profile, -80f, 80f);
            Assert.That(loads.FrontAxleShare, Is.LessThanOrEqualTo(WeightTransferPolicy.MaxAxleShare));
            Assert.That(loads.RearAxleShare, Is.GreaterThanOrEqualTo(WeightTransferPolicy.MinAxleShare));
            Assert.That(Math.Abs(loads.PitchDegrees), Is.LessThanOrEqualTo(WeightTransferPolicy.MaxPitchDegrees));
            Assert.That(Math.Abs(loads.RollDegrees), Is.LessThanOrEqualTo(WeightTransferPolicy.MaxRollDegrees));
        }

        [Test]
        public void LoadSensitivity_IsSubLinear()
        {
            // +40% load must give more grip, but less than +40%.
            var scale = WeightTransferPolicy.AxleGripScale(0.7f, 0.5f);
            Assert.That(scale, Is.GreaterThan(1f));
            Assert.That(scale, Is.LessThan(1.4f));
            Assert.That(WeightTransferPolicy.AxleGripScale(0.5f, 0.5f), Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void TrailBraking_SharpensSteeringBite()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var braking = WeightTransferPolicy.ComputeLoads(profile, -18f, 0f);
            var accelerating = WeightTransferPolicy.ComputeLoads(profile, 18f, 0f);
            Assert.That(
                WeightTransferPolicy.SteeringBiteScale(profile, braking),
                Is.GreaterThan(WeightTransferPolicy.SteeringBiteScale(profile, accelerating)));
        }
    }
}
