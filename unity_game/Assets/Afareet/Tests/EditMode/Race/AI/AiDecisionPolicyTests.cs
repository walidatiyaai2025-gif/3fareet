using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class AiDecisionPolicyTests
    {
        private static readonly AiDifficultyProfile Club =
            AiDifficulty.For(AiDifficultyTier.Club);

        private static AiPerception Perception(
            float rivalGap = float.PositiveInfinity, float rivalLateral = 0f,
            float rivalSpeed = 80f,
            float trafficGap = float.PositiveInfinity, float trafficLateral = 0f,
            float trafficSpeed = 40f,
            float behindGap = float.PositiveInfinity, float behindLateral = 0f,
            float leftClearance = 1f, float rightClearance = 1f,
            float severity = 0f, float ownSpeed = 100f, float ownLateral = 0f)
        {
            return new AiPerception(
                ownSpeed, ownLateral, lineLateralMeters: 0.5f,
                usableHalfWidthMeters: 5.4f,
                rivalGap, rivalLateral, rivalSpeed,
                trafficGap, trafficLateral, trafficSpeed,
                behindGap, behindLateral,
                leftClearance, rightClearance, severity);
        }

        [Test]
        public void ClearRoadCruisesOnTheLine()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(), AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.Cruise));
            Assert.That(decision.TargetLateralMeters, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(decision.ThrottleScale01, Is.EqualTo(1f));
            Assert.That(decision.NitroAllowed, Is.True);
        }

        [Test]
        public void ClosingOnSlowerRivalOvertakesOnPreferredSide()
        {
            // Clean prefers the right.
            var decision = AiDecisionPolicy.Decide(
                Perception(rivalGap: 10f, rivalLateral: 0f),
                AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.OvertakeRight));
            Assert.That(decision.TargetLateralMeters,
                Is.EqualTo(AiDecisionPolicy.PassClearanceMeters).Within(0.01f));
        }

        [Test]
        public void PassNeverPlansThroughTheWall()
        {
            // Rival hugging the right edge: preferred (right) pass would
            // leave the road, so the rival must go left instead.
            var decision = AiDecisionPolicy.Decide(
                Perception(rivalGap: 10f, rivalLateral: 4.5f),
                AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.OvertakeLeft));
            Assert.That(decision.TargetLateralMeters, Is.InRange(-5.4f, 5.4f));
        }

        [Test]
        public void BoxedInRivalFollowsInsteadOfForcingPass()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(rivalGap: 6f, leftClearance: 0f, rightClearance: 0f),
                AiPersonality.For(AiArchetype.Aggressive), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.Follow));
            Assert.That(decision.ThrottleScale01, Is.LessThan(1f));
        }

        [Test]
        public void CleanDriverWillNotDiveIntoSharpCorner()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(rivalGap: 10f, severity: 0.9f),
                AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.Follow));
        }

        [Test]
        public void TrafficAvoidanceBeatsOvertaking()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(rivalGap: 10f, trafficGap: 14f, trafficLateral: -1f),
                AiPersonality.For(AiArchetype.Aggressive), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.AvoidTraffic));
            Assert.That(decision.NitroAllowed, Is.False);
        }

        [Test]
        public void BoxedInTrafficForcesBraking()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(trafficGap: 5f, trafficLateral: 0f,
                    leftClearance: 0f, rightClearance: 0f),
                AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.AvoidTraffic));
            Assert.That(decision.Brake01, Is.GreaterThan(0f));
            Assert.That(decision.ThrottleScale01, Is.LessThan(0.6f));
        }

        [Test]
        public void DefensiveDriverBlocksAttackerBehind()
        {
            var decision = AiDecisionPolicy.Decide(
                Perception(behindGap: 8f, behindLateral: 2.5f, ownLateral: 0f),
                AiPersonality.For(AiArchetype.Defensive), Club);
            Assert.That(decision.Manoeuvre, Is.EqualTo(AiManoeuvre.Block));
            Assert.That(decision.TargetLateralMeters, Is.EqualTo(2.5f).Within(0.01f));
        }

        [Test]
        public void CleanDriverDoesNotBlockAndNobodyBlocksInCorners()
        {
            var clean = AiDecisionPolicy.Decide(
                Perception(behindGap: 8f, behindLateral: 2.5f),
                AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(clean.Manoeuvre, Is.EqualTo(AiManoeuvre.Cruise));

            var corner = AiDecisionPolicy.Decide(
                Perception(behindGap: 8f, behindLateral: 2.5f, severity: 0.8f),
                AiPersonality.For(AiArchetype.Defensive), Club);
            Assert.That(corner.Manoeuvre, Is.EqualTo(AiManoeuvre.Cruise));
        }

        [Test]
        public void AggressiveEngagesFromFurtherBackThanClean()
        {
            var perception = Perception(rivalGap: 24f);
            var aggressive = AiDecisionPolicy.Decide(
                perception, AiPersonality.For(AiArchetype.Aggressive), Club);
            var clean = AiDecisionPolicy.Decide(
                perception, AiPersonality.For(AiArchetype.Clean), Club);
            Assert.That(aggressive.Manoeuvre,
                Is.EqualTo(AiManoeuvre.OvertakeRight).Or.EqualTo(AiManoeuvre.OvertakeLeft));
            Assert.That(clean.Manoeuvre, Is.EqualTo(AiManoeuvre.Cruise));
        }
    }
}
