using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests.Vehicle.Handling
{
    /// <summary>
    /// Q2-HANDLING-001 nitro/spirit contract (NFS §3): real acceleration,
    /// presentation hooks as values, and every meter source — drift,
    /// near-miss, airtime grant, clean racing, drafting/slipstream —
    /// bounded and anti-farm.
    /// </summary>
    public sealed class Q2NitroContractTests
    {
        private const float Dt = 1f / 60f;

        private static CarClassTuningProfile Street =>
            CarClassTuningProfile.ForClass(CarClass.Street);

        private static NitroStepResult Step(
            NitroState state, bool requested = false, float speed = 25f,
            float bonus = 0f, bool grounded = true, float dt = Dt)
        {
            return NitroBoostPolicy.Step(
                state, Street, requested, grounded, speed, bonus, dt);
        }

        private static NitroStepResult Boosted(float speed)
        {
            var result = Step(NitroState.Full(), requested: true, speed: speed);
            for (var i = 0; i < 60; i++)
                result = Step(result.State, requested: true, speed: speed);
            return result;
        }

        [Test]
        public void Nitro_RealAcceleration_ForceAndCeilingRiseTogether()
        {
            var result = Boosted(25f);
            Assert.That(result.IsActive, Is.True);
            Assert.That(result.ForceMetersPerSecondSquared, Is.GreaterThan(5f));
            Assert.That(
                result.TopSpeedMultiplier,
                Is.EqualTo(Street.NitroTopSpeedMultiplier).Within(0.01f));
            Assert.That(result.State.Energy, Is.LessThan(1f));
        }

        [Test]
        public void Nitro_ForceTapersNearBoostedTopSpeed()
        {
            var mid = Boosted(Street.MaxSpeedMetersPerSecond * 0.6f);
            var atCeiling = Boosted(
                Street.MaxSpeedMetersPerSecond * Street.NitroTopSpeedMultiplier);
            Assert.That(atCeiling.ForceMetersPerSecondSquared, Is.GreaterThan(0f));
            Assert.That(
                atCeiling.ForceMetersPerSecondSquared,
                Is.LessThan(mid.ForceMetersPerSecondSquared * 0.5f));
        }

        [Test]
        public void Nitro_WillNotFireInReverse()
        {
            Assert.That(Step(NitroState.Full(), requested: true, speed: -20f).IsActive,
                Is.False);
        }

        [Test]
        public void Nitro_PresentationHooks_TrackBlend()
        {
            var idle = Step(NitroState.Full());
            Assert.That(idle.FovDeltaDegrees, Is.EqualTo(0f));
            Assert.That(idle.ExhaustIntensity, Is.EqualTo(0f));
            Assert.That(idle.AudioIntensity, Is.EqualTo(0f));
            Assert.That(idle.AudioPitchScale, Is.EqualTo(1f));
            Assert.That(idle.LightStreakIntensity, Is.EqualTo(0f));

            var full = Boosted(25f);
            Assert.That(full.FovDeltaDegrees,
                Is.EqualTo(NitroBoostPolicy.MaxFovDeltaDegrees).Within(0.01f));
            Assert.That(full.ExhaustIntensity, Is.EqualTo(1f).Within(0.01f));
            Assert.That(full.AudioIntensity, Is.EqualTo(1f).Within(0.01f));
            Assert.That(full.AudioPitchScale,
                Is.EqualTo(1f + NitroBoostPolicy.MaxAudioPitchRise).Within(0.01f));
            Assert.That(full.LightStreakIntensity, Is.EqualTo(1f).Within(0.01f));
            Assert.That(full.ShakeAmplitude,
                Is.EqualTo(NitroBoostPolicy.MaxShakeAmplitude).Within(0.01f));
        }

        [Test]
        public void Nitro_BonusIncome_IsCappedAndSanitised()
        {
            var empty = new NitroState { Phase = NitroPhase.Ready, Energy = 0f };
            var farmed = Step(empty, bonus: 100f, dt: 1f);
            var expected = Street.NitroRefillPerSecond
                           + NitroBoostPolicy.MaxBonusRefillPerSecond;
            Assert.That(farmed.State.Energy, Is.EqualTo(expected).Within(0.001f));

            var nan = Step(empty, bonus: float.NaN, dt: 1f);
            Assert.That(nan.State.Energy,
                Is.EqualTo(Street.NitroRefillPerSecond).Within(0.001f));
        }

        [Test]
        public void MeterSources_SumIsCapped()
        {
            var all = new NitroMeterSources(
                driftScoreRatePerSecond: 100000f,
                cleanRefillPerSecond: 100f,
                draftingStrength01: 1f);
            Assert.That(NitroBoostPolicy.BonusRefillPerSecond(all),
                Is.EqualTo(NitroBoostPolicy.MaxBonusRefillPerSecond).Within(0.0001f));
            Assert.That(
                NitroBoostPolicy.BonusRefillPerSecond(NitroMeterSources.None),
                Is.EqualTo(0f));
        }

        [Test]
        public void NearMiss_GrantsOnceThenCooldownBlocksFarming()
        {
            var state = new NitroState { Phase = NitroPhase.Ready, Energy = 0.5f };
            state = NitroBoostPolicy.GrantNearMiss(state, 1f, 30f, out var granted);
            Assert.That(granted, Is.EqualTo(NitroBoostPolicy.NearMissRefillMax).Within(0.001f));

            var again = NitroBoostPolicy.GrantNearMiss(state, 1f, 30f, out var second);
            Assert.That(second, Is.EqualTo(0f));
            Assert.That(again.Energy, Is.EqualTo(state.Energy));

            // Cooldown ticks down through Step, then it can pay again.
            for (var i = 0; i < 120; i++)
                state = Step(state, speed: 30f).State;
            NitroBoostPolicy.GrantNearMiss(state, 1f, 30f, out var third);
            Assert.That(third, Is.GreaterThan(0f));
        }

        [Test]
        public void NearMiss_Gates_SpeedClosenessAndCooldownPhase()
        {
            var ready = new NitroState { Phase = NitroPhase.Ready, Energy = 0.5f };
            NitroBoostPolicy.GrantNearMiss(ready, 1f, 5f, out var slow);
            NitroBoostPolicy.GrantNearMiss(ready, 0f, 30f, out var notClose);
            var cooling = new NitroState
            {
                Phase = NitroPhase.Cooldown, Energy = 0.5f,
                CooldownRemainingSeconds = 0.5f
            };
            NitroBoostPolicy.GrantNearMiss(cooling, 1f, 30f, out var inCooldown);
            Assert.That(slow, Is.EqualTo(0f));
            Assert.That(notClose, Is.EqualTo(0f));
            Assert.That(inCooldown, Is.EqualTo(0f));

            // Mid-boost near miss extends the tank (deliberate exception).
            var active = new NitroState { Phase = NitroPhase.Active, Energy = 0.5f };
            NitroBoostPolicy.GrantNearMiss(active, 1f, 30f, out var extended);
            Assert.That(extended, Is.GreaterThan(0f));
        }

        [Test]
        public void InstantRefill_AirtimeGrant_OnlyIntoReadyTank()
        {
            var ready = new NitroState { Phase = NitroPhase.Ready, Energy = 0.5f };
            var grantedState = NitroBoostPolicy.GrantInstantRefill(ready, 0.06f, out var granted);
            Assert.That(granted, Is.EqualTo(0.06f).Within(0.001f));
            Assert.That(grantedState.Energy, Is.EqualTo(0.56f).Within(0.001f));

            var active = new NitroState { Phase = NitroPhase.Active, Energy = 0.5f };
            NitroBoostPolicy.GrantInstantRefill(active, 0.06f, out var refused);
            Assert.That(refused, Is.EqualTo(0f));
        }

        [Test]
        public void CleanRacing_PaysOnlyForFastSustainedCleanStreak()
        {
            var max = Street.MaxSpeedMetersPerSecond;
            Assert.That(NitroBoostPolicy.CleanRacingRefillPerSecond(
                max, max, 10f, grounded: true),
                Is.EqualTo(NitroBoostPolicy.MaxCleanRefillPerSecond).Within(0.001f));
            // Recent contact, slow cruising and airborne pay nothing.
            Assert.That(NitroBoostPolicy.CleanRacingRefillPerSecond(
                max, max, 0.5f, grounded: true), Is.EqualTo(0f));
            Assert.That(NitroBoostPolicy.CleanRacingRefillPerSecond(
                max * 0.2f, max, 10f, grounded: true), Is.EqualTo(0f));
            Assert.That(NitroBoostPolicy.CleanRacingRefillPerSecond(
                max, max, 10f, grounded: false), Is.EqualTo(0f));
            // Longer streak pays more than a just-qualifying one.
            Assert.That(
                NitroBoostPolicy.CleanRacingRefillPerSecond(max, max, 8f, true),
                Is.GreaterThan(
                    NitroBoostPolicy.CleanRacingRefillPerSecond(max, max, 3f, true)));
        }

        [Test]
        public void Drafting_WakeWindowShape()
        {
            var max = Street.MaxSpeedMetersPerSecond;
            var pocket = NitroBoostPolicy.DraftingStrength(
                NitroBoostPolicy.DraftingPeakGapMeters, 0f, max, max);
            Assert.That(pocket, Is.EqualTo(1f).Within(0.01f));
            // Point-blank, far behind, beside the wake, or slow: no draft.
            Assert.That(NitroBoostPolicy.DraftingStrength(1f, 0f, max, max),
                Is.EqualTo(0f));
            Assert.That(NitroBoostPolicy.DraftingStrength(60f, 0f, max, max),
                Is.EqualTo(0f));
            Assert.That(NitroBoostPolicy.DraftingStrength(8f, 5f, max, max),
                Is.EqualTo(0f));
            Assert.That(NitroBoostPolicy.DraftingStrength(8f, 0f, max * 0.1f, max),
                Is.EqualTo(0f));
            // Income and slipstream acceleration scale with strength.
            Assert.That(NitroBoostPolicy.DraftingRefillPerSecond(1f),
                Is.EqualTo(NitroBoostPolicy.MaxDraftingRefillPerSecond).Within(0.001f));
            Assert.That(
                NitroBoostPolicy.SlipstreamAccelerationMetersPerSecondSquared(1f),
                Is.EqualTo(NitroBoostPolicy.MaxSlipstreamAccelerationMetersPerSecondSquared)
                    .Within(0.001f));
            Assert.That(NitroBoostPolicy.DraftingRefillPerSecond(0f), Is.EqualTo(0f));
        }

        [Test]
        public void LegacySpirit_SharesMeterCurvesAndGates()
        {
            Assert.That(VehicleSpiritPolicy.NearMissRefill(1f),
                Is.EqualTo(NitroBoostPolicy.NearMissRefill(1f)));
            Assert.That(VehicleSpiritPolicy.DraftingRefillPerSecond(0.5f),
                Is.EqualTo(NitroBoostPolicy.DraftingRefillPerSecond(0.5f)));

            // Bonus pays only while recharging, and is capped.
            var recharging = VehicleSpiritPolicy.StepNitroEnergyWithBonus(
                0f, active: false, canRecharge: true, deltaTime: 1f,
                consumptionPerSecond: 0.2f, rechargePerSecond: 0.05f,
                bonusRefillPerSecond: 100f);
            Assert.That(recharging,
                Is.EqualTo(0.05f + NitroBoostPolicy.MaxBonusRefillPerSecond).Within(0.001f));
            var boosting = VehicleSpiritPolicy.StepNitroEnergyWithBonus(
                0.5f, active: true, canRecharge: false, deltaTime: 1f,
                consumptionPerSecond: 0.2f, rechargePerSecond: 0.05f,
                bonusRefillPerSecond: 100f);
            Assert.That(boosting, Is.EqualTo(0.3f).Within(0.001f));

            // Grounded + signed-forward gate.
            Assert.That(VehicleSpiritPolicy.CanActivateNitro(
                true, grounded: false, 1f, 0f, 100f, 0.1f, 15f), Is.False);
            Assert.That(VehicleSpiritPolicy.CanActivateNitro(
                true, grounded: true, 1f, 0f, -100f, 0.1f, 15f), Is.False);
            Assert.That(VehicleSpiritPolicy.CanActivateNitro(
                true, grounded: true, 1f, 0f, 100f, 0.1f, 15f), Is.True);
        }

        [Test]
        public void DriveModifier_NitroScaleDefaultsNeutralAndComposesClamped()
        {
            var legacy = new ArcadeDriveModifier(1.2d, 1d, 1d, 1d);
            Assert.That(legacy.NitroForceMultiplier, Is.EqualTo(1d));
            Assert.That(ArcadeDriveModifier.Neutral().IsNeutral, Is.True);
            Assert.That(legacy.WithNitroForceMultiplier(1.5d).NitroForceMultiplier,
                Is.EqualTo(1.5d));
            Assert.That(legacy.WithNitroForceMultiplier(1.5d).IsNeutral, Is.False);

            var stacked = new ArcadeDriveModifier(2d, 2d, 1d, 1d, 2d)
                .Compose(new ArcadeDriveModifier(2d, 0.25d, 1d, 1d, 2d));
            Assert.That(stacked.AccelerationMultiplier,
                Is.EqualTo(ArcadeDriveModifier.MaximumMultiplier));
            Assert.That(stacked.NitroForceMultiplier,
                Is.EqualTo(ArcadeDriveModifier.MaximumMultiplier));
            Assert.That(stacked.MaxSpeedMultiplier, Is.EqualTo(0.5d).Within(1e-9));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => legacy.WithNitroForceMultiplier(3d));
        }
    }
}
