using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class DriftAndHandbrakeTests
    {
        private const float Dt = 1f / 60f;

        private static DriftStepResult StepDrift(
            DriftState state,
            float speed,
            float slipDegrees,
            float steer,
            float throttle,
            bool handbrake)
        {
            return DriftModelPolicy.Step(
                state,
                CarClassTuningProfile.ForClass(CarClass.Street),
                speed,
                slipDegrees,
                steer,
                throttle,
                handbrake,
                1f,
                0.35f,
                Dt);
        }

        [Test]
        public void HandbrakeFlickAtSpeed_EntersAndSustainsDrift()
        {
            var state = DriftState.Neutral();
            DriftStepResult result = default;
            // Nose left of travel (slip -20), steering left, handbrake pulled.
            for (var i = 0; i < 40; i++)
            {
                result = StepDrift(state, 25f, -20f, -0.8f, 1f, i < 10);
                state = result.State;
            }

            Assert.That(result.IsDrifting, Is.True);
            Assert.That(state.Blend, Is.GreaterThan(0.8f));
            Assert.That(state.Score, Is.GreaterThan(0f));
            Assert.That(result.ScoreRatePerSecond, Is.GreaterThan(0f));
            // Drift grip is far below normal grip while sliding.
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            Assert.That(result.GripPerSecond, Is.LessThan(profile.GripPerSecond * 0.6f));
            Assert.That(result.SpeedScrubMetersPerSecondSquared, Is.GreaterThan(0f));
        }

        [Test]
        public void NoDriftEntry_AtParkingSpeedOrWithoutSteering()
        {
            var slow = StepDrift(DriftState.Neutral(), 5f, -25f, -1f, 1f, true);
            Assert.That(slow.IsDrifting, Is.False);

            var straight = StepDrift(DriftState.Neutral(), 25f, -25f, 0f, 1f, true);
            Assert.That(straight.IsDrifting, Is.False);
        }

        [Test]
        public void CounterSteer_HoldsSlide_SteeringWithSlideClosesIt()
        {
            var state = new DriftState
            {
                Phase = DriftPhase.Sustain,
                Blend = 1f,
                Direction = -1f, // nose left of travel
                SecondsInDrift = 1f
            };
            // Counter-steer right (+1) against a leftward slide.
            var counter = StepDrift(state, 25f, -30f, 1f, 1f, false);
            // Steering further left (-1), with the slide.
            var withSlide = StepDrift(state, 25f, -30f, -1f, 1f, false);

            // Counter-steer keeps yawing the nose left (negative) to hold
            // the angle; steering with the slide yaws it back (positive).
            Assert.That(counter.YawRateDegreesPerSecond, Is.LessThan(0f));
            Assert.That(withSlide.YawRateDegreesPerSecond, Is.GreaterThan(0f));
        }

        [Test]
        public void SpinGuard_ReverseYawsPastCap()
        {
            var state = new DriftState
            {
                Phase = DriftPhase.Sustain,
                Blend = 1f,
                Direction = -1f,
                SecondsInDrift = 1f
            };
            var result = StepDrift(state, 25f, -70f, 0f, 1f, false);
            // Way past the guard with no lock wound on: yaw pushes the
            // nose back toward the direction of travel.
            Assert.That(result.YawRateDegreesPerSecond, Is.GreaterThan(0f));
        }

        [Test]
        public void Straightening_ExitsDrift_AndLongCleanDriftEarnsBoost()
        {
            var state = new DriftState
            {
                Phase = DriftPhase.Sustain,
                Blend = 1f,
                Direction = -1f,
                SecondsInDrift = 2f,
                Score = 500f
            };
            var result = StepDrift(state, 22f, -2f, 0f, 0.6f, false);
            Assert.That(result.JustExited, Is.True);
            Assert.That(result.ExitBoostEligible, Is.True);
            Assert.That(result.State.Phase, Is.EqualTo(DriftPhase.Exit));
        }

        [Test]
        public void ShortDrift_ExitsWithoutBoost()
        {
            var state = new DriftState
            {
                Phase = DriftPhase.Sustain,
                Blend = 1f,
                Direction = 1f,
                SecondsInDrift = 0.3f,
                Score = 20f
            };
            var result = StepDrift(state, 22f, 2f, 0f, 0.6f, false);
            Assert.That(result.JustExited, Is.True);
            Assert.That(result.ExitBoostEligible, Is.False);
        }

        [Test]
        public void SlipAngle_SignConvention()
        {
            // Velocity sliding toward car's right => nose points left of
            // travel => negative slip angle.
            Assert.That(DriftModelPolicy.SlipAngleDegrees(5f, 20f), Is.LessThan(0f));
            Assert.That(DriftModelPolicy.SlipAngleDegrees(-5f, 20f), Is.GreaterThan(0f));
            Assert.That(DriftModelPolicy.SlipAngleDegrees(0f, 20f), Is.EqualTo(0f).Within(0.01f));
            Assert.That(DriftModelPolicy.SlipAngleDegrees(0.1f, 0.1f), Is.EqualTo(0f));
        }

        [Test]
        public void Handbrake_EngagementRampsNotSnaps()
        {
            var engagement = HandbrakePolicy.AdvanceEngagement(0f, true, Dt);
            Assert.That(engagement, Is.GreaterThan(0f));
            Assert.That(engagement, Is.LessThan(0.25f));

            for (var i = 0; i < 30; i++)
                engagement = HandbrakePolicy.AdvanceEngagement(engagement, true, Dt);
            Assert.That(engagement, Is.EqualTo(1f).Within(0.0001f));

            var released = HandbrakePolicy.AdvanceEngagement(engagement, false, Dt);
            Assert.That(released, Is.LessThan(1f));
        }

        [Test]
        public void Handbrake_LocksRearAndKicksYawWithSteering()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var result = HandbrakePolicy.Step(profile, 1f, 20f, 1f, 1f);
            Assert.That(result.RearLocked, Is.True);
            Assert.That(result.RearGripScale, Is.EqualTo(profile.HandbrakeRearGripScale).Within(0.0001f));
            Assert.That(result.YawKickDegreesPerSecond, Is.GreaterThan(0f));
            Assert.That(result.DecelerationMetersPerSecondSquared, Is.GreaterThan(0f));

            var left = HandbrakePolicy.Step(profile, 1f, 20f, -1f, 1f);
            Assert.That(left.YawKickDegreesPerSecond, Is.LessThan(0f));
        }

        [Test]
        public void Handbrake_AtParkingSpeed_IsJustAHold()
        {
            var profile = CarClassTuningProfile.ForClass(CarClass.Street);
            var result = HandbrakePolicy.Step(profile, 1f, 1f, 1f, 1f);
            Assert.That(result.YawKickDegreesPerSecond, Is.EqualTo(0f));
            Assert.That(result.RearLocked, Is.False);
        }
    }
}
