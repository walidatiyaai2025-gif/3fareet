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
            var playerSum = player.LowGain + player.MidGain + player.HighGain;
            var rivalSum = rival.LowGain + rival.MidGain + rival.HighGain;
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
    }
}
