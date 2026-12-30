using System;
using Afareet.CareerRuntime.Modes;
using Afareet.Progression;
using Afareet.Race;
using NUnit.Framework;

namespace Afareet.Tests.CareerRuntime
{
    public sealed class ModesRulesTests
    {
        [Test]
        public void Catalog_HasFiveModesAvailableOnAllFiveStages()
        {
            Assert.That(RaceModeCatalog.All.Count, Is.EqualTo(5));
            Assert.That(StageRegistry.All.Count, Is.EqualTo(5));
            foreach (var mode in RaceModeCatalog.All)
            foreach (var stage in StageRegistry.All)
                Assert.That(RaceModeCatalog.IsAvailableOn(mode, stage), Is.True);
            Assert.That(RaceModeCatalog.FindOrDefault("bogus").Key,
                Is.EqualTo(RaceModeCatalog.SprintKey));
        }

        [Test]
        public void ModeShapes_MatchDesign()
        {
            Assert.That(RaceModeCatalog.Find(RaceModeCatalog.SprintKey).Laps, Is.EqualTo(1));
            Assert.That(RaceModeCatalog.Find(RaceModeCatalog.CircuitKey).Laps, Is.EqualTo(3));
            Assert.That(RaceModeCatalog.Find(RaceModeCatalog.TimeTrialKey).RivalCount, Is.EqualTo(0));
            Assert.That(RaceModeCatalog.Find(RaceModeCatalog.DriftKey).RivalCount, Is.EqualTo(0));
            Assert.That(RaceModeCatalog.Find(RaceModeCatalog.EliminationKey).RivalCount, Is.EqualTo(3));
        }

        [Test]
        public void TimeTrial_MedalsMapToPositions()
        {
            Assert.That(ModeRaceRules.TimeTrialPosition(90f, 100f), Is.EqualTo(1));
            Assert.That(ModeRaceRules.TimeTrialPosition(110f, 100f), Is.EqualTo(2));
            Assert.That(ModeRaceRules.TimeTrialPosition(130f, 100f), Is.EqualTo(3));
            Assert.That(ModeRaceRules.TimeTrialPosition(200f, 100f), Is.EqualTo(4));
            // Harder stage = more generous par for the same route.
            Assert.That(ModeRaceRules.ParTimeSeconds(1000f, 5),
                Is.GreaterThan(ModeRaceRules.ParTimeSeconds(1000f, 1)));
        }

        [Test]
        public void Drift_ScoreAndPositions()
        {
            Assert.That(ModeRaceRules.DriftScoreTick(80f, 0f, 1f), Is.GreaterThan(0f));
            Assert.That(ModeRaceRules.DriftScoreTick(10f, 0f, 1f), Is.EqualTo(0f));
            // Held drift chains up to 3x.
            Assert.That(ModeRaceRules.DriftScoreTick(80f, 10f, 1f),
                Is.EqualTo(ModeRaceRules.DriftScoreTick(80f, 0f, 1f) * 3f).Within(0.01f));
            var target = ModeRaceRules.DriftTargetScore(800f, 3);
            Assert.That(ModeRaceRules.DriftPosition(target, target), Is.EqualTo(1));
            Assert.That(ModeRaceRules.DriftPosition(target * .7f, target), Is.EqualTo(2));
            Assert.That(ModeRaceRules.DriftPosition(target * .45f, target), Is.EqualTo(3));
            Assert.That(ModeRaceRules.DriftPosition(0f, target), Is.EqualTo(4));
        }

        [Test]
        public void Elimination_PicksWorstAliveRacer()
        {
            var positions = new[] { 2, 1, 4, 3 };
            var alive = new[] { true, true, true, true };
            Assert.That(ModeRaceRules.EliminationVictimIndex(positions, alive),
                Is.EqualTo(2));
            alive[2] = false;
            Assert.That(ModeRaceRules.EliminationVictimIndex(positions, alive),
                Is.EqualTo(3));
            // Player last -> player is the victim.
            Assert.That(ModeRaceRules.EliminationVictimIndex(
                new[] { 4, 1, 2, 3 }, new[] { true, true, true, true }),
                Is.EqualTo(0));
            // One alive -> nothing to eliminate.
            Assert.That(ModeRaceRules.EliminationVictimIndex(
                positions, new[] { true, false, false, false }),
                Is.EqualTo(-1));
        }

        [Test]
        public void Economy_SprintOnStageOnePaysNoBonus_LongModesPayMore()
        {
            var sprint = RaceModeCatalog.Find(RaceModeCatalog.SprintKey);
            var circuit = RaceModeCatalog.Find(RaceModeCatalog.CircuitKey);
            var cairo = StageRegistry.Find(StageRegistry.CairoNightId);
            var ring = StageRegistry.Find(StageRegistry.RingRoadId);
            Assert.That(ModeRaceRules.ModeBonusCoins(sprint, cairo, 1), Is.EqualTo(0));
            var circuitWin = ModeRaceRules.ModeBonusCoins(circuit, ring, 1);
            Assert.That(circuitWin, Is.GreaterThan(150));
            // Bonus is monotonic in position (better finish, more coins).
            Assert.That(ModeRaceRules.ModeBonusCoins(circuit, ring, 1),
                Is.GreaterThan(ModeRaceRules.ModeBonusCoins(circuit, ring, 4)));
            Assert.That(ModeRaceRules.ModeBonusSpirit(circuit, 1), Is.EqualTo(2));
            Assert.That(ModeRaceRules.ModeBonusSpirit(sprint, 1), Is.EqualTo(0));
        }

        [Test]
        public void Garage_FirstUpgradeAffordableInOneWin_MaxIsLongTermSink()
        {
            foreach (var track in GarageCatalog.Tracks)
            {
                Assert.That(GarageCatalog.NextLevelCost(track, 0),
                    Is.LessThanOrEqualTo(300), track.ToString());
                Assert.That(GarageCatalog.NextLevelCost(track, GarageCatalog.MaxLevel),
                    Is.EqualTo(-1));
                // Costs strictly increase per level.
                for (var level = 1; level < GarageCatalog.MaxLevel; level++)
                    Assert.That(GarageCatalog.NextLevelCost(track, level),
                        Is.GreaterThan(GarageCatalog.NextLevelCost(track, level - 1)));
            }
            var stock = GarageEffects.FromLevels(0, 0, 0, 0);
            Assert.That(stock.AccelerationScale, Is.EqualTo(1f));
            var maxed = GarageEffects.FromLevels(5, 5, 5, 5);
            Assert.That(maxed.AccelerationScale, Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(maxed.MaxSpeedScale, Is.EqualTo(1.125f).Within(0.001f));
            Assert.That(maxed.GripScale, Is.GreaterThan(1.2f));
            Assert.That(maxed.NitroConsumptionScale, Is.LessThan(1f));
            // Out-of-range levels clamp instead of exploding.
            Assert.That(GarageEffects.FromLevels(99, 0, 0, 0).AccelerationScale,
                Is.EqualTo(1.2f).Within(0.001f));
        }

        [Test]
        public void Paints_DefaultFree_PricesIncrease()
        {
            Assert.That(PaintCatalog.All.Count, Is.EqualTo(8));
            Assert.That(PaintCatalog.Default.PriceCoins, Is.EqualTo(0));
            for (var i = 1; i < PaintCatalog.All.Count; i++)
                Assert.That(PaintCatalog.All[i].PriceCoins,
                    Is.GreaterThanOrEqualTo(PaintCatalog.All[i - 1].PriceCoins));
        }

        [Test]
        public void Cups_ValidStagesModesAndPoints()
        {
            Assert.That(ChampionshipCatalog.All.Count, Is.EqualTo(3));
            foreach (var cup in ChampionshipCatalog.All)
            {
                Assert.That(cup.Races.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(cup.CompletionCoins, Is.GreaterThan(0));
                foreach (var race in cup.Races)
                {
                    Assert.That(StageRegistry.Find(race.StageId), Is.Not.Null, race.StageId);
                    Assert.That(RaceModeCatalog.Find(race.ModeKey), Is.Not.Null, race.ModeKey);
                }
            }
            Assert.That(ChampionshipCatalog.PointsForPosition(1), Is.EqualTo(10));
            Assert.That(ChampionshipCatalog.PointsForPosition(4), Is.EqualTo(2));
        }

        [Test]
        public void Daily_RotatesThroughAllCombos_RewardScalesWithStreak()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            var start = new DateTime(2026, 12, 29);
            for (var i = 0; i < 25; i++)
            {
                DailyEventRules.EventForDate(start.AddDays(i), out var stage, out var mode);
                seen.Add(stage.Id + ":" + mode.Key);
            }
            Assert.That(seen.Count, Is.EqualTo(25));
            // Same date -> same event.
            DailyEventRules.EventForDate(start, out var s1, out var m1);
            DailyEventRules.EventForDate(start, out var s2, out var m2);
            Assert.That(s1.Id, Is.EqualTo(s2.Id));
            Assert.That(m1.Key, Is.EqualTo(m2.Key));
            Assert.That(DailyEventRules.RewardCoinsForStreak(1), Is.EqualTo(250));
            Assert.That(DailyEventRules.RewardCoinsForStreak(7), Is.EqualTo(550));
            Assert.That(DailyEventRules.RewardCoinsForStreak(99), Is.EqualTo(550));
        }

        [Test]
        public void MultiLapState_FinishesOnlyAfterAllLaps()
        {
            var state = new OneLapRaceState(4, totalLaps: 3);
            state.StartRace();
            for (var lap = 1; lap <= 3; lap++)
            {
                foreach (var checkpoint in new[] { 1, 2, 3, 0 })
                {
                    var finished = state.NotifyAcceptedCheckpoint(checkpoint);
                    if (lap < 3 || checkpoint != 0)
                        Assert.That(finished, Is.False, $"lap {lap} cp {checkpoint}");
                    else
                        Assert.That(finished, Is.True);
                }
                Assert.That(state.CompletedLaps, Is.EqualTo(lap));
            }
            Assert.That(state.IsFinished, Is.True);
        }

        [Test]
        public void OneLapState_DefaultUnchanged()
        {
            var state = new OneLapRaceState(4);
            state.StartRace();
            Assert.That(state.NotifyAcceptedCheckpoint(1), Is.False);
            Assert.That(state.NotifyAcceptedCheckpoint(2), Is.False);
            Assert.That(state.NotifyAcceptedCheckpoint(3), Is.False);
            Assert.That(state.NotifyAcceptedCheckpoint(0), Is.True);
            Assert.That(state.CompletedLaps, Is.EqualTo(1));
        }
    }
}
