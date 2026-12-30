using Afareet.Progression;
using NUnit.Framework;

namespace Afareet.Tests.Progression
{
    /// <summary>
    /// Playtest regression: stage 2 cost 800 coins / 2 stars while a
    /// 4th-place race paid 60 coins / 0 stars. Simulations count only
    /// position pay + stage bonuses — career-node first-clear, mode,
    /// cup and daily money only shorten these paths in the real game.
    /// </summary>
    public sealed class StageEconomyPolicyTests
    {
        [Test]
        public void PositionRewardsAreMonotonicAndFloorIsPlayable()
        {
            Assert.That(StageEconomyPolicy.RaceCoinsForPosition(1), Is.EqualTo(320));
            Assert.That(StageEconomyPolicy.RaceCoinsForPosition(2), Is.EqualTo(240));
            Assert.That(StageEconomyPolicy.RaceCoinsForPosition(3), Is.EqualTo(160));
            Assert.That(StageEconomyPolicy.RaceCoinsForPosition(4), Is.EqualTo(100));
            Assert.That(StageEconomyPolicy.StarsForPosition(3), Is.EqualTo(1));
            Assert.That(StageEconomyPolicy.StarsForPosition(4), Is.EqualTo(0));
        }

        [Test]
        public void StageTwoUnlocksAfterOneGoodRaceOrTwoPoorOnes()
        {
            var nile = StageRegistry.Find(StageRegistry.NileCornicheId);
            Assert.That(nile.UnlockStars, Is.EqualTo(1));
            Assert.That(nile.UnlockCoins, Is.EqualTo(400));
            // 1st/2nd/3rd: the single star (or the coins) opens it
            // after the very first race.
            Assert.That(StageEconomyPolicy.RacesToUnlock(nile, 1), Is.EqualTo(1));
            Assert.That(StageEconomyPolicy.RacesToUnlock(nile, 2), Is.EqualTo(1));
            Assert.That(StageEconomyPolicy.RacesToUnlock(nile, 3), Is.EqualTo(1));
            // Always 4th (0 stars): first-finish bonus + two race
            // payouts reach the 400-coin early-access price.
            Assert.That(StageEconomyPolicy.RacesToUnlock(nile, 4), Is.EqualTo(2));
        }

        [Test]
        public void LaterStagesAreAspirationalButReachable()
        {
            var downtown = StageRegistry.Find(StageRegistry.DowntownId);
            var giza = StageRegistry.Find(StageRegistry.GizaId);
            var ring = StageRegistry.Find(StageRegistry.RingRoadId);
            // Winning player: a new stage roughly every race.
            Assert.That(StageEconomyPolicy.RacesToUnlock(downtown, 1),
                Is.LessThanOrEqualTo(2));
            Assert.That(StageEconomyPolicy.RacesToUnlock(giza, 1),
                Is.LessThanOrEqualTo(3));
            Assert.That(StageEconomyPolicy.RacesToUnlock(ring, 1),
                Is.LessThanOrEqualTo(4));
            // Podium player still progresses in a handful of races
            // (career/cup/daily money, excluded here, helps further).
            Assert.That(StageEconomyPolicy.RacesToUnlock(downtown, 2),
                Is.LessThanOrEqualTo(3));
            Assert.That(StageEconomyPolicy.RacesToUnlock(giza, 2),
                Is.LessThanOrEqualTo(6));
            // Even an always-last player eventually buys every stage:
            // no soft-lock, no paywall.
            foreach (var stage in StageRegistry.All)
                Assert.That(StageEconomyPolicy.RacesToUnlock(stage, 4),
                    Is.GreaterThan(0), stage.Id);
        }

        [Test]
        public void ExistingSavesAreGrandfathered()
        {
            // Old shipped gates: 2/800, 5/2000, 8/3500, 12/6000.
            // Anyone open under those (stars or purchase) stays open.
            var oldGates = new[]
            {
                (StageRegistry.NileCornicheId, 2),
                (StageRegistry.DowntownId, 5),
                (StageRegistry.GizaId, 8),
                (StageRegistry.RingRoadId, 12)
            };
            foreach (var (id, oldStars) in oldGates)
            {
                var stage = StageRegistry.Find(id);
                Assert.That(stage.UnlockStars, Is.LessThanOrEqualTo(oldStars), id);
                Assert.That(StageUnlockPolicy.IsUnlocked(
                    stage, oldStars, StageCareerState.Empty()), Is.True, id);
                var purchased = StageCareerState.Empty().WithPurchased(id);
                Assert.That(StageUnlockPolicy.IsUnlocked(
                    stage, 0, purchased), Is.True, id);
            }
        }

        [Test]
        public void StageBonusesPayOncePerMilestone()
        {
            Assert.That(StageEconomyPolicy.StageResultBonusCoins(0, 0),
                Is.EqualTo(StageEconomyPolicy.FirstFinishBonusCoins));
            Assert.That(StageEconomyPolicy.StageResultBonusCoins(0, 3),
                Is.EqualTo(StageEconomyPolicy.FirstFinishBonusCoins +
                           3 * StageEconomyPolicy.NewBestStarBonusCoins));
            Assert.That(StageEconomyPolicy.StageResultBonusCoins(5, 0),
                Is.EqualTo(0));
            Assert.That(StageEconomyPolicy.StageResultBonusCoins(5, 1),
                Is.EqualTo(StageEconomyPolicy.NewBestStarBonusCoins));
            // Claim ids differ per milestone, so the ledger can never
            // double-pay the same bonus or block a later improvement.
            var first = StageEconomyPolicy.StageBonusClaimId("nile_corniche", 0, 1, 1);
            var improved = StageEconomyPolicy.StageBonusClaimId("nile_corniche", 3, 1, 2);
            Assert.That(first, Is.Not.EqualTo(improved));
        }
    }
}
