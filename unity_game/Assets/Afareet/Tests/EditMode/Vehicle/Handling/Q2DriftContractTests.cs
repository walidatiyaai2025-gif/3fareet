using System;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>
    /// Q2-HANDLING-001 contract: dedicated drift initiation (handbrake /
    /// brake tap / sharp-steer flick), controllable slip + counter-steer
    /// recovery, score chain, sweet-spot scrub, handbrake envelope, and
    /// airborne control / landing compression. Policy-level only; Q2 gate
    /// PASS still requires owner-judged real-device video.
    /// </summary>
    public sealed class Q2DriftContractTests
    {
        private const float Dt = 1f / 60f;

        private static CarClassTuningProfile Street =>
            CarClassTuningProfile.ForClass(CarClass.Street);

        private static DriftStepResult Step(
            DriftState state, float speed, float slip, float steer,
            float throttle, bool handbrake, float brake = 0f)
        {
            return DriftModelPolicy.Step(
                state, Street, speed, slip, steer, throttle, handbrake,
                brake, 1f, 0.35f, Dt);
        }

        private static DriftState Sustaining(float direction, float score = 0f)
        {
            return new DriftState
            {
                Phase = DriftPhase.Sustain,
                Blend = 1f,
                Direction = direction,
                SecondsInDrift = 1f,
                Score = score,
                ChainCount = 1
            };
        }

        [Test]
        public void HandbrakePull_InitiatesFromGripWithoutPreSlip()
        {
            var result = Step(DriftState.Neutral(), 25f, 0f, -0.6f, 1f, true);
            Assert.That(result.JustEntered, Is.True);
            Assert.That(result.Initiation, Is.EqualTo(DriftInitiation.Handbrake));
            Assert.That(result.State.Direction, Is.EqualTo(-1f));
            Assert.That(result.IsDrifting, Is.True);
        }

        [Test]
        public void HandbrakeStraightPull_DoesNotInitiate()
        {
            var result = Step(DriftState.Neutral(), 25f, 0f, 0f, 1f, true);
            Assert.That(result.IsDrifting, Is.False);
        }

        [Test]
        public void BrakeTap_Initiates_HeldBrakeDoesNot()
        {
            var tap = Step(DriftState.Neutral(), 25f, 0f, -0.5f, 0f, false, brake: 0.8f);
            Assert.That(tap.JustEntered, Is.True);
            Assert.That(tap.Initiation, Is.EqualTo(DriftInitiation.BrakeTap));

            var heldState = DriftState.Neutral();
            heldState.PreviousBrake = 0.8f;
            heldState.PreviousSteer = -0.5f;
            var held = Step(heldState, 25f, 0f, -0.5f, 0f, false, brake: 0.8f);
            Assert.That(held.IsDrifting, Is.False);
        }

        [Test]
        public void SharpSteerFlick_Initiates_GradualCorneringStaysGrip()
        {
            // Flick: steer jumps to the touch cap in one step.
            var flick = Step(DriftState.Neutral(), 25f, 0f, -0.6f, 1f, false);
            Assert.That(flick.JustEntered, Is.True);
            Assert.That(flick.Initiation, Is.EqualTo(DriftInitiation.SharpSteer));

            // Same final lock reached gradually: grip cornering, no drift.
            var state = DriftState.Neutral();
            DriftStepResult result = default;
            for (var i = 1; i <= 20; i++)
            {
                result = Step(state, 25f, 0f, -0.03f * i, 1f, false);
                state = result.State;
            }

            Assert.That(result.IsDrifting, Is.False);
            // Initiation steer must be reachable under the 0.60 touch cap.
            Assert.That(
                DriftModelPolicy.SharpSteerInitiationSteer, Is.LessThan(0.60f));
        }

        [Test]
        public void EntryGrace_DriftFromGripDoesNotInstantlyExit()
        {
            var state = DriftState.Neutral();
            DriftStepResult result = default;
            for (var i = 0; i < 10; i++)
            {
                // Slip still building from zero after the flick.
                result = Step(state, 25f, -1f * i, -0.6f, 1f, false);
                state = result.State;
            }

            Assert.That(result.IsDrifting, Is.True);
            Assert.That(result.JustExited, Is.False);
        }

        [Test]
        public void CounterSteer_RecoversPastTargetAngle()
        {
            // Well past the 28-degree target, full counter-steer must yaw
            // the nose back toward travel (positive for a left slide).
            var result = Step(Sustaining(-1f), 25f, -42f, 1f, 1f, false);
            Assert.That(result.YawRateDegreesPerSecond, Is.GreaterThan(0f));
        }

        [Test]
        public void SlipCrossingZero_FlipsDirectionKeepingScore()
        {
            var result = Step(Sustaining(-1f, score: 300f), 25f, 20f, 0f, 1f, false);
            Assert.That(result.State.Direction, Is.EqualTo(1f));
            Assert.That(result.IsDrifting, Is.True);
            Assert.That(result.State.Score, Is.GreaterThanOrEqualTo(300f));
        }

        [Test]
        public void ScoreChain_BanksThenMultipliesNextDrift()
        {
            var exit = Step(Sustaining(-1f, score: 500f), 22f, -2f, 0f, 0.6f, false);
            Assert.That(exit.JustExited, Is.True);
            Assert.That(exit.BankedScoreThisStep, Is.EqualTo(500f).Within(0.01f));
            Assert.That(exit.State.BankedScore, Is.EqualTo(500f).Within(0.01f));
            Assert.That(
                exit.State.ChainWindowRemainingSeconds, Is.GreaterThan(0f));

            var reentry = Step(exit.State, 25f, 0f, -0.6f, 1f, true);
            Assert.That(reentry.JustEntered, Is.True);
            Assert.That(reentry.State.ChainCount, Is.EqualTo(2));
            Assert.That(reentry.ChainMultiplier, Is.EqualTo(1.25f).Within(0.001f));

            var chained = Sustaining(-1f);
            chained.ChainCount = 3;
            var chainedRate = Step(chained, 25f, -28f, 0f, 1f, false);
            var plainRate = Step(Sustaining(-1f), 25f, -28f, 0f, 1f, false);
            Assert.That(
                chainedRate.ScoreRatePerSecond,
                Is.GreaterThan(plainRate.ScoreRatePerSecond * 1.4f));
            Assert.That(
                DriftModelPolicy.ChainMultiplierFor(100),
                Is.EqualTo(DriftModelPolicy.MaxChainMultiplier));
        }

        [Test]
        public void ScoreChain_ExpiresAfterWindow()
        {
            var exit = Step(Sustaining(-1f, score: 500f), 22f, -2f, 0f, 0.6f, false);
            var state = exit.State;
            for (var i = 0; i < 200; i++)
                state = Step(state, 22f, 0f, 0f, 0.6f, false).State;
            Assert.That(state.ChainCount, Is.EqualTo(0));
            Assert.That(state.BankedScore, Is.EqualTo(500f).Within(0.01f));
        }

        [Test]
        public void SweetSpotScrub_TargetAngleOnThrottleBleedsLeast()
        {
            var target = Street.DriftTargetSlipAngleDegrees;
            var sweet = Step(Sustaining(1f), 20f, target, 0f, 1f, false);
            var overSlid = Step(Sustaining(1f), 20f, target + 25f, 0f, 1f, false);
            var lifted = Step(Sustaining(1f), 20f, target, 0f, 0f, false);
            Assert.That(
                sweet.SpeedScrubMetersPerSecondSquared,
                Is.LessThan(overSlid.SpeedScrubMetersPerSecondSquared));
            Assert.That(
                sweet.SpeedScrubMetersPerSecondSquared,
                Is.LessThan(lifted.SpeedScrubMetersPerSecondSquared));
            // Clean drift scrub stays small vs braking to grip speed.
            Assert.That(
                sweet.SpeedScrubMetersPerSecondSquared,
                Is.LessThan(Street.BrakeDecelerationMetersPerSecondSquared * 0.1f));
        }

        [Test]
        public void Drift_NaNInputsStayFinite()
        {
            var result = Step(
                Sustaining(1f), float.NaN, float.NaN, float.NaN, float.NaN, false);
            Assert.That(float.IsNaN(result.YawRateDegreesPerSecond), Is.False);
            Assert.That(float.IsNaN(result.GripPerSecond), Is.False);
            Assert.That(result.GripPerSecond, Is.GreaterThan(0f));
        }

        [Test]
        public void Handbrake_KickEnvelopeAndParkingHold()
        {
            var slow = HandbrakePolicy.Step(Street, 1f, 4f, 1f, 1f);
            var fast = HandbrakePolicy.Step(Street, 1f, 20f, 1f, 1f);
            Assert.That(
                slow.YawKickDegreesPerSecond,
                Is.LessThan(fast.YawKickDegreesPerSecond));
            Assert.That(
                fast.DriftInitiationStrength,
                Is.GreaterThan(slow.DriftInitiationStrength));
            Assert.That(
                slow.DecelerationMetersPerSecondSquared,
                Is.LessThan(fast.DecelerationMetersPerSecondSquared));

            var parked = HandbrakePolicy.Step(Street, 1f, 1f, 1f, 1f);
            Assert.That(parked.IsParkingHold, Is.True);
            Assert.That(parked.DriftInitiationStrength, Is.EqualTo(0f));
        }

        private static AirborneStepResult LandAfter(float airSeconds, float fall, float misalign)
        {
            var state = AirborneState.Grounded();
            var air = AirbornePolicy.Step(state, false, 3f, 0f, 0f, 0f, false, airSeconds);
            return AirbornePolicy.Step(air.State, true, fall, misalign, 0f, 0f, false, Dt);
        }

        [Test]
        public void Landing_CompressionScalesAndDecays_GripFloorOnTouchdown()
        {
            var smooth = LandAfter(0.6f, -3f, 4f);
            Assert.That(smooth.Landing, Is.EqualTo(LandingKind.Smooth));
            Assert.That(
                smooth.GripScale,
                Is.GreaterThanOrEqualTo(AirbornePolicy.SmoothLandingGripFloor));
            Assert.That(smooth.LandingCompression, Is.GreaterThan(0f));
            Assert.That(
                smooth.SuspensionCompression,
                Is.EqualTo(smooth.LandingCompression).Within(0.001f));

            var crash = LandAfter(0.6f, -14f, 60f);
            Assert.That(crash.Landing, Is.EqualTo(LandingKind.Crash));
            Assert.That(
                crash.LandingCompression, Is.GreaterThan(smooth.LandingCompression));

            var settling = AirbornePolicy.Step(
                smooth.State, true, 0f, 0f, 0f, 0f, false, 0.2f);
            Assert.That(
                settling.SuspensionCompression,
                Is.LessThan(smooth.SuspensionCompression));
            Assert.That(settling.GripScale, Is.GreaterThan(smooth.GripScale));
        }

        [Test]
        public void GraceHop_KeepsFullGrip()
        {
            var hop = LandAfter(0.05f, -2f, 0f);
            Assert.That(hop.Landing, Is.EqualTo(LandingKind.None));
            Assert.That(hop.GripScale, Is.EqualTo(1f).Within(0.001f));
            Assert.That(hop.LandingCompression, Is.EqualTo(0f));
        }

        [Test]
        public void AirControl_BrakeDominatesThrottlePitch()
        {
            var state = AirborneState.Grounded();
            var air = AirbornePolicy.Step(state, false, 3f, 0f, 0f, 1f, true, 0.4f);
            Assert.That(air.PitchRateDegreesPerSecond, Is.LessThan(0f));
            Assert.That(
                Math.Abs(air.PitchRateDegreesPerSecond),
                Is.LessThanOrEqualTo(AirbornePolicy.MaxAirPitchRateDegreesPerSecond));
        }
    }
}
