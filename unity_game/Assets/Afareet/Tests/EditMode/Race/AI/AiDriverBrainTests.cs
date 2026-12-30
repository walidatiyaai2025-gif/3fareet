using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class AiDriverBrainTests
    {
        private static AiBrainInput Input(
            AiPerception perception,
            float elapsed = 30f, float sinceGreen = 25f,
            float distance = 600f, float paceGap = 0f,
            float lineSpeed = 130f, float headingError = 0f,
            float nitroEnergy = 1f)
        {
            return new AiBrainInput(
                elapsed, sinceGreen, distance,
                firstCornerDistanceMeters: 120f,
                paceGap, lineSpeed, headingError,
                stuckSeconds: 0f, nitroEnergy, perception);
        }

        private static AiPerception ClearRoad(float severity = 0f) =>
            AiPerception.ClearRoad(100f, 0f, 0f, 5.4f, severity);

        [Test]
        public void ResetForRestartClearsRubberBand()
        {
            var brain = AiDriverBrain.ForRival(
                0, 1, StageAiProfile.CairoNightId, AiDifficultyTier.Club);
            for (var i = 0; i < 200; i++)
                brain.Step(Input(ClearRoad(), paceGap: -200f), 0.05f);
            Assert.That(brain.RubberBandMultiplier, Is.Not.EqualTo(1f));
            brain.ResetForRestart();
            Assert.That(brain.RubberBandMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void CruiseCommandIsSaneAndPaceCapped()
        {
            var brain = AiDriverBrain.ForRival(
                2, 3, StageAiProfile.RingRoadId, AiDifficultyTier.Elite);
            var command = brain.Step(Input(ClearRoad()), 0.02f);
            Assert.That(command.Manoeuvre, Is.EqualTo(AiManoeuvre.Cruise));
            Assert.That(command.Throttle01, Is.InRange(0.1f, 1f));
            Assert.That(command.PaceCeiling, Is.InRange(0.70f, 0.97f));
            Assert.That(command.Throttle01,
                Is.LessThanOrEqualTo(command.PaceCeiling + 0.001f));
        }

        [Test]
        public void GridHoldMeansZeroThrottleUntilGreen()
        {
            var brain = AiDriverBrain.ForRival(
                0, 1, StageAiProfile.CairoNightId, AiDifficultyTier.Club);
            var held = brain.Step(
                Input(ClearRoad(), elapsed: 0f, sinceGreen: -1f, distance: 0f), 0.02f);
            Assert.That(held.Throttle01, Is.EqualTo(0f));

            var launched = brain.Step(
                Input(ClearRoad(), elapsed: 3f, sinceGreen: 2.5f, distance: 30f), 0.02f);
            Assert.That(launched.Throttle01, Is.GreaterThan(0.3f));
        }

        [Test]
        public void LateralTargetIsRateLimited()
        {
            var brain = AiDriverBrain.ForRival(
                1, 2, StageAiProfile.CairoNightId, AiDifficultyTier.Club);
            var perception = new AiPerception(
                100f, 0f, 0f, 5.4f,
                rivalAheadGapMeters: 10f, rivalAheadLateralMeters: 0f,
                rivalAheadSpeedKph: 80f,
                float.PositiveInfinity, 0f, 0f,
                float.PositiveInfinity, 0f,
                1f, 1f, 0f);
            var command = brain.Step(Input(perception), 0.016f);
            // Decision wants a 2.6 m displacement (side depends on the
            // seeded preferred side), but one frame cannot teleport there.
            Assert.That(System.Math.Abs(command.TargetLateralMeters),
                Is.InRange(0.001f, 0.15f));
        }

        [Test]
        public void BlockingIsOneMoveThenCooldown()
        {
            var brain = new AiDriverBrain(
                4242, rivalIndex: 3, gridIndex: 4,
                AiPersonality.For(AiArchetype.Defensive),
                AiDifficulty.For(AiDifficultyTier.Pro),
                StageAiProfile.ForStageId(StageAiProfile.CairoNightId));
            var perception = new AiPerception(
                100f, 0f, 0f, 5.4f,
                float.PositiveInfinity, 0f, 0f,
                float.PositiveInfinity, 0f, 0f,
                rivalBehindGapMeters: 8f, rivalBehindLateralMeters: 3f,
                1f, 1f, 0f);

            var sawBlock = false;
            var sawCooldownCruise = false;
            for (var tick = 0; tick < 60; tick++)
            {
                var command = brain.Step(
                    Input(perception, elapsed: 30f + tick * 0.1f), 0.1f);
                if (command.Manoeuvre == AiManoeuvre.Block) sawBlock = true;
                if (sawBlock && command.Manoeuvre == AiManoeuvre.Cruise)
                    sawCooldownCruise = true;
            }
            Assert.That(sawBlock, Is.True);
            Assert.That(sawCooldownCruise, Is.True);
        }

        [Test]
        public void StrandedRivalRecoversAndRecommendsReset()
        {
            var brain = AiDriverBrain.ForRival(
                0, 1, StageAiProfile.CairoNightId, AiDifficultyTier.Club);
            var command = brain.Step(
                Input(ClearRoad(), headingError: 120f), 0.02f);
            Assert.That(command.Manoeuvre, Is.EqualTo(AiManoeuvre.Recover));
            Assert.That(command.RecommendReset, Is.True);
            Assert.That(command.Nitro, Is.False);
        }

        [Test]
        public void NitroOnlyOnClearStraightWithEnergy()
        {
            var brain = AiDriverBrain.ForRival(
                0, 1, StageAiProfile.CairoNightId, AiDifficultyTier.Club);
            Assert.That(brain.Step(Input(ClearRoad()), 0.02f).Nitro, Is.True);
            Assert.That(brain.Step(Input(ClearRoad(severity: 0.7f)), 0.02f).Nitro,
                Is.False);
            Assert.That(brain.Step(Input(ClearRoad(), nitroEnergy: 0.1f), 0.02f).Nitro,
                Is.False);
            Assert.That(brain.Step(Input(ClearRoad(), paceGap: 80f), 0.02f).Nitro,
                Is.False);
        }

        [Test]
        public void BrainIsDeterministicForSameSeedAndInputs()
        {
            var a = AiDriverBrain.ForRival(
                2, 3, StageAiProfile.DowntownId, AiDifficultyTier.Pro, seed: 999);
            var b = AiDriverBrain.ForRival(
                2, 3, StageAiProfile.DowntownId, AiDifficultyTier.Pro, seed: 999);
            for (var tick = 0; tick < 50; tick++)
            {
                var input = Input(ClearRoad(), elapsed: tick * 0.5f,
                    paceGap: -40f + tick);
                var commandA = a.Step(input, 0.05f);
                var commandB = b.Step(input, 0.05f);
                Assert.That(commandA.Throttle01, Is.EqualTo(commandB.Throttle01));
                Assert.That(commandA.TargetLateralMeters,
                    Is.EqualTo(commandB.TargetLateralMeters));
                Assert.That(commandA.PaceCeiling, Is.EqualTo(commandB.PaceCeiling));
            }
        }

        [Test]
        public void RubberBandKeepsPackAliveWithoutBreakingCeiling()
        {
            var brain = AiDriverBrain.ForRival(
                0, 1, StageAiProfile.CairoNightId, AiDifficultyTier.Rookie);
            AiDriveCommand command = default;
            // Rival far behind the player for a sustained period.
            for (var tick = 0; tick < 200; tick++)
                command = brain.Step(
                    Input(ClearRoad(), elapsed: 30f + tick * 0.1f, paceGap: -150f),
                    0.1f);
            Assert.That(brain.RubberBandMultiplier, Is.GreaterThan(1.03f));
            Assert.That(command.PaceCeiling, Is.LessThanOrEqualTo(0.97f));
        }
    }
}
