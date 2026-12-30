using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class HandlingStepPolicyTests
    {
        private const float Dt = 1f / 60f;

        private static HandlingStepResult Step(
            HandlingState state,
            float forwardSpeed,
            float lateralSpeed,
            ConditionedDriveInput input,
            HandlingSurface surface = HandlingSurface.Asphalt,
            bool grounded = true)
        {
            return HandlingStepPolicy.Step(
                state,
                CarClassTuningProfile.ForClass(CarClass.Street),
                new HandlingVehicleState(forwardSpeed, lateralSpeed, 0f, grounded, surface),
                input,
                Dt);
        }

        private static ConditionedDriveInput Input(
            float steer = 0f,
            float throttle = 0f,
            float brake = 0f,
            bool handbrake = false,
            bool nitro = false)
        {
            return new ConditionedDriveInput(steer, throttle, brake, handbrake, nitro);
        }

        [Test]
        public void FullThrottle_Accelerates_AndTapersTowardTopSpeed()
        {
            var launch = Step(HandlingState.Fresh(), 5f, 0f, Input(throttle: 1f));
            var nearTop = Step(HandlingState.Fresh(), 45f, 0f, Input(throttle: 1f));
            Assert.That(launch.LongitudinalAccelerationMetersPerSecondSquared, Is.GreaterThan(0f));
            Assert.That(
                nearTop.LongitudinalAccelerationMetersPerSecondSquared,
                Is.LessThan(launch.LongitudinalAccelerationMetersPerSecondSquared));
            Assert.That(
                HandlingStepPolicy.AccelerationTaper(0f),
                Is.GreaterThan(HandlingStepPolicy.AccelerationTaper(1f)));
        }

        [Test]
        public void SimulatedLaunch_SpeedBuildsMonotonically()
        {
            var state = HandlingState.Fresh();
            var speed = 0f;
            for (var i = 0; i < 300; i++)
            {
                var result = Step(state, speed, 0f, Input(throttle: 1f));
                state = result.State;
                speed += result.LongitudinalAccelerationMetersPerSecondSquared * Dt;
                Assert.That(speed, Is.GreaterThanOrEqualTo(0f));
            }
            // Five seconds of full throttle in a Street car: well into
            // highway speed but the taper keeps it below the clamp.
            Assert.That(speed, Is.GreaterThan(30f));
        }

        [Test]
        public void Steering_YawsWithDirection_AndNotAtStandstill()
        {
            var right = Step(HandlingState.Fresh(), 20f, 0f, Input(steer: 1f, throttle: 0.5f));
            Assert.That(right.YawRateDegreesPerSecond, Is.GreaterThan(0f));

            var left = Step(HandlingState.Fresh(), 20f, 0f, Input(steer: -1f, throttle: 0.5f));
            Assert.That(left.YawRateDegreesPerSecond, Is.LessThan(0f));

            var reversing = Step(HandlingState.Fresh(), -6f, 0f, Input(steer: 1f));
            Assert.That(reversing.YawRateDegreesPerSecond, Is.LessThan(0f));

            var parked = Step(HandlingState.Fresh(), 0f, 0f, Input(steer: 1f));
            Assert.That(parked.YawRateDegreesPerSecond, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void Braking_DeceleratesHarderThanCoasting()
        {
            var braking = Step(HandlingState.Fresh(), 30f, 0f, Input(brake: 1f));
            var coasting = Step(HandlingState.Fresh(), 30f, 0f, Input());
            Assert.That(braking.LongitudinalAccelerationMetersPerSecondSquared, Is.LessThan(0f));
            Assert.That(
                braking.LongitudinalAccelerationMetersPerSecondSquared,
                Is.LessThan(coasting.LongitudinalAccelerationMetersPerSecondSquared));
        }

        [Test]
        public void ZeroThrottle_CoastsToAStopOnTheFlat()
        {
            // Released pedals = engine braking to a stop, never
            // rolling on forever and never pushed backwards.
            var state = HandlingState.Fresh();
            var speed = 40f;
            for (var i = 0; i < 60 * 20 && speed > 0.45f; i++)
            {
                var result = Step(state, speed, 0f, Input());
                state = result.State;
                speed += result.LongitudinalAccelerationMetersPerSecondSquared * Dt;
                Assert.That(speed, Is.GreaterThanOrEqualTo(0f));
            }
            Assert.That(speed, Is.LessThanOrEqualTo(0.45f));
            var parked = Step(HandlingState.Fresh(), 0f, 0f, Input());
            Assert.That(
                parked.LongitudinalAccelerationMetersPerSecondSquared,
                Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void SandAndWet_ReduceDriveAndGripVersusAsphalt()
        {
            var asphalt = Step(HandlingState.Fresh(), 20f, 0f, Input(throttle: 1f));
            var sand = Step(
                HandlingState.Fresh(), 20f, 0f, Input(throttle: 1f), HandlingSurface.Sand);
            var wet = Step(
                HandlingState.Fresh(), 20f, 0f, Input(throttle: 1f), HandlingSurface.WetAsphalt);

            Assert.That(
                sand.LongitudinalAccelerationMetersPerSecondSquared,
                Is.LessThan(asphalt.LongitudinalAccelerationMetersPerSecondSquared));
            Assert.That(wet.LateralGripPerSecond, Is.LessThan(asphalt.LateralGripPerSecond));
            Assert.That(sand.SprayIntensity, Is.GreaterThan(asphalt.SprayIntensity));
        }

        [Test]
        public void Nitro_RaisesTopSpeedAndFov()
        {
            var state = HandlingState.Fresh();
            HandlingStepResult result = default;
            for (var i = 0; i < 40; i++)
            {
                result = Step(state, 25f, 0f, Input(throttle: 1f, nitro: true));
                state = result.State;
            }
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(result.NitroActive, Is.True);
            Assert.That(
                result.EffectiveTopSpeedMetersPerSecond,
                Is.GreaterThan(profile.MaxSpeedMetersPerSecond));
            Assert.That(result.FovDeltaDegrees, Is.GreaterThan(3f));
            Assert.That(result.ExhaustIntensity, Is.GreaterThan(0.5f));
        }

        [Test]
        public void HandbrakeFlick_ProducesDriftAndLowerGrip()
        {
            var state = HandlingState.Fresh();
            HandlingStepResult result = default;
            // Sliding toward car's right at speed, steering left, handbrake.
            for (var i = 0; i < 40; i++)
            {
                result = Step(
                    state, 25f, 12f,
                    Input(steer: -0.9f, throttle: 1f, handbrake: i < 12));
                state = result.State;
            }
            Assert.That(result.IsDrifting, Is.True);
            var planted = Step(HandlingState.Fresh(), 25f, 0f, Input(throttle: 1f));
            Assert.That(result.LateralGripPerSecond, Is.LessThan(planted.LateralGripPerSecond));
        }

        [Test]
        public void Airborne_NoDriveForceNoGrip()
        {
            var result = Step(
                HandlingState.Fresh(), 25f, 0f,
                Input(throttle: 1f, steer: 0.5f), grounded: false);
            Assert.That(result.LongitudinalAccelerationMetersPerSecondSquared, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(result.LateralGripPerSecond, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void Step_IsDeterministic()
        {
            var a = Step(HandlingState.Fresh(), 22f, 3f, Input(steer: 0.4f, throttle: 0.8f));
            var b = Step(HandlingState.Fresh(), 22f, 3f, Input(steer: 0.4f, throttle: 0.8f));
            Assert.That(
                a.LongitudinalAccelerationMetersPerSecondSquared,
                Is.EqualTo(b.LongitudinalAccelerationMetersPerSecondSquared));
            Assert.That(a.YawRateDegreesPerSecond, Is.EqualTo(b.YawRateDegreesPerSecond));
            Assert.That(a.LateralGripPerSecond, Is.EqualTo(b.LateralGripPerSecond));
        }

        [Test]
        public void SlewSteer_UsesProfileRates()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Sport);
            var steer = HandlingStepPolicy.SlewSteer(profile, 0f, 1f, Dt);
            Assert.That(steer, Is.GreaterThan(0f));
            Assert.That(steer, Is.LessThan(0.5f));
            for (var i = 0; i < 60; i++)
                steer = HandlingStepPolicy.SlewSteer(profile, steer, 1f, Dt);
            Assert.That(steer, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void WeightTransfer_FlowsThroughStep()
        {
            // Second step after hard braking must show front load gain.
            var state = HandlingState.Fresh();
            var first = Step(state, 35f, 0f, Input(brake: 1f));
            var second = Step(first.State, 34f, 0f, Input(brake: 1f));
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(second.Loads.FrontAxleShare, Is.GreaterThan(profile.StaticFrontLoadShare));
            Assert.That(second.Loads.PitchDegrees, Is.GreaterThan(0f));
        }
    }
}
