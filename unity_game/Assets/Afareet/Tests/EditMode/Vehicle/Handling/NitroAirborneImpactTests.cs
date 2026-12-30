using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    public sealed class NitroAirborneImpactTests
    {
        private const float Dt = 1f / 60f;

        private static NitroStepResult StepNitro(
            NitroState state, bool requested, bool grounded = true, float speed = 25f, float bonus = 0f)
        {
            return NitroBoostPolicy.Step(
                state,
                CarClassTuningProfile.ForClass(CarClass.Street),
                requested,
                grounded,
                speed,
                bonus,
                Dt);
        }

        [Test]
        public void Nitro_ActivatesDrainsAndPushes()
        {
            var state = NitroState.Full();
            var first = StepNitro(state, true);
            Assert.That(first.JustStarted, Is.True);
            Assert.That(first.IsActive, Is.True);

            var result = first;
            for (var i = 0; i < 30; i++)
                result = StepNitro(result.State, true);

            Assert.That(result.ForceMetersPerSecondSquared, Is.GreaterThan(0f));
            Assert.That(result.TopSpeedMultiplier, Is.GreaterThan(1f));
            Assert.That(result.FovDeltaDegrees, Is.GreaterThan(0f));
            Assert.That(result.ShakeAmplitude, Is.GreaterThan(0f));
            Assert.That(result.ExhaustIntensity, Is.GreaterThan(0.5f));
            Assert.That(result.State.Energy, Is.LessThan(1f));
        }

        [Test]
        public void Nitro_WillNotFire_AirborneSlowOrEmpty()
        {
            Assert.That(StepNitro(NitroState.Full(), true, grounded: false).IsActive, Is.False);
            Assert.That(StepNitro(NitroState.Full(), true, speed: 3f).IsActive, Is.False);
            var empty = new NitroState { Phase = NitroPhase.Ready, Energy = 0.05f };
            Assert.That(StepNitro(empty, true).IsActive, Is.False);
        }

        [Test]
        public void Nitro_ReleaseEntersCooldown_ThenRefills()
        {
            var active = StepNitro(NitroState.Full(), true);
            var released = StepNitro(active.State, false);
            Assert.That(released.JustEnded, Is.True);
            Assert.That(released.State.Phase, Is.EqualTo(NitroPhase.Cooldown));

            // Cannot immediately re-fire during cooldown.
            var refire = StepNitro(released.State, true);
            Assert.That(refire.IsActive, Is.False);

            // After cooldown, driving refills the tank.
            var state = released.State;
            for (var i = 0; i < 180; i++)
                state = StepNitro(state, false, bonus: 0.05f).State;
            Assert.That(state.Phase, Is.EqualTo(NitroPhase.Ready));
            Assert.That(state.Energy, Is.GreaterThan(released.State.Energy));
        }

        [Test]
        public void Nitro_EmptyingTankEndsBoost()
        {
            var state = new NitroState { Phase = NitroPhase.Active, Energy = 0.01f, BoostBlend = 1f };
            var current = state;
            for (var i = 0; i < 60 && current.Phase == NitroPhase.Active; i++)
                current = StepNitro(current, true).State;
            Assert.That(current.Phase, Is.Not.EqualTo(NitroPhase.Active));
            Assert.That(current.Energy, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void NitroRefillSources_AreBounded()
        {
            Assert.That(NitroBoostPolicy.DriftRefillPerSecond(0f), Is.EqualTo(0f));
            Assert.That(
                NitroBoostPolicy.DriftRefillPerSecond(100000f), Is.LessThanOrEqualTo(0.10f));
            Assert.That(NitroBoostPolicy.NearMissRefill(1f), Is.GreaterThan(NitroBoostPolicy.NearMissRefill(0f)));
            Assert.That(NitroBoostPolicy.NearMissRefill(1f), Is.LessThan(0.1f));
        }

        [Test]
        public void Airborne_TakeoffAirControlAndSmoothLanding()
        {
            var state = AirborneState.Grounded();
            var takeoff = AirbornePolicy.Step(state, false, 4f, 0f, 0f, 1f, false, 0.1f);
            Assert.That(takeoff.JustTookOff, Is.True);
            Assert.That(takeoff.State.IsAirborne, Is.True);
            Assert.That(takeoff.GripScale, Is.EqualTo(0f));
            // Throttle in the air pitches the nose up.
            Assert.That(takeoff.PitchRateDegreesPerSecond, Is.GreaterThan(0f));

            var falling = AirbornePolicy.Step(
                takeoff.State, false, -5f, 0f, 0.5f, 0f, true, 0.5f);
            // Brake in the air pitches the nose down; steering yaws.
            Assert.That(falling.PitchRateDegreesPerSecond, Is.LessThan(0f));
            Assert.That(falling.YawRateDegreesPerSecond, Is.GreaterThan(0f));

            var landed = AirbornePolicy.Step(
                falling.State, true, -3f, 4f, 0f, 0f, false, Dt);
            Assert.That(landed.JustLanded, Is.True);
            Assert.That(landed.Landing, Is.EqualTo(LandingKind.Smooth));
            Assert.That(landed.LandingSpeedRetention, Is.GreaterThan(0.95f));
            Assert.That(landed.ControlLockSeconds, Is.EqualTo(0f));
            Assert.That(landed.State.LastAirSeconds, Is.GreaterThan(0.5f));
        }

        [Test]
        public void Airborne_ShortHopOverKerb_HasNoLandingPenalty()
        {
            var state = AirborneState.Grounded();
            var hop = AirbornePolicy.Step(state, false, 1f, 0f, 0f, 0f, false, 0.05f);
            var landed = AirbornePolicy.Step(hop.State, true, -2f, 0f, 0f, 0f, false, Dt);
            Assert.That(landed.Landing, Is.EqualTo(LandingKind.None));
            Assert.That(landed.LandingSpeedRetention, Is.EqualTo(1f));
        }

        [Test]
        public void LandingClassification_SeverityScalesWithFallAndAngle()
        {
            Assert.That(AirbornePolicy.ClassifyLanding(-2f, 5f), Is.EqualTo(LandingKind.Smooth));
            Assert.That(AirbornePolicy.ClassifyLanding(-8f, 5f), Is.EqualTo(LandingKind.Hard));
            Assert.That(AirbornePolicy.ClassifyLanding(-2f, 40f), Is.EqualTo(LandingKind.Hard));
            Assert.That(AirbornePolicy.ClassifyLanding(-14f, 5f), Is.EqualTo(LandingKind.Crash));
            Assert.That(AirbornePolicy.ClassifyLanding(-2f, 70f), Is.EqualTo(LandingKind.Crash));

            Assert.That(
                AirbornePolicy.SpeedRetentionFor(LandingKind.Smooth, 0f),
                Is.GreaterThan(AirbornePolicy.SpeedRetentionFor(LandingKind.Hard, 0f)));
            Assert.That(
                AirbornePolicy.SpeedRetentionFor(LandingKind.Hard, 0f),
                Is.GreaterThan(AirbornePolicy.SpeedRetentionFor(LandingKind.Crash, 0f)));
            Assert.That(AirbornePolicy.AirtimeRefill(1f, LandingKind.Smooth), Is.GreaterThan(0f));
            Assert.That(AirbornePolicy.AirtimeRefill(1f, LandingKind.Crash), Is.EqualTo(0f));
        }

        [Test]
        public void Impact_BarrierGrazeIsScrapeNotCrash()
        {
            // 40 m/s along a wall, 2 m/s into it.
            var graze = ImpactClassificationPolicy.Classify(40f, 2f, 0f, -1f);
            Assert.That(graze.Kind, Is.EqualTo(ImpactKind.Scrape));
            Assert.That(graze.SpeedRetention, Is.GreaterThan(0.9f));
            Assert.That(graze.InterruptsNitro, Is.False);
            Assert.That(graze.SparkIntensity, Is.GreaterThan(0.5f));
        }

        [Test]
        public void Impact_HeadOnIsWorstCase()
        {
            var headOn = ImpactClassificationPolicy.Classify(0f, 30f, 0f, -1f);
            Assert.That(headOn.Kind, Is.EqualTo(ImpactKind.HeadOnCrash));
            Assert.That(headOn.IsCrash, Is.True);
            Assert.That(headOn.InterruptsNitro, Is.True);
            Assert.That(headOn.ControlLockSeconds, Is.GreaterThan(0f));
            // Even a head-on keeps the car rolling: retention floor.
            Assert.That(headOn.SpeedRetention, Is.GreaterThanOrEqualTo(0.30f));
            Assert.That(headOn.SpeedRetention, Is.LessThan(0.6f));
        }

        [Test]
        public void Impact_SteepFastHitIsCrash_NudgeAndMissAreBenign()
        {
            var crash = ImpactClassificationPolicy.Classify(10f, 20f, 0f, -1f);
            Assert.That(crash.Kind, Is.EqualTo(ImpactKind.Crash));

            var nudge = ImpactClassificationPolicy.Classify(0f, 2f, 0f, -1f);
            Assert.That(nudge.Kind, Is.EqualTo(ImpactKind.Nudge));
            Assert.That(nudge.SpeedRetention, Is.GreaterThan(0.9f));

            var movingAway = ImpactClassificationPolicy.Classify(5f, -10f, 0f, -1f);
            Assert.That(movingAway.Kind, Is.EqualTo(ImpactKind.None));
            Assert.That(movingAway.SpeedRetention, Is.EqualTo(1f));
        }

        [Test]
        public void Impact_RetentionOrdersBySeverity()
        {
            var scrape = ImpactClassificationPolicy.Classify(35f, 3f, 0f, -1f);
            var hardScrape = ImpactClassificationPolicy.Classify(20f, 9f, 0f, -1f);
            var crash = ImpactClassificationPolicy.Classify(8f, 18f, 0f, -1f);
            Assert.That(scrape.SpeedRetention, Is.GreaterThan(hardScrape.SpeedRetention));
            Assert.That(hardScrape.SpeedRetention, Is.GreaterThan(crash.SpeedRetention));
            Assert.That(crash.ShakeAmplitude, Is.GreaterThan(scrape.ShakeAmplitude));
        }
    }
}
