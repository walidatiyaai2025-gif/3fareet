using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    public sealed class AudioMixPolicyTests
    {
        [Test]
        public void ContractHoldsAcrossSpeedAndThrottleRange()
        {
            Assert.That(AudioMixPolicy.ValidateContract(), Is.True);
        }

        [Test]
        public void RpmDropsOnUpshiftInsteadOfTrackingRawSpeed()
        {
            var topOfFirst = AudioMixPolicy.Engine(44f, 1f, false, true);
            var bottomOfSecond = AudioMixPolicy.Engine(47f, 1f, false, true);
            Assert.That(topOfFirst.Gear, Is.EqualTo(1));
            Assert.That(bottomOfSecond.Gear, Is.EqualTo(2));
            Assert.That(bottomOfSecond.Rpm01, Is.LessThan(topOfFirst.Rpm01));
        }

        [Test]
        public void StationaryCarIdlesAndFreeRevsWithThrottle()
        {
            var idle = AudioMixPolicy.Engine(0f, 0f, false, true);
            var revving = AudioMixPolicy.Engine(0f, 1f, false, true);
            Assert.That(idle.Rpm01, Is.LessThan(0.25f));
            Assert.That(revving.Rpm01, Is.GreaterThan(idle.Rpm01 + 0.3f));
        }

        [Test]
        public void ReverseRpmIsCapped()
        {
            var reverse = AudioMixPolicy.Engine(-60f, 1f, false, true);
            Assert.That(reverse.Rpm01, Is.LessThanOrEqualTo(0.55f));
        }

        [Test]
        public void RivalEngineBudgetIsBelowPlayerBudget()
        {
            var player = AudioMixPolicy.Engine(150f, 1f, true, true);
            var rival = AudioMixPolicy.Engine(150f, 1f, true, false);
            var playerSum = player.TotalGain;
            var rivalSum = rival.TotalGain;
            Assert.That(rivalSum, Is.LessThan(playerSum));
            Assert.That(playerSum, Is.LessThanOrEqualTo(AudioMixPolicy.MaxEngineGainSum));
        }

        [Test]
        public void DriftGainScalesWithSpeedAndSteerAndIsSilentWhenNotDrifting()
        {
            Assert.That(AudioMixPolicy.DriftGain(false, 120f, 1f, true), Is.EqualTo(0f));
            var gentle = AudioMixPolicy.DriftGain(true, 40f, 0.2f, true);
            var aggressive = AudioMixPolicy.DriftGain(true, 140f, 1f, true);
            Assert.That(aggressive, Is.GreaterThan(gentle));
        }

        [Test]
        public void HarderImpactIsLouderLowerAndDucksMusicMore()
        {
            var soft = AudioMixPolicy.Impact(6f);
            var hard = AudioMixPolicy.Impact(28f);
            Assert.That(hard.Gain, Is.GreaterThan(soft.Gain));
            Assert.That(hard.Pitch, Is.LessThan(soft.Pitch));
            Assert.That(hard.Duck01, Is.GreaterThan(soft.Duck01));
            Assert.That(hard.CooldownSeconds, Is.GreaterThan(soft.CooldownSeconds));
        }

        [Test]
        public void DuckAttacksFasterThanItReleases()
        {
            var attacked = AudioMixPolicy.StepDuck(0f, 1f, 0.05f);
            var released = AudioMixPolicy.StepDuck(1f, 0f, 0.05f);
            Assert.That(attacked, Is.GreaterThan(1f - released));
        }

        [Test]
        public void MusicGainAppliesSettingsAndDucking()
        {
            var full = AudioMixPolicy.MusicGain(0.34f, 1f, 1f, 0f);
            var ducked = AudioMixPolicy.MusicGain(0.34f, 1f, 1f, 1f);
            var muted = AudioMixPolicy.MusicGain(0.34f, 0f, 1f, 0f);
            Assert.That(full, Is.EqualTo(0.34f).Within(0.0001f));
            Assert.That(ducked, Is.LessThan(full * 0.5f));
            Assert.That(muted, Is.EqualTo(0f));
        }

        [Test]
        public void VolumeClampRejectsNonFiniteValues()
        {
            Assert.That(AudioMixPolicy.ClampVolume(float.NaN, 0.8f), Is.EqualTo(0.8f));
            Assert.That(AudioMixPolicy.ClampVolume(2f, 0.8f), Is.EqualTo(1f));
            Assert.That(AudioMixPolicy.ClampVolume(-1f, 0.8f), Is.EqualTo(0f));
        }

        [Test]
        public void PlayerVoiceOutranksRivalsAndFarRivalsAreCulled()
        {
            Assert.That(
                AudioMixPolicy.SourcePriority(true, 0f),
                Is.LessThan(AudioMixPolicy.SourcePriority(false, 5f)));
            Assert.That(
                AudioMixPolicy.SourcePriority(false, 5f),
                Is.LessThan(AudioMixPolicy.SourcePriority(false, 50f)));
            Assert.That(AudioMixPolicy.RivalVoiceAudible(20f), Is.True);
            Assert.That(AudioMixPolicy.RivalVoiceAudible(80f), Is.False);
        }

        // ---- AAA audio wave ----

        [Test]
        public void AaaContractHolds()
        {
            Assert.That(AudioMixPolicy.ValidateAaaContract(), Is.True);
        }

        [Test]
        public void IdleLayerOwnsStationaryAndVanishesAtSpeed()
        {
            var idle = AudioMixPolicy.Engine(0f, 0f, false, true);
            var fast = AudioMixPolicy.Engine(200f, 1f, false, true);
            Assert.That(idle.IdleGain, Is.GreaterThan(idle.HighGain));
            Assert.That(idle.IdleGain, Is.GreaterThan(0.08f));
            Assert.That(fast.IdleGain, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(fast.HighGain, Is.GreaterThan(fast.LowGain));
        }

        [Test]
        public void LoadLayerIsThrottleGrowlAndSilentOnCoast()
        {
            var coasting = AudioMixPolicy.Engine(120f, 0f, false, true);
            var accelerating = AudioMixPolicy.Engine(120f, 1f, false, true);
            Assert.That(coasting.LoadGain, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(accelerating.LoadGain, Is.GreaterThan(0.05f));
            Assert.That(accelerating.TotalGain,
                Is.LessThanOrEqualTo(AudioMixPolicy.MaxEngineGainSum + 0.0001f));
        }

        [Test]
        public void NitroLayerExistsOnlyWhileBoosting()
        {
            var cruising = AudioMixPolicy.Engine(180f, 1f, false, true);
            var boosting = AudioMixPolicy.Engine(180f, 1f, true, true);
            Assert.That(cruising.NitroGain, Is.EqualTo(0f));
            Assert.That(boosting.NitroGain, Is.GreaterThan(0.04f));
            Assert.That(boosting.TotalGain,
                Is.LessThanOrEqualTo(AudioMixPolicy.MaxEngineGainSum + 0.0001f));
        }

        [Test]
        public void WindIsPlayerOnlyAndGrowsWithSpeed()
        {
            Assert.That(AudioMixPolicy.WindGain(30f, false, true), Is.EqualTo(0f));
            Assert.That(AudioMixPolicy.WindGain(220f, false, false), Is.EqualTo(0f));
            var town = AudioMixPolicy.WindGain(90f, false, true);
            var top = AudioMixPolicy.WindGain(220f, true, true);
            Assert.That(top, Is.GreaterThan(town * 2f));
            Assert.That(AudioMixPolicy.WindPitch(220f),
                Is.GreaterThan(AudioMixPolicy.WindPitch(60f)));
        }

        [Test]
        public void SkidCoversDriftBrakingAndLoadedCornering()
        {
            var drift = AudioMixPolicy.SkidGain(true, 120f, 0.8f, false, true);
            var braking = AudioMixPolicy.SkidGain(false, 140f, 0f, true, true);
            var cornering = AudioMixPolicy.SkidGain(false, 150f, 1f, false, true);
            var cruising = AudioMixPolicy.SkidGain(false, 90f, 0.2f, false, true);
            Assert.That(drift, Is.GreaterThan(braking));
            Assert.That(braking, Is.GreaterThan(0f));
            Assert.That(cornering, Is.GreaterThan(0f));
            Assert.That(cruising, Is.EqualTo(0f));
        }

        [Test]
        public void ScrapeScalesWithSlideSeverity()
        {
            var gentle = AudioMixPolicy.Scrape(8f, true);
            var violent = AudioMixPolicy.Scrape(27f, true);
            Assert.That(AudioMixPolicy.Scrape(4f, true).Gain, Is.EqualTo(0f));
            Assert.That(violent.Gain, Is.GreaterThan(gentle.Gain));
            Assert.That(violent.Pitch, Is.GreaterThan(gentle.Pitch));
        }

        [Test]
        public void PassByFiresOnCloseFastCrossingWithCorrectPan()
        {
            var right = AudioMixPolicy.PassBy(6f, -2f, 4f, 80f);
            var left = AudioMixPolicy.PassBy(-6f, 2f, -4f, 80f);
            Assert.That(right.Trigger, Is.True);
            Assert.That(right.Pan, Is.GreaterThan(0f));
            Assert.That(left.Trigger, Is.True);
            Assert.That(left.Pan, Is.LessThan(0f));
            // No crossing, too far away, or too slow: silent.
            Assert.That(AudioMixPolicy.PassBy(6f, 3f, 4f, 80f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.PassBy(6f, -2f, 20f, 80f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.PassBy(6f, -2f, 4f, 10f).Trigger, Is.False);
            var faster = AudioMixPolicy.PassBy(6f, -2f, 4f, 140f);
            Assert.That(faster.Gain, Is.GreaterThan(right.Gain));
            Assert.That(faster.Pitch, Is.GreaterThan(right.Pitch));
        }

        [Test]
        public void MusicIntensityFollowsRaceStateToFinalPush()
        {
            var menu = AudioMixPolicy.MusicIntensity(false, false, false, 0f, 1);
            var countdown = AudioMixPolicy.MusicIntensity(false, true, false, 0f, 1);
            var earlyRace = AudioMixPolicy.MusicIntensity(true, false, false, 0.2f, 1);
            var finalPush = AudioMixPolicy.MusicIntensity(true, false, false, 0.92f, 1);
            var chasing = AudioMixPolicy.MusicIntensity(true, false, false, 0.92f, 3);
            var results = AudioMixPolicy.MusicIntensity(false, false, true, 1f, 1);
            Assert.That(menu, Is.LessThan(countdown));
            Assert.That(countdown, Is.LessThan(earlyRace));
            Assert.That(finalPush, Is.GreaterThan(0.8f));
            Assert.That(chasing, Is.GreaterThan(finalPush));
            Assert.That(results, Is.LessThan(earlyRace));
        }

        [Test]
        public void MusicLayersCrossfadeWithinBudget()
        {
            var calm = AudioMixPolicy.MusicLayers(0.1f);
            var race = AudioMixPolicy.MusicLayers(0.6f);
            var final = AudioMixPolicy.MusicLayers(1f);
            Assert.That(calm.CalmGain, Is.GreaterThan(calm.RaceGain));
            Assert.That(race.RaceGain, Is.GreaterThan(race.CalmGain));
            Assert.That(final.FinalGain, Is.GreaterThan(final.RaceGain));
            Assert.That(final.TotalGain,
                Is.LessThanOrEqualTo(AudioMixPolicy.MaxMusicLayerSum + 0.0001f));
        }

        [Test]
        public void EngineSidechainDucksMusicUnderLoad()
        {
            var idleDuck = AudioMixPolicy.EngineDuck(0.16f, 0f, false);
            var fullDuck = AudioMixPolicy.EngineDuck(1f, 1f, true);
            Assert.That(fullDuck, Is.GreaterThan(idleDuck));
            Assert.That(fullDuck, Is.LessThanOrEqualTo(0.55f));
            var open = AudioMixPolicy.MusicGainLayered(0.34f, 1f, 1f, 0f, 0f);
            var ducked = AudioMixPolicy.MusicGainLayered(0.34f, 1f, 1f, 0f, fullDuck);
            Assert.That(ducked, Is.LessThan(open * 0.8f));
        }

        [Test]
        public void StageIdsMapToDistinctAmbienceIdentities()
        {
            Assert.That(AudioMixPolicy.AmbienceForStageId("nile_corniche"),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.NileCorniche));
            Assert.That(AudioMixPolicy.AmbienceForStageId("downtown"),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.Downtown));
            Assert.That(AudioMixPolicy.AmbienceForStageId("giza"),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.Giza));
            Assert.That(AudioMixPolicy.AmbienceForStageId("ring_road"),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.RingRoad));
            Assert.That(AudioMixPolicy.AmbienceForStageId(null),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.Generic));
            Assert.That(AudioMixPolicy.AmbienceForStageId("unknown_stage"),
                Is.EqualTo(AudioMixPolicy.StageAmbienceKind.Generic));

            var downtown = AudioMixPolicy.Ambience(AudioMixPolicy.StageAmbienceKind.Downtown, 0f);
            var giza = AudioMixPolicy.Ambience(AudioMixPolicy.StageAmbienceKind.Giza, 0f);
            Assert.That(downtown.BedGain, Is.Not.EqualTo(giza.BedGain));
            // Speed masks ambience but never silences the place.
            var masked = AudioMixPolicy.Ambience(AudioMixPolicy.StageAmbienceKind.Downtown, 220f);
            Assert.That(masked.BedGain, Is.LessThan(downtown.BedGain));
            Assert.That(masked.BedGain, Is.GreaterThan(0f));
        }

        [Test]
        public void CrowdSwellsAtFinishAndCheckpointPitchRises()
        {
            var midCourse = AudioMixPolicy.CrowdGain(true, false, 0.5f);
            var finalSector = AudioMixPolicy.CrowdGain(true, false, 0.95f);
            var results = AudioMixPolicy.CrowdGain(false, true, 1f);
            Assert.That(finalSector, Is.GreaterThan(midCourse * 2f));
            Assert.That(results, Is.GreaterThan(finalSector));
            Assert.That(AudioMixPolicy.CheckpointStingerPitch(0.9f),
                Is.GreaterThan(AudioMixPolicy.CheckpointStingerPitch(0.1f)));
        }

        [Test]
        public void SmoothIsFrameRateIndependent()
        {
            var oneStep = AudioMixPolicy.Smooth(0f, 1f, 0.1f, 7f);
            var twoSteps = AudioMixPolicy.Smooth(
                AudioMixPolicy.Smooth(0f, 1f, 0.05f, 7f), 1f, 0.05f, 7f);
            Assert.That(twoSteps, Is.EqualTo(oneStep).Within(0.0001f));
            Assert.That(oneStep, Is.GreaterThan(0f).And.LessThan(1f));
        }

    }
}
