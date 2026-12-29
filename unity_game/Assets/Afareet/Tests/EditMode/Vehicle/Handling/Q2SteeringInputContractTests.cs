using System;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>
    /// Q2-HANDLING-001 contract: NFS doc section 3 steering/input —
    /// speed-sensitive steering, input curve, fast return-to-centre,
    /// no dead frame, tilt/touch/gamepad sensitivity.
    /// </summary>
    public sealed class Q2SteeringInputContractTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void Sensitivity_ClampsToSliderRangeAndDefaultsOnCorruptValue()
        {
            var sensitivity = new DriveInputSensitivity(0.1f, 3f, float.NaN, 1.2f);
            Assert.That(sensitivity.Touch, Is.EqualTo(DriveInputSensitivity.MinSensitivity));
            Assert.That(sensitivity.Tilt, Is.EqualTo(DriveInputSensitivity.MaxSensitivity));
            Assert.That(sensitivity.Gamepad, Is.EqualTo(1f));
            Assert.That(sensitivity.Keyboard, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(
                DriveInputSensitivity.Default.For(DriveInputDevice.TiltSteer), Is.EqualTo(1f));
        }

        [Test]
        public void TouchSensitivity_ScalesAttackNotMagnitudeOrRelease()
        {
            var slow = DriveInputCurvePolicy.TouchSteer(0f, 1f, Dt, 0.5f);
            var fast = DriveInputCurvePolicy.TouchSteer(0f, 1f, Dt, 1.5f);
            Assert.That(fast, Is.GreaterThan(slow));
            Assert.That(slow, Is.GreaterThan(0f)); // responds on frame one

            var steer = 0f;
            for (var i = 0; i < 120; i++)
                steer = DriveInputCurvePolicy.TouchSteer(steer, 1f, Dt, 1.5f);
            Assert.That(steer, Is.EqualTo(DriveInputCurvePolicy.TouchSteerMagnitude).Within(0.0001f));

            // Release to centre is faster than attack at default sensitivity.
            var released = DriveInputCurvePolicy.TouchSteer(steer, 0f, Dt);
            Assert.That(steer - released, Is.GreaterThan(
                DriveInputCurvePolicy.TouchSteer(0f, 1f, Dt)));
        }

        [Test]
        public void Tilt_ReturnToCentreIsFasterThanWindOn()
        {
            var wound = DriveInputCurvePolicy.TiltSteer(0f, 24f, 0f, Dt);
            var centred = DriveInputCurvePolicy.TiltSteer(0.9f, 0f, 0f, Dt);
            Assert.That(wound, Is.GreaterThan(0f)); // no dead frame
            Assert.That(0.9f - centred, Is.GreaterThan(wound));

            // Higher sensitivity needs less roll for the same steer.
            var low = DriveInputCurvePolicy.TiltSteer(0f, 12f, 0f, 1f, 0.5f);
            var high = DriveInputCurvePolicy.TiltSteer(0f, 12f, 0f, 1f, 1.5f);
            Assert.That(high, Is.GreaterThan(low));
        }

        [Test]
        public void GamepadSensitivity_CalmsOrSharpensWithinFullLock()
        {
            var calm = DriveInputCurvePolicy.GamepadSteer(0.6f, 0.5f);
            var sharp = DriveInputCurvePolicy.GamepadSteer(0.6f, 1.5f);
            Assert.That(sharp, Is.GreaterThan(calm));
            Assert.That(DriveInputCurvePolicy.GamepadSteer(1f, 1.5f), Is.EqualTo(1f));
            Assert.That(DriveInputCurvePolicy.GamepadSteer(0.05f, 1.5f), Is.EqualTo(0f));
        }

        [Test]
        public void SpeedSensitiveSteer_CalmsEveryDeviceAtTopSpeedOnly()
        {
            foreach (DriveInputDevice device in Enum.GetValues(typeof(DriveInputDevice)))
            {
                Assert.That(
                    DriveInputCurvePolicy.ApplySpeedSensitiveSteer(device, 0.9f, 0f),
                    Is.EqualTo(0.9f).Within(0.0001f), device.ToString());
                var top = DriveInputCurvePolicy.ApplySpeedSensitiveSteer(device, 0.9f, 1f);
                Assert.That(top, Is.LessThan(0.9f).And.GreaterThan(0.5f), device.ToString());
                var left = DriveInputCurvePolicy.ApplySpeedSensitiveSteer(device, -0.9f, 1f);
                Assert.That(left, Is.EqualTo(-top).Within(0.0001f), device.ToString());
            }
        }

        [Test]
        public void NonFiniteInput_FailsSafeToCentreNeverFullLock()
        {
            Assert.That(DriveInputCurvePolicy.GamepadSteer(float.NaN), Is.EqualTo(0f));
            Assert.That(DriveInputCurvePolicy.GamepadTrigger(float.NaN), Is.EqualTo(0f));
            Assert.That(DriveInputCurvePolicy.TouchSteer(0f, float.NaN, Dt), Is.EqualTo(0f));
            Assert.That(DriveInputCurvePolicy.KeyboardSteer(0f, float.PositiveInfinity, Dt),
                Is.EqualTo(0f));
            Assert.That(
                DriveInputCurvePolicy.ApplySpeedSensitiveSteer(
                    DriveInputDevice.Gamepad, float.NaN, 1f),
                Is.EqualTo(0f));
            Assert.That(MobileDriveInputPolicy.ResolveTouchSteer(float.NaN), Is.EqualTo(0f));
            Assert.That(
                MobileDriveInputPolicy.ResolveSteeringWheelInput(float.NaN), Is.EqualTo(0f));
        }

        [Test]
        public void MobileTilt_ExpoSoftensCentreAndReleaseCentresFast()
        {
            var halfRoll = MobileDriveInputPolicy.ResolveSteeringWheelInput(
                (MobileDriveInputPolicy.SteeringWheelDeadZoneDegrees +
                 MobileDriveInputPolicy.SteeringWheelFullLockDegrees) * 0.5f);
            Assert.That(halfRoll, Is.GreaterThan(0f));
            Assert.That(halfRoll, Is.LessThan(MobileDriveInputPolicy.TouchSteerMagnitude * 0.5f));
            Assert.That(
                MobileDriveInputPolicy.ResolveSteeringWheelInput(90f),
                Is.EqualTo(MobileDriveInputPolicy.TouchSteerMagnitude).Within(0.0001f));

            var wound = MobileDriveInputPolicy.SmoothTiltSteer(0f, 0.9f, Dt);
            var centred = MobileDriveInputPolicy.SmoothTiltSteer(0.9f, 0f, Dt);
            Assert.That(wound, Is.GreaterThan(0f));
            Assert.That(0.9f - centred, Is.GreaterThan(wound));

            // Sensitivity: less roll needed at 1.5, capped touch at 1.5.
            Assert.That(
                MobileDriveInputPolicy.ResolveSteeringWheelInput(12f, 1.5f),
                Is.GreaterThan(MobileDriveInputPolicy.ResolveSteeringWheelInput(12f, 0.5f)));
            Assert.That(
                MobileDriveInputPolicy.ResolveTouchSteer(1f, 1.5f), Is.LessThanOrEqualTo(1f));
            Assert.That(
                MobileDriveInputPolicy.ResolveTouchSteer(1f, 0.5f),
                Is.LessThan(MobileDriveInputPolicy.ResolveTouchSteer(1f)));
        }
    }
}
