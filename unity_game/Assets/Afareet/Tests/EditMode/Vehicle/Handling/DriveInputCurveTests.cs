using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class DriveInputCurveTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void TouchSteer_SlewsToCappedMagnitude()
        {
            var steer = DriveInputCurvePolicy.TouchSteer(0f, 1f, Dt);
            Assert.That(steer, Is.GreaterThan(0f));
            Assert.That(steer, Is.LessThan(0.5f)); // not full lock in one step

            for (var i = 0; i < 60; i++)
                steer = DriveInputCurvePolicy.TouchSteer(steer, 1f, Dt);
            Assert.That(steer, Is.EqualTo(DriveInputCurvePolicy.TouchSteerMagnitude).Within(0.0001f));

            // Release returns to centre.
            for (var i = 0; i < 60; i++)
                steer = DriveInputCurvePolicy.TouchSteer(steer, 0f, Dt);
            Assert.That(steer, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void TiltSteer_DeadZoneCalibrationAndFullLock()
        {
            // Inside dead zone: no steering.
            var steer = DriveInputCurvePolicy.TiltSteer(0f, 2f, 0f, Dt);
            Assert.That(steer, Is.EqualTo(0f).Within(0.0001f));

            // Calibration offset cancels a held-at-angle device.
            steer = DriveInputCurvePolicy.TiltSteer(0f, 12f, 12f, Dt);
            Assert.That(steer, Is.EqualTo(0f).Within(0.0001f));

            // Full lock roll converges near +1; opposite roll near -1.
            steer = 0f;
            for (var i = 0; i < 120; i++)
                steer = DriveInputCurvePolicy.TiltSteer(
                    steer, DriveInputCurvePolicy.TiltFullLockDegrees, 0f, Dt);
            Assert.That(steer, Is.GreaterThan(0.9f));

            steer = 0f;
            for (var i = 0; i < 120; i++)
                steer = DriveInputCurvePolicy.TiltSteer(
                    steer, -DriveInputCurvePolicy.TiltFullLockDegrees, 0f, Dt);
            Assert.That(steer, Is.LessThan(-0.9f));
        }

        [Test]
        public void GamepadSteer_DeadZoneAndExpo()
        {
            Assert.That(DriveInputCurvePolicy.GamepadSteer(0.05f), Is.EqualTo(0f));
            Assert.That(DriveInputCurvePolicy.GamepadSteer(1f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(DriveInputCurvePolicy.GamepadSteer(-1f), Is.EqualTo(-1f).Within(0.0001f));
            // Expo softens the centre for fine corrections.
            var mid = DriveInputCurvePolicy.GamepadSteer(0.5f);
            Assert.That(mid, Is.GreaterThan(0f));
            Assert.That(mid, Is.LessThan(0.5f));
        }

        [Test]
        public void GamepadTrigger_DeadZoneAndRange()
        {
            Assert.That(DriveInputCurvePolicy.GamepadTrigger(0.02f), Is.EqualTo(0f));
            Assert.That(DriveInputCurvePolicy.GamepadTrigger(1f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(DriveInputCurvePolicy.GamepadTrigger(0.5f), Is.InRange(0f, 0.5f));
        }

        [Test]
        public void SpeedSensitiveScale_CalmsAnalogueDevicesOnly()
        {
            Assert.That(
                DriveInputCurvePolicy.SpeedSensitiveSteerScale(DriveInputDevice.Gamepad, 1f),
                Is.LessThan(DriveInputCurvePolicy.SpeedSensitiveSteerScale(DriveInputDevice.Gamepad, 0f)));
            Assert.That(
                DriveInputCurvePolicy.SpeedSensitiveSteerScale(DriveInputDevice.TouchButtons, 1f),
                Is.EqualTo(1f));
        }

        [Test]
        public void BrakeReverse_BrakesMovingCar_ReversesStoppedCar()
        {
            DriveInputCurvePolicy.ResolveBrakeReverse(true, 12f, out var throttle, out var brake);
            Assert.That(brake, Is.EqualTo(1f));
            Assert.That(throttle, Is.EqualTo(0f));

            DriveInputCurvePolicy.ResolveBrakeReverse(true, 0f, out throttle, out brake);
            Assert.That(brake, Is.EqualTo(0f));
            Assert.That(throttle, Is.LessThan(0f));

            DriveInputCurvePolicy.ResolveBrakeReverse(false, 0f, out throttle, out brake);
            Assert.That(throttle, Is.EqualTo(0f));
            Assert.That(brake, Is.EqualTo(0f));
        }

        [Test]
        public void LaunchThrottle_SoftensOnlyTheInitialMoment()
        {
            Assert.That(DriveInputCurvePolicy.LaunchThrottleScale(0f, 0f), Is.LessThan(1f));
            Assert.That(DriveInputCurvePolicy.LaunchThrottleScale(1f, 0f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(DriveInputCurvePolicy.LaunchThrottleScale(0f, 20f), Is.EqualTo(1f));
        }

        [Test]
        public void KeyboardSteer_SlewsBothWays()
        {
            var steer = 0f;
            for (var i = 0; i < 60; i++)
                steer = DriveInputCurvePolicy.KeyboardSteer(steer, -1f, Dt);
            Assert.That(steer, Is.EqualTo(-1f).Within(0.0001f));
        }
    }
}
