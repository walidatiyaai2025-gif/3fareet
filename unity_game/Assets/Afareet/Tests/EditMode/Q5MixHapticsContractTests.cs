using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    /// <summary>
    /// Q5 mix/music/haptics (NFS instructions section 11): music
    /// ducking, near-miss/horn/countdown decisions, and tiered,
    /// toggleable haptics for rumble/scrape/nitro/landing/countdown.
    /// Pure policy only -- audibility, motor feel and the merged
    /// VIBRATE permission still need the real-device pass; this
    /// never passes Gate Q5.
    /// </summary>
    public sealed class Q5MixHapticsContractTests
    {
        [Test]
        public void Q5MixContractHolds()
        {
            Assert.That(AudioMixPolicy.ValidateQ5MixContract(), Is.True);
        }

        [Test]
        public void MusicDuckingLowersButNeverSilences()
        {
            var open = AudioMixPolicy.MusicGainLayered(0.4f, 0.9f, 0.85f, 0f, 0f);
            var eventDuck = AudioMixPolicy.MusicGainLayered(0.4f, 0.9f, 0.85f, 1f, 0f);
            var full = AudioMixPolicy.MusicGainLayered(0.4f, 0.9f, 0.85f, 1f, 0.55f);
            Assert.That(eventDuck, Is.LessThan(open));
            Assert.That(full, Is.LessThan(eventDuck));
            Assert.That(full, Is.GreaterThan(0f));
            // Muted master is the only silence.
            Assert.That(
                AudioMixPolicy.MusicGainLayered(0.4f, 0f, 0.85f, 0f, 0f),
                Is.EqualTo(0f));
        }

        [Test]
        public void DuckEnvelopeAttacksFastAndReleasesSlow()
        {
            var attacked = AudioMixPolicy.StepDuck(0f, 1f, 0.05f);
            var released = AudioMixPolicy.StepDuck(1f, 0f, 0.05f);
            Assert.That(attacked, Is.GreaterThan(1f - released));
            Assert.That(AudioMixPolicy.StepDuck(0.5f, 0.5f, 1f), Is.EqualTo(0.5f));
            Assert.That(
                AudioMixPolicy.StepDuck(float.NaN, float.NaN, float.NaN),
                Is.EqualTo(0f));
        }

        [Test]
        public void EngineSidechainDucksUnderLoadAndNitro()
        {
            var idle = AudioMixPolicy.EngineDuck(0.16f, 0f, false);
            var working = AudioMixPolicy.EngineDuck(0.9f, 0.9f, false);
            var nitro = AudioMixPolicy.EngineDuck(0.9f, 0.9f, true);
            Assert.That(idle, Is.LessThan(0.05f));
            Assert.That(working, Is.GreaterThan(idle));
            Assert.That(nitro, Is.GreaterThan(working));
            Assert.That(nitro, Is.LessThanOrEqualTo(0.55f));
        }

        [Test]
        public void CountdownDuckOnlyForRealSteps()
        {
            Assert.That(AudioMixPolicy.CountdownDuck01(0),
                Is.GreaterThan(AudioMixPolicy.CountdownDuck01(3)));
            Assert.That(AudioMixPolicy.CountdownDuck01(1),
                Is.EqualTo(AudioMixPolicy.CountdownDuck01(2)));
            Assert.That(AudioMixPolicy.CountdownDuck01(4), Is.EqualTo(0f));
            Assert.That(AudioMixPolicy.CountdownDuck01(-1), Is.EqualTo(0f));
        }

        [Test]
        public void HornOnlyFromClosingRivalInLaneBehind()
        {
            var close = AudioMixPolicy.Horn(-6f, 0f, 20f);
            var far = AudioMixPolicy.Horn(-15f, 0f, 20f);
            Assert.That(close.Trigger, Is.True);
            Assert.That(close.Gain, Is.GreaterThan(far.Gain));
            Assert.That(close.Duck01, Is.GreaterThan(0f));
            Assert.That(AudioMixPolicy.Horn(-6f, 6f, 20f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.Horn(6f, 0f, 20f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.Horn(-6f, 0f, 4f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.Horn(-2f, 0f, 20f).Trigger, Is.False);
            Assert.That(
                AudioMixPolicy.Horn(float.NaN, 0f, 20f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.Horn(-6f, 2f, 20f).Pan, Is.GreaterThan(0f));
            Assert.That(AudioMixPolicy.Horn(-6f, -2f, 20f).Pan, Is.LessThan(0f));
        }

        [Test]
        public void NearMissWhooshNeedsCrossingSpeedAndProximity()
        {
            Assert.That(AudioMixPolicy.PassBy(2f, -2f, 3f, 60f).Trigger, Is.True);
            Assert.That(AudioMixPolicy.PassBy(2f, 1f, 3f, 60f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.PassBy(2f, -2f, 3f, 10f).Trigger, Is.False);
            Assert.That(AudioMixPolicy.PassBy(2f, -2f, 20f, 60f).Trigger, Is.False);
            var close = AudioMixPolicy.PassBy(2f, -2f, 2f, 90f);
            var wide = AudioMixPolicy.PassBy(2f, -2f, 12f, 90f);
            Assert.That(close.Gain, Is.GreaterThan(wide.Gain));
            Assert.That(close.Pan, Is.GreaterThan(0f));
        }

        [Test]
        public void HapticTiersMapOntoPersistedIntensity()
        {
            Assert.That(HapticsPolicy.TierForIntensity(0f),
                Is.EqualTo(HapticsPolicy.HapticTier.Off));
            Assert.That(HapticsPolicy.TierForIntensity(float.NaN),
                Is.EqualTo(HapticsPolicy.HapticTier.Off));
            Assert.That(HapticsPolicy.TierForIntensity(0.35f),
                Is.EqualTo(HapticsPolicy.HapticTier.Low));
            Assert.That(HapticsPolicy.TierForIntensity(0.65f),
                Is.EqualTo(HapticsPolicy.HapticTier.Medium));
            Assert.That(HapticsPolicy.TierForIntensity(1f),
                Is.EqualTo(HapticsPolicy.HapticTier.High));
            foreach (var tier in new[]
            {
                HapticsPolicy.HapticTier.Low,
                HapticsPolicy.HapticTier.Medium,
                HapticsPolicy.HapticTier.High,
            })
                Assert.That(
                    HapticsPolicy.TierForIntensity(
                        HapticsPolicy.IntensityForTier(tier)),
                    Is.EqualTo(tier));
            Assert.That(
                HapticsPolicy.IntensityForTier(HapticsPolicy.HapticTier.Off),
                Is.EqualTo(0f));
        }

        [Test]
        public void Section11HapticsExistAndScaleWithTier()
        {
            var patterns = new[]
            {
                HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.OffRoad, 90f),
                HapticsPolicy.WallScrape(18f),
                HapticsPolicy.NitroPulse(true),
                HapticsPolicy.Landing(8f, 0.8f),
                HapticsPolicy.CountdownTick(),
                HapticsPolicy.CountdownGo(),
            };
            foreach (var pattern in patterns)
            {
                Assert.That(pattern.IsEmpty, Is.False);
                // Toggle wins over every tier.
                Assert.That(
                    HapticsPolicy.Scale(pattern, false, 1f, false).IsEmpty,
                    Is.True);
                var low = HapticsPolicy.Scale(pattern, true,
                    HapticsPolicy.IntensityForTier(
                        HapticsPolicy.HapticTier.Low), false);
                var high = HapticsPolicy.Scale(pattern, true, 1f, false);
                Assert.That(high.PeakAmplitude,
                    Is.GreaterThanOrEqualTo(low.PeakAmplitude));
                Assert.That(high.PeakAmplitude, Is.LessThanOrEqualTo(255));
            }
            Assert.That(HapticsPolicy.CountdownGo().PeakAmplitude,
                Is.GreaterThan(HapticsPolicy.CountdownTick().PeakAmplitude));
            Assert.That(HapticsPolicy.NitroPulse(true).PeakAmplitude,
                Is.GreaterThan(HapticsPolicy.NitroPulse(false).PeakAmplitude));
            // Asphalt itself never rumbles.
            Assert.That(HapticsPolicy.SurfaceRumble(
                ArcadeSurfaceKind.Asphalt, 200f).IsEmpty, Is.True);
        }

        [Test]
        public void NonFiniteHapticsInputIsSilenceNotFullBuzz()
        {
            Assert.That(HapticsPolicy.Crash(float.NaN).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.Landing(float.NaN, float.NaN).IsEmpty,
                Is.True);
            Assert.That(HapticsPolicy.WallScrape(float.NaN).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.SurfaceRumble(
                ArcadeSurfaceKind.OffRoad, float.NaN).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.SurfaceRumble(
                ArcadeSurfaceKind.Slippery, float.PositiveInfinity).IsEmpty,
                Is.True);
            Assert.That(HapticsPolicy.Bump(float.NaN, 90f).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.KerbStrike(float.NaN).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.NearMiss(float.NaN, float.NaN).IsEmpty,
                Is.True);
            Assert.That(HapticsPolicy.DriftScrub(float.NaN, float.NaN).IsEmpty,
                Is.True);
            Assert.That(HapticsPolicy.Scale(
                HapticsPolicy.Crash(15f), true, float.NaN, false).IsEmpty,
                Is.True);
        }

        [Test]
        public void ReducedMotionSoftensButKeepsSafetyCues()
        {
            var landing = HapticsPolicy.Landing(10f, 1f);
            var full = HapticsPolicy.Scale(landing, true, 1f, false);
            var reduced = HapticsPolicy.Scale(landing, true, 1f, true);
            Assert.That(reduced.IsEmpty, Is.False);
            Assert.That(reduced.PeakAmplitude, Is.LessThan(full.PeakAmplitude));
        }
    }
}
