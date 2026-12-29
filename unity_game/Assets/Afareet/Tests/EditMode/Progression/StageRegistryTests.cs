using System.Collections.Generic;
using Afareet.Progression;
using NUnit.Framework;

namespace Afareet.Tests.Progression
{
    public sealed class StageRegistryTests
    {
        [Test]
        public void Registry_HasFiveStagesInPlayOrderWithUniqueIds()
        {
            Assert.That(StageRegistry.All.Count, Is.EqualTo(5));
            Assert.That(StageRegistry.All[0].Id, Is.EqualTo(StageRegistry.CairoNightId));
            Assert.That(StageRegistry.All[1].Id, Is.EqualTo(StageRegistry.NileCornicheId));
            Assert.That(StageRegistry.All[2].Id, Is.EqualTo(StageRegistry.DowntownId));
            Assert.That(StageRegistry.All[3].Id, Is.EqualTo(StageRegistry.GizaId));
            Assert.That(StageRegistry.All[4].Id, Is.EqualTo(StageRegistry.RingRoadId));

            var ids = new HashSet<string>();
            foreach (var stage in StageRegistry.All)
            {
                Assert.That(ids.Add(stage.Id), Is.True, "duplicate id " + stage.Id);
                Assert.That(stage.ArabicName, Is.Not.Empty);
                Assert.That(stage.EnglishName, Is.Not.Empty);
                Assert.That(stage.BuilderTypeName, Is.Not.Empty);
                Assert.That(stage.PreviewRoute.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(stage.Difficulty, Is.InRange(1, 5));
            }
        }

        [Test]
        public void Registry_DifficultiesMatchDesign()
        {
            Assert.That(StageRegistry.Find(StageRegistry.NileCornicheId).Difficulty,
                Is.EqualTo(2));
            Assert.That(StageRegistry.Find(StageRegistry.DowntownId).Difficulty,
                Is.EqualTo(3));
            Assert.That(StageRegistry.Find(StageRegistry.GizaId).Difficulty,
                Is.EqualTo(3));
            Assert.That(StageRegistry.Find(StageRegistry.RingRoadId).Difficulty,
                Is.EqualTo(4));
        }

        [Test]
        public void Registry_GatesAndScalesIncreaseWithStageOrder()
        {
            for (var i = 1; i < StageRegistry.All.Count; i++)
            {
                var previous = StageRegistry.All[i - 1];
                var current = StageRegistry.All[i];
                Assert.That(current.UnlockStars,
                    Is.GreaterThan(previous.UnlockStars));
                Assert.That(current.UnlockCoins,
                    Is.GreaterThan(previous.UnlockCoins));
                Assert.That(current.RivalPaceScale,
                    Is.GreaterThanOrEqualTo(previous.RivalPaceScale));
            }
            // Hardest stage is denser than the quietest (Giza).
            Assert.That(
                StageRegistry.Find(StageRegistry.RingRoadId).TrafficDensity,
                Is.GreaterThan(
                    StageRegistry.Find(StageRegistry.GizaId).TrafficDensity));
        }

        [Test]
        public void Find_UnknownIdReturnsNullAndDefaultFallsBackToStageOne()
        {
            Assert.That(StageRegistry.Find("nope"), Is.Null);
            Assert.That(StageRegistry.Find(null), Is.Null);
            Assert.That(StageRegistry.FindOrDefault("nope").Id,
                Is.EqualTo(StageRegistry.CairoNightId));
            Assert.That(StageRegistry.IndexOf("nope"), Is.EqualTo(-1));
        }

        [Test]
        public void Unlock_StageOneAlwaysOpen()
        {
            var stage = StageRegistry.Default;
            Assert.That(StageUnlockPolicy.IsUnlocked(stage, 0, null), Is.True);
            Assert.That(
                StageUnlockPolicy.IsUnlocked(stage, 0, StageCareerState.Empty()),
                Is.True);
        }

        [Test]
        public void Unlock_StarGateOpensAtThreshold()
        {
            var nile = StageRegistry.Find(StageRegistry.NileCornicheId);
            var state = StageCareerState.Empty();
            Assert.That(
                StageUnlockPolicy.IsUnlocked(nile, nile.UnlockStars - 1, state),
                Is.False);
            Assert.That(
                StageUnlockPolicy.IsUnlocked(nile, nile.UnlockStars, state),
                Is.True);
            Assert.That(
                StageUnlockPolicy.MissingStars(nile, nile.UnlockStars - 1),
                Is.EqualTo(1));
            Assert.That(
                StageUnlockPolicy.MissingStars(nile, nile.UnlockStars + 5),
                Is.EqualTo(0));
        }

        [Test]
        public void Unlock_PurchaseOpensEarlyAndCannotRebuy()
        {
            var ring = StageRegistry.Find(StageRegistry.RingRoadId);
            var state = StageCareerState.Empty();
            Assert.That(
                StageUnlockPolicy.CanPurchase(ring, 0, ring.UnlockCoins - 1, state),
                Is.False);
            Assert.That(
                StageUnlockPolicy.CanPurchase(ring, 0, ring.UnlockCoins, state),
                Is.True);

            state = state.WithPurchased(ring.Id);
            Assert.That(StageUnlockPolicy.IsUnlocked(ring, 0, state), Is.True);
            Assert.That(
                StageUnlockPolicy.CanPurchase(ring, 0, ring.UnlockCoins * 2, state),
                Is.False);
        }

        [Test]
        public void TotalStarsForUnlock_TakesBetterLedgerNotSum()
        {
            var state = StageCareerState.Empty()
                .RecordResult(StageRegistry.CairoNightId, 1, 3, out _)
                .RecordResult(StageRegistry.NileCornicheId, 2, 2, out _);
            Assert.That(state.TotalBestStars, Is.EqualTo(5));
            // Career ledger 4 vs stage ledger 5: max, not 9.
            Assert.That(StageUnlockPolicy.TotalStarsForUnlock(4, state),
                Is.EqualTo(5));
            Assert.That(StageUnlockPolicy.TotalStarsForUnlock(9, state),
                Is.EqualTo(9));
            Assert.That(StageUnlockPolicy.TotalStarsForUnlock(-3, null),
                Is.EqualTo(0));
        }

        [Test]
        public void RecordResult_KeepsBestStarsAndPositionCountsRuns()
        {
            var state = StageCareerState.Empty()
                .RecordResult(StageRegistry.DowntownId, 3, 1, out var firstNew);
            Assert.That(firstNew, Is.EqualTo(1));
            Assert.That(state.BestStarsFor(StageRegistry.DowntownId), Is.EqualTo(1));
            Assert.That(state.BestPositionFor(StageRegistry.DowntownId), Is.EqualTo(3));

            state = state.RecordResult(StageRegistry.DowntownId, 4, 0, out var worseNew);
            Assert.That(worseNew, Is.EqualTo(0));
            Assert.That(state.BestStarsFor(StageRegistry.DowntownId), Is.EqualTo(1));
            Assert.That(state.BestPositionFor(StageRegistry.DowntownId), Is.EqualTo(3));
            Assert.That(state.RunsFor(StageRegistry.DowntownId), Is.EqualTo(2));

            state = state.RecordResult(StageRegistry.DowntownId, 1, 3, out var bestNew);
            Assert.That(bestNew, Is.EqualTo(2));
            Assert.That(state.BestStarsFor(StageRegistry.DowntownId), Is.EqualTo(3));
            Assert.That(state.BestPositionFor(StageRegistry.DowntownId), Is.EqualTo(1));
        }

        [Test]
        public void RecordResult_UnknownStageAndClampingAreSafe()
        {
            var state = StageCareerState.Empty()
                .RecordResult("nope", 1, 3, out var newStars);
            Assert.That(newStars, Is.EqualTo(0));
            Assert.That(state.TotalBestStars, Is.EqualTo(0));

            state = state.RecordResult(StageRegistry.GizaId, 1, 99, out _);
            Assert.That(state.BestStarsFor(StageRegistry.GizaId), Is.EqualTo(3));
        }

        [Test]
        public void Codec_RoundTripsSelectionPurchasesAndResults()
        {
            var state = StageCareerState.Empty()
                .WithSelectedStage(StageRegistry.GizaId)
                .WithPurchased(StageRegistry.NileCornicheId)
                .RecordResult(StageRegistry.CairoNightId, 1, 3, out _)
                .RecordResult(StageRegistry.GizaId, 2, 2, out _);

            var decoded = StageCareerCodec.Decode(StageCareerCodec.Encode(state));
            Assert.That(decoded.SelectedStageId, Is.EqualTo(StageRegistry.GizaId));
            Assert.That(decoded.HasPurchased(StageRegistry.NileCornicheId), Is.True);
            Assert.That(decoded.BestStarsFor(StageRegistry.CairoNightId), Is.EqualTo(3));
            Assert.That(decoded.BestPositionFor(StageRegistry.GizaId), Is.EqualTo(2));
            Assert.That(decoded.RunsFor(StageRegistry.GizaId), Is.EqualTo(1));
            Assert.That(decoded.TotalBestStars, Is.EqualTo(5));
        }

        [Test]
        public void Codec_ToleratesEmptyUnknownAndMalformedData()
        {
            Assert.That(StageCareerCodec.Decode(null).SelectedStageId,
                Is.EqualTo(StageRegistry.CairoNightId));
            Assert.That(StageCareerCodec.Decode(string.Empty).TotalBestStars,
                Is.EqualTo(0));

            // Forward compatibility: unknown keys/ids and junk entries are
            // skipped, known data survives.
            var decoded = StageCareerCodec.Decode(
                "v1;future=xyz;selected=downtown;purchased=ring_road,ghost_stage;" +
                "stars=downtown:2,ghost:3,broken,pos=downtown:x;runs=downtown:4;junk");
            Assert.That(decoded.SelectedStageId, Is.EqualTo(StageRegistry.DowntownId));
            Assert.That(decoded.HasPurchased(StageRegistry.RingRoadId), Is.True);
            Assert.That(decoded.HasPurchased("ghost_stage"), Is.False);
            Assert.That(decoded.BestStarsFor(StageRegistry.DowntownId), Is.EqualTo(2));
            Assert.That(decoded.BestPositionFor(StageRegistry.DowntownId), Is.EqualTo(0));
            Assert.That(decoded.RunsFor(StageRegistry.DowntownId), Is.EqualTo(4));
        }

        [Test]
        public void Codec_InvalidSelectionFallsBackToStageOne()
        {
            var decoded = StageCareerCodec.Decode("v1;selected=atlantis");
            Assert.That(decoded.SelectedStageId, Is.EqualTo(StageRegistry.CairoNightId));
        }

        [Test]
        public void BuilderResolver_MissingBuilderFailsSoftly()
        {
            // Stage builders live in the World assembly; from the pure
            // Progression test assembly they may not be loaded. Either way
            // resolution must never throw, and a bogus definition fails.
            var bogus = new StageDefinition(
                "bogus", "x", "Bogus", 1, 0, 0, 1f, 1f,
                "Afareet.World.Stages.NoSuchStageBuilder", null);
            Assert.That(
                StageBuilderResolver.TryBuildTrack(
                    bogus, null, out var track, out var reason),
                Is.False);
            Assert.That(track, Is.Null);
            Assert.That(reason, Is.Not.Null.And.Not.Empty);
            Assert.That(StageBuilderResolver.TryGetPreviewRoute(bogus), Is.Null);
        }
    }
}
