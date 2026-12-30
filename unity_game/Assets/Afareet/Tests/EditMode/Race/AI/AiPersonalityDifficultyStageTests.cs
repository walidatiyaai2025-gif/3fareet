using Afareet.Race.AI;
using NUnit.Framework;

namespace Afareet.Tests.Race.AI
{
    public sealed class AiPersonalityDifficultyStageTests
    {
        [Test]
        public void ArchetypesHaveDistinctCharacters()
        {
            var clean = AiPersonality.For(AiArchetype.Clean);
            var aggressive = AiPersonality.For(AiArchetype.Aggressive);
            var erratic = AiPersonality.For(AiArchetype.Erratic);
            var defensive = AiPersonality.For(AiArchetype.Defensive);
            var lateBraker = AiPersonality.For(AiArchetype.LateBraker);

            Assert.That(aggressive.Aggression01, Is.GreaterThan(clean.Aggression01));
            Assert.That(aggressive.OvertakePatience01, Is.LessThan(clean.OvertakePatience01));
            Assert.That(erratic.Consistency01, Is.LessThan(clean.Consistency01));
            Assert.That(erratic.MistakeRateScale, Is.GreaterThan(aggressive.MistakeRateScale));
            Assert.That(defensive.Blocking01, Is.GreaterThan(aggressive.Blocking01));
            Assert.That(lateBraker.BrakingBravery01, Is.GreaterThan(aggressive.BrakingBravery01));
            Assert.That(lateBraker.LineUsage01, Is.GreaterThan(defensive.LineUsage01));
            Assert.That(clean.MistakeRateScale, Is.LessThan(defensive.MistakeRateScale));
        }

        [Test]
        public void RivalSlotsCycleArchetypesDeterministically()
        {
            Assert.That(AiPersonality.ForRivalSlot(0, 42).Archetype,
                Is.EqualTo(AiArchetype.Clean));
            Assert.That(AiPersonality.ForRivalSlot(1, 42).Archetype,
                Is.EqualTo(AiArchetype.Aggressive));
            Assert.That(AiPersonality.ForRivalSlot(2, 42).Archetype,
                Is.EqualTo(AiArchetype.Erratic));
            Assert.That(AiPersonality.ForRivalSlot(3, 42).Archetype,
                Is.EqualTo(AiArchetype.Defensive));
            Assert.That(AiPersonality.ForRivalSlot(4, 42).Archetype,
                Is.EqualTo(AiArchetype.LateBraker));
            Assert.That(AiPersonality.ForRivalSlot(5, 42).Archetype,
                Is.EqualTo(AiArchetype.Clean));

            var a = AiPersonality.ForRivalSlot(1, 42);
            var b = AiPersonality.ForRivalSlot(1, 42);
            Assert.That(a.Aggression01, Is.EqualTo(b.Aggression01));
            Assert.That(a.PreferredSide, Is.EqualTo(b.PreferredSide));

            // Jitter stays small: a jittered aggressive is still aggressive.
            Assert.That(a.Aggression01, Is.InRange(0.8f, 1f));
        }

        [Test]
        public void DifficultyTiersScaleMonotonically()
        {
            var rookie = AiDifficulty.For(AiDifficultyTier.Rookie);
            var club = AiDifficulty.For(AiDifficultyTier.Club);
            var pro = AiDifficulty.For(AiDifficultyTier.Pro);
            var elite = AiDifficulty.For(AiDifficultyTier.Elite);

            Assert.That(rookie.PaceOffset, Is.LessThan(club.PaceOffset));
            Assert.That(club.PaceOffset, Is.LessThan(pro.PaceOffset));
            Assert.That(pro.PaceOffset, Is.LessThan(elite.PaceOffset));
            Assert.That(rookie.MistakeRateScale, Is.GreaterThan(elite.MistakeRateScale));
            Assert.That(rookie.ReactionScale, Is.GreaterThan(elite.ReactionScale));
            Assert.That(rookie.RubberBandStrength01,
                Is.GreaterThan(elite.RubberBandStrength01));
            Assert.That(elite.DecisionQuality01, Is.GreaterThan(rookie.DecisionQuality01));
        }

        [Test]
        public void StageDifficultyMapsToTiers()
        {
            Assert.That(AiDifficulty.FromStageDifficulty(1),
                Is.EqualTo(AiDifficultyTier.Rookie));
            Assert.That(AiDifficulty.FromStageDifficulty(2),
                Is.EqualTo(AiDifficultyTier.Club));
            Assert.That(AiDifficulty.FromStageDifficulty(3),
                Is.EqualTo(AiDifficultyTier.Pro));
            Assert.That(AiDifficulty.FromStageDifficulty(4),
                Is.EqualTo(AiDifficultyTier.Elite));
            Assert.That(AiDifficulty.FromStageDifficulty(99),
                Is.EqualTo(AiDifficultyTier.Elite));
        }

        [Test]
        public void AllFiveStagesHaveProfilesMirroringRegistry()
        {
            Assert.That(StageAiProfile.AllStageIds.Length, Is.EqualTo(5));

            var cairo = StageAiProfile.ForStageId(StageAiProfile.CairoNightId);
            Assert.That(cairo.RivalPaceScale, Is.EqualTo(1.00f).Within(0.001f));
            Assert.That(cairo.RoadHalfWidthMeters, Is.EqualTo(7f).Within(0.001f));

            var nile = StageAiProfile.ForStageId(StageAiProfile.NileCornicheId);
            Assert.That(nile.RivalPaceScale, Is.EqualTo(1.03f).Within(0.001f));
            Assert.That(nile.TrafficDensity, Is.EqualTo(0.80f).Within(0.001f));

            var downtown = StageAiProfile.ForStageId(StageAiProfile.DowntownId);
            Assert.That(downtown.RivalPaceScale, Is.EqualTo(1.06f).Within(0.001f));
            Assert.That(downtown.ApexUsage01, Is.LessThan(nile.ApexUsage01));

            var giza = StageAiProfile.ForStageId(StageAiProfile.GizaId);
            Assert.That(giza.TrafficDensity, Is.EqualTo(0.70f).Within(0.001f));

            var ring = StageAiProfile.ForStageId(StageAiProfile.RingRoadId);
            Assert.That(ring.RivalPaceScale, Is.EqualTo(1.10f).Within(0.001f));
            Assert.That(ring.RoadHalfWidthMeters, Is.EqualTo(9f).Within(0.001f));
            Assert.That(ring.CornerSpeedBias, Is.GreaterThan(downtown.CornerSpeedBias));

            // Downtown is the most mistake-prone environment.
            Assert.That(downtown.MistakeEnvironmentScale,
                Is.GreaterThan(giza.MistakeEnvironmentScale));
        }

        [Test]
        public void UnknownStageFallsBackToCairoDefaults()
        {
            var unknown = StageAiProfile.ForStageId("not_a_stage");
            var cairo = StageAiProfile.ForStageId(StageAiProfile.CairoNightId);
            Assert.That(unknown.RoadHalfWidthMeters,
                Is.EqualTo(cairo.RoadHalfWidthMeters));
            Assert.That(unknown.RivalPaceScale, Is.EqualTo(cairo.RivalPaceScale));

            var withScale = cairo.WithPaceScale(1.10f);
            Assert.That(withScale.RivalPaceScale, Is.EqualTo(1.10f).Within(0.001f));
            Assert.That(withScale.StageId, Is.EqualTo(cairo.StageId));
        }
    }
}
