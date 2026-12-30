using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class AiRubberBandStartGridTests
    {
        [Test]
        public void DeadbandMeansNoHelpWhenRaceIsClose()
        {
            var rookie = AiDifficulty.For(AiDifficultyTier.Rookie);
            Assert.That(AiRubberBandPolicy.TargetMultiplier(0f, rookie), Is.EqualTo(1f));
            Assert.That(AiRubberBandPolicy.TargetMultiplier(20f, rookie), Is.EqualTo(1f));
            Assert.That(AiRubberBandPolicy.TargetMultiplier(-20f, rookie), Is.EqualTo(1f));
        }

        [Test]
        public void FarAheadEasesOffFarBehindPushesWithinCaps()
        {
            var rookie = AiDifficulty.For(AiDifficultyTier.Rookie);
            var ahead = AiRubberBandPolicy.TargetMultiplier(200f, rookie);
            var behind = AiRubberBandPolicy.TargetMultiplier(-200f, rookie);
            Assert.That(ahead, Is.LessThan(1f));
            Assert.That(ahead, Is.GreaterThanOrEqualTo(1f - AiRubberBandPolicy.MaxAheadSlowdown));
            Assert.That(behind, Is.GreaterThan(1f));
            Assert.That(behind, Is.LessThanOrEqualTo(1f + AiRubberBandPolicy.MaxBehindSpeedup));
        }

        [Test]
        public void EliteGetsFarLessHelpThanRookie()
        {
            var rookieBehind = AiRubberBandPolicy.TargetMultiplier(
                -200f, AiDifficulty.For(AiDifficultyTier.Rookie));
            var eliteBehind = AiRubberBandPolicy.TargetMultiplier(
                -200f, AiDifficulty.For(AiDifficultyTier.Elite));
            Assert.That(eliteBehind - 1f, Is.LessThan((rookieBehind - 1f) * 0.5f));
        }

        [Test]
        public void MultiplierDriftsSlowlyNeverSnaps()
        {
            var rookie = AiDifficulty.For(AiDifficultyTier.Rookie);
            var state = AiRubberBandPolicy.Step(
                AiRubberBandState.Neutral, -200f, 1f, rookie);
            Assert.That(state.Multiplier,
                Is.EqualTo(1f + AiRubberBandPolicy.MaxDriftPerSecond).Within(0.0001f));

            // Even a huge frame hitch is clamped.
            var hitched = AiRubberBandPolicy.Step(
                AiRubberBandState.Neutral, -200f, 30f, rookie);
            Assert.That(hitched.Multiplier, Is.EqualTo(state.Multiplier).Within(0.0001f));
        }

        [Test]
        public void EffectivePaceNeverBreaksHardCeiling()
        {
            var elite = AiDifficulty.For(AiDifficultyTier.Elite);
            var boosted = new AiRubberBandState(1.15f);
            var pace = AiRubberBandPolicy.EffectivePace(
                rivalIndex: 2, stagePaceScale: 1.10f, elite, boosted);
            Assert.That(pace, Is.EqualTo(AiRubberBandPolicy.MaxPace).Within(0.0001f));

            var rookiePace = AiRubberBandPolicy.EffectivePace(
                0, 1f, AiDifficulty.For(AiDifficultyTier.Rookie),
                AiRubberBandState.Neutral);
            var elitePace = AiRubberBandPolicy.EffectivePace(
                0, 1f, elite, AiRubberBandState.Neutral);
            Assert.That(rookiePace, Is.LessThan(elitePace));
            Assert.That(rookiePace, Is.GreaterThanOrEqualTo(AiRubberBandPolicy.MinPace));
        }

        [Test]
        public void GridSlotsStaggerInTwoColumns()
        {
            var pole = AiStartGridPolicy.SlotFor(0, 5.4f);
            var second = AiStartGridPolicy.SlotFor(1, 5.4f);
            var third = AiStartGridPolicy.SlotFor(2, 5.4f);
            Assert.That(pole.LateralMeters, Is.LessThan(0f));
            Assert.That(second.LateralMeters, Is.GreaterThan(0f));
            Assert.That(second.LongitudinalMeters,
                Is.GreaterThan(pole.LongitudinalMeters));
            Assert.That(third.Row, Is.EqualTo(1));
            Assert.That(third.LongitudinalMeters,
                Is.GreaterThan(second.LongitudinalMeters));
        }

        [Test]
        public void LaunchWaitsForReactionThenRamps()
        {
            var personality = AiPersonality.For(AiArchetype.Clean);
            var club = AiDifficulty.For(AiDifficultyTier.Club);
            var delay = AiStartGridPolicy.ReactionDelaySeconds(42, 1, personality, club);
            Assert.That(delay, Is.InRange(0.10f, 0.70f));
            Assert.That(AiStartGridPolicy.LaunchThrottle01(delay - 0.05f, delay, personality),
                Is.EqualTo(0f));
            Assert.That(AiStartGridPolicy.LaunchThrottle01(delay + 0.4f, delay, personality),
                Is.InRange(0.05f, 0.95f));
            Assert.That(AiStartGridPolicy.LaunchThrottle01(delay + 3f, delay, personality),
                Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void EliteReactsFasterThanRookie()
        {
            var personality = AiPersonality.For(AiArchetype.Clean);
            var rookie = AiStartGridPolicy.ReactionDelaySeconds(
                42, 1, personality, AiDifficulty.For(AiDifficultyTier.Rookie));
            var elite = AiStartGridPolicy.ReactionDelaySeconds(
                42, 1, personality, AiDifficulty.For(AiDifficultyTier.Elite));
            Assert.That(elite, Is.LessThan(rookie));
        }

        [Test]
        public void ErraticLaunchHasWheelspinDip()
        {
            AiPersonalityProfile Make(AiArchetype archetype) =>
                new AiPersonalityProfile(archetype, 0.6f, 0.6f, 0.8f, 0.6f,
                    0.5f, 0.5f, 1f, 0.25f, 0.5f, 1f);
            var clean = Make(AiArchetype.Clean);
            var erratic = Make(AiArchetype.Erratic);
            // Mid-ramp (t = 0.5): rampSeconds for aggression 0.6 is ~0.92 s.
            var at = 0.2f + 0.46f;
            Assert.That(
                AiStartGridPolicy.LaunchThrottle01(at, 0.2f, erratic),
                Is.LessThan(AiStartGridPolicy.LaunchThrottle01(at, 0.2f, clean)));
        }

        [Test]
        public void FirstCornerBlendAndCaution()
        {
            Assert.That(AiStartGridPolicy.BlendToLine01(0f, 120f), Is.EqualTo(0f));
            Assert.That(AiStartGridPolicy.BlendToLine01(120f, 120f), Is.EqualTo(1f));
            var mid = AiStartGridPolicy.BlendToLine01(70f, 120f);
            Assert.That(mid, Is.InRange(0.05f, 0.95f));

            var clean = AiPersonality.For(AiArchetype.Clean);
            Assert.That(AiStartGridPolicy.FirstCornerThrottleCap01(
                float.PositiveInfinity, 0.8f, clean), Is.EqualTo(1f));
            Assert.That(AiStartGridPolicy.FirstCornerThrottleCap01(
                4f, 0.8f, clean), Is.LessThan(0.9f));
        }
    }
}
