using Afareet.CareerRuntime;
using Afareet.Progression;
using NUnit.Framework;

namespace Afareet.Tests.CareerRuntime
{
    public sealed class PlayerProfileStorePolicyTests
    {
        [Test]
        public void SelectDefinition_StartsAtFirstNode()
        {
            var definitions = ChapterOneCareerEventContent.CreateDefinitions();
            var selected = PlayerProfileStore.SelectDefinition(
                definitions, CareerProgress.Empty());
            Assert.That(selected.Node.Id, Is.EqualTo(definitions[0].Node.Id));
        }

        [Test]
        public void SelectDefinition_LowStarClearReplaysInsteadOfSoftLocking()
        {
            var definitions = ChapterOneCareerEventContent.CreateDefinitions();
            var service = new CareerProgressionService();
            // Clear node 1 with 1 star: node 2 needs 2, so the only way
            // forward is replaying node 1 for a better star count.
            var progress = service.CompleteNode(
                CareerProgress.Empty(), definitions[0].Node.Id, 1);
            var selected = PlayerProfileStore.SelectDefinition(definitions, progress);
            Assert.That(selected.Node.Id, Is.EqualTo(definitions[0].Node.Id));

            progress = service.CompleteNode(progress, definitions[0].Node.Id, 3);
            selected = PlayerProfileStore.SelectDefinition(definitions, progress);
            Assert.That(selected.Node.Id, Is.EqualTo(definitions[1].Node.Id));
        }

        [Test]
        public void SelectDefinition_ClearedChapterReplaysBoss()
        {
            var definitions = ChapterOneCareerEventContent.CreateDefinitions();
            var service = new CareerProgressionService();
            var progress = CareerProgress.Empty();
            foreach (var definition in definitions)
                progress = service.CompleteNode(progress, definition.Node.Id, 3);
            var selected = PlayerProfileStore.SelectDefinition(definitions, progress);
            Assert.That(
                selected.Node.Id,
                Is.EqualTo(definitions[definitions.Count - 1].Node.Id));
        }

        [Test]
        public void PositionRewardsAreMonotonic()
        {
            Assert.That(PlayerProfileStore.StarsForPosition(1), Is.EqualTo(3));
            Assert.That(PlayerProfileStore.StarsForPosition(4), Is.EqualTo(0));
            Assert.That(
                PlayerProfileStore.RaceCoinsForPosition(1),
                Is.GreaterThan(PlayerProfileStore.RaceCoinsForPosition(4)));
            Assert.That(
                PlayerProfileStore.RaceSpiritForPosition(1),
                Is.GreaterThan(PlayerProfileStore.RaceSpiritForPosition(4)));
        }
    }
}
