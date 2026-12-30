using System;
using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    public sealed class VehicleGroundingPresentationPolicyTests
    {
        [Test]
        public void WheelSteerReachesFullLockAtLowSpeedAndEasesOffAtHighSpeed()
        {
            var lowSpeed = VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(1f, 32f, 2f, 48f, .45f);
            var highSpeed = VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(1f, 32f, 48f, 48f, .45f);
            var left = VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(-1f, 32f, 2f, 48f, .45f);

            Assert.That(lowSpeed, Is.GreaterThan(30f));
            Assert.That(highSpeed, Is.EqualTo(32f * .45f).Within(.001f));
            Assert.That(left, Is.EqualTo(-lowSpeed).Within(.001f));
        }

        [Test]
        public void WheelSteerClampsInputBeyondFullLock()
        {
            var angle = VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(3f, 32f, 0f, 48f, .45f);
            Assert.That(angle, Is.EqualTo(32f).Within(.001f));
        }

        [Test]
        public void WheelSpinMatchesRollingArcAndReversesWithTravel()
        {
            // One full revolution per circumference travelled.
            var circumference = 2f * Mathf.PI * .36f;
            var forward = VehicleGroundingPresentationPolicy.WheelSpinDeltaDegrees(circumference, .36f, 1f);
            var reverse = VehicleGroundingPresentationPolicy.WheelSpinDeltaDegrees(-circumference, .36f, 1f);

            Assert.That(forward, Is.EqualTo(360f).Within(.01f));
            Assert.That(reverse, Is.EqualTo(-360f).Within(.01f));
        }

        [Test]
        public void BodyRollsOutwardInTurnAndClamps()
        {
            var turningRight = VehicleGroundingPresentationPolicy.BodyRollDegrees(10f, .22f, 4.5f, true);
            var turningLeft = VehicleGroundingPresentationPolicy.BodyRollDegrees(-10f, .22f, 4.5f, true);
            var extreme = VehicleGroundingPresentationPolicy.BodyRollDegrees(100f, .22f, 4.5f, true);

            Assert.That(turningRight, Is.GreaterThan(0f));
            Assert.That(turningLeft, Is.EqualTo(-turningRight).Within(.001f));
            Assert.That(extreme, Is.EqualTo(4.5f).Within(.001f));
        }

        [Test]
        public void BodySquatsUnderAccelerationAndDivesUnderBraking()
        {
            var accelerating = VehicleGroundingPresentationPolicy.BodyPitchDegrees(12f, .16f, 3f, true);
            var braking = VehicleGroundingPresentationPolicy.BodyPitchDegrees(-12f, .16f, 3f, true);

            Assert.That(accelerating, Is.LessThan(0f), "Acceleration must squat the rear (nose up).");
            Assert.That(braking, Is.GreaterThan(0f), "Braking must dive the nose down.");
            Assert.That(braking, Is.EqualTo(-accelerating).Within(.001f));
        }

        [Test]
        public void AirborneBodyRelaxesToNeutral()
        {
            Assert.That(VehicleGroundingPresentationPolicy.BodyRollDegrees(20f, .22f, 4.5f, false), Is.EqualTo(0f));
            Assert.That(VehicleGroundingPresentationPolicy.BodyPitchDegrees(20f, .16f, 3f, false), Is.EqualTo(0f));
            Assert.That(VehicleGroundingPresentationPolicy.BodyHeaveMeters(20f, 20f, .0015f, .05f, false), Is.EqualTo(0f));
        }

        [Test]
        public void HeaveCompressesDownwardAndClamps()
        {
            var loaded = VehicleGroundingPresentationPolicy.BodyHeaveMeters(10f, 10f, .0015f, .05f, true);
            var extreme = VehicleGroundingPresentationPolicy.BodyHeaveMeters(100f, 100f, .0015f, .05f, true);

            Assert.That(loaded, Is.EqualTo(-.03f).Within(.0001f));
            Assert.That(extreme, Is.EqualTo(-.05f).Within(.0001f));
        }

        [Test]
        public void SmoothingIsFrameRateIndependentAndNeverOvershoots()
        {
            var oneStep = VehicleGroundingPresentationPolicy.Smooth(0f, 10f, 8f, .1f);
            var twoSteps = VehicleGroundingPresentationPolicy.Smooth(
                VehicleGroundingPresentationPolicy.Smooth(0f, 10f, 8f, .05f), 10f, 8f, .05f);

            Assert.That(twoSteps, Is.EqualTo(oneStep).Within(.001f));
            Assert.That(oneStep, Is.GreaterThan(0f).And.LessThan(10f));
            Assert.That(VehicleGroundingPresentationPolicy.Smooth(5f, 10f, 8f, 0f), Is.EqualTo(5f));
        }

        [Test]
        public void PolicyRejectsInvalidTuning()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(1f, -1f, 0f, 48f, .45f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.WheelSteerAngleDegrees(1f, 32f, 0f, 0f, .45f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.WheelSpinDeltaDegrees(10f, 0f, .1f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.BodyRollDegrees(1f, -.1f, 4.5f, true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                VehicleGroundingPresentationPolicy.Smooth(0f, 1f, -1f, .1f));
        }

        [Test]
        public void DefaultConfigGroundingTuningIsValidAndRejectsBrokenValues()
        {
            var config = ScriptableObject.CreateInstance<ArcadeCarConfig>();
            try
            {
                Assert.That(config.IsValid(out var error), Is.True, error);

                config.wheelRadiusMeters = 0f;
                Assert.That(config.IsValid(out _), Is.False);

                config.wheelRadiusMeters = .36f;
                config.groundingPresentationSmoothingPerSecond = 0f;
                Assert.That(config.IsValid(out _), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }
    }
}
