using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class AiMistakeRecoveryTests
    {
        private static readonly StageAiProfile Cairo =
            StageAiProfile.ForStageId(StageAiProfile.CairoNightId);

        [Test]
        public void ErraticRookieMistakesFarMoreOftenThanCleanElite()
        {
            var erraticInterval = AiMistakeScheduler.MeanIntervalSeconds(
                AiPersonality.For(AiArchetype.Erratic),
                AiDifficulty.For(AiDifficultyTier.Rookie),
                StageAiProfile.ForStageId(StageAiProfile.DowntownId));
            var cleanInterval = AiMistakeScheduler.MeanIntervalSeconds(
                AiPersonality.For(AiArchetype.Clean),
                AiDifficulty.For(AiDifficultyTier.Elite),
                StageAiProfile.ForStageId(StageAiProfile.GizaId));
            Assert.That(erraticInterval, Is.LessThan(cleanInterval * 0.35f));
        }

        [Test]
        public void MistakeScheduleIsDeterministicAndBounded()
        {
            var personality = AiPersonality.For(AiArchetype.Aggressive);
            var difficulty = AiDifficulty.For(AiDifficultyTier.Club);
            var a = AiMistakeScheduler.EventForIndex(777, 3, personality, difficulty, Cairo);
            var b = AiMistakeScheduler.EventForIndex(777, 3, personality, difficulty, Cairo);
            Assert.That(a.Kind, Is.EqualTo(b.Kind));
            Assert.That(a.StartSeconds, Is.EqualTo(b.StartSeconds));
            Assert.That(a.DurationSeconds, Is.InRange(0.9f, 2.2f));
            Assert.That(a.Magnitude01, Is.InRange(0f, 1f));
            Assert.That(a.StartSeconds,
                Is.GreaterThanOrEqualTo(AiMistakeScheduler.FirstMistakeEarliestSeconds));
        }

        [Test]
        public void NoMistakesDuringOpeningSeconds()
        {
            var active = AiMistakeScheduler.ActiveAt(
                123, 5f, AiPersonality.For(AiArchetype.Erratic),
                AiDifficulty.For(AiDifficultyTier.Rookie), Cairo);
            Assert.That(active.Kind, Is.EqualTo(AiMistakeKind.None));
        }

        [Test]
        public void ActiveAtFindsScheduledEvent()
        {
            var personality = AiPersonality.For(AiArchetype.Erratic);
            var difficulty = AiDifficulty.For(AiDifficultyTier.Rookie);
            var first = AiMistakeScheduler.EventForIndex(99, 0, personality, difficulty, Cairo);
            var active = AiMistakeScheduler.ActiveAt(
                99, first.StartSeconds + 0.1f, personality, difficulty, Cairo);
            Assert.That(active.Kind, Is.EqualTo(first.Kind));
            Assert.That(active.Kind, Is.Not.EqualTo(AiMistakeKind.None));
        }

        [Test]
        public void CleanEliteMistakesAreSmallerThanErraticRookie()
        {
            var clean = AiMistakeScheduler.EventForIndex(55, 0,
                AiPersonality.For(AiArchetype.Clean),
                AiDifficulty.For(AiDifficultyTier.Elite), Cairo);
            var erratic = AiMistakeScheduler.EventForIndex(55, 0,
                AiPersonality.For(AiArchetype.Erratic),
                AiDifficulty.For(AiDifficultyTier.Rookie), Cairo);
            Assert.That(clean.Magnitude01, Is.LessThan(erratic.Magnitude01));
        }

        [Test]
        public void MistakeEffectsPerturbThenRecover()
        {
            var lateBrake = new AiMistakeEvent(
                AiMistakeKind.LateBrake, startSeconds: 30f,
                durationSeconds: 2f, magnitude01: 0.8f, side: 1f);
            var mid = AiMistakeScheduler.EffectAt(lateBrake, 31f);
            Assert.That(mid.BrakeScale01, Is.LessThan(0.75f));
            Assert.That(mid.LateralOffsetMeters, Is.GreaterThan(0f));

            var after = AiMistakeScheduler.EffectAt(lateBrake, 33f);
            Assert.That(after.BrakeScale01, Is.EqualTo(1f));
            Assert.That(after.LateralOffsetMeters, Is.EqualTo(0f));

            var wide = new AiMistakeEvent(
                AiMistakeKind.WideLine, 30f, 2f, 0.8f, side: -1f);
            Assert.That(AiMistakeScheduler.EffectAt(wide, 31f).LateralOffsetMeters,
                Is.LessThan(-1f));
        }

        [Test]
        public void SmallErrorsNeedNoRecovery()
        {
            var plan = AiRecoveryPolicy.Plan(
                new AiRecoveryInput(0.8f, 5f, 90f, 0f, 5.4f));
            Assert.That(plan.IsRecovering, Is.False);
            Assert.That(plan.RecommendReset, Is.False);
            Assert.That(plan.ThrottleCap01, Is.EqualTo(1f));
        }

        [Test]
        public void RunningWideRecoversGentlyWithoutReset()
        {
            var plan = AiRecoveryPolicy.Plan(
                new AiRecoveryInput(4.5f, 20f, 80f, 0f, 5.4f));
            Assert.That(plan.IsRecovering, Is.True);
            Assert.That(plan.RecommendReset, Is.False);
            Assert.That(plan.ThrottleCap01, Is.LessThan(0.8f));
            Assert.That(plan.SteerGainScale01, Is.LessThan(1f));
        }

        [Test]
        public void StrandedCarRecommendsReset()
        {
            Assert.That(AiRecoveryPolicy.Plan(
                new AiRecoveryInput(0f, 120f, 10f, 0f, 5.4f)).RecommendReset, Is.True);
            Assert.That(AiRecoveryPolicy.Plan(
                new AiRecoveryInput(0f, 0f, 0f, 3f, 5.4f)).RecommendReset, Is.True);
            Assert.That(AiRecoveryPolicy.Plan(
                new AiRecoveryInput(10f, 0f, 30f, 0f, 5.4f)).RecommendReset, Is.True);
        }
    }
}
