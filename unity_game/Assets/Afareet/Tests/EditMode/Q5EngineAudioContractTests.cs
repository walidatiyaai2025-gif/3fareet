using System;
using System.Collections.Generic;
using Afareet.Vehicle;
using Afareet.Vehicle.Handling;
using NUnit.Framework;

namespace Afareet.Tests
{
    /// <summary>
    /// Q5-AUDIO-001 (NFS instructions section 11): per-class engine
    /// voice, gear-shift events, tangential scrape and nitro burst
    /// re-arm. Pure policy only -- audibility, loop seams and mix
    /// balance still need the owner-judged real-device pass.
    /// </summary>
    public sealed class Q5EngineAudioContractTests
    {
        [Test]
        public void EveryClassHasADistinctBoundedEngineVoice()
        {
            var pitches = new HashSet<float>();
            foreach (CarClass carClass in Enum.GetValues(typeof(CarClass)))
            {
                var voice = SoundEventPolicy.EngineVoiceForClass(carClass);
                Assert.That(voice.PitchScale,
                    Is.InRange(0.82f, 1.18f), carClass.ToString());
                foreach (var scale in new[]
                {
                    voice.IdleGainScale, voice.LowGainScale,
                    voice.MidGainScale, voice.HighGainScale,
                    voice.LoadGainScale, voice.NitroGainScale,
                })
                    Assert.That(scale, Is.InRange(0.75f, 1.25f),
                        carClass.ToString());
                Assert.That(voice.ShiftGain, Is.InRange(0.4f, 0.7f));
                Assert.That(voice.ShiftPitch, Is.InRange(0.8f, 1.2f));
                Assert.That(voice.BackfireGainScale,
                    Is.InRange(0.75f, 1.3f));
                pitches.Add(voice.PitchScale);
            }
            // Five classes, five audibly different engine pitches.
            Assert.That(pitches.Count, Is.EqualTo(5));
        }

        [Test]
        public void ClassCharacterReadsInTheVoice()
        {
            var street = SoundEventPolicy.EngineVoiceForClass(CarClass.Street);
            var super = SoundEventPolicy.EngineVoiceForClass(CarClass.Super);
            var muscle = SoundEventPolicy.EngineVoiceForClass(CarClass.Muscle);
            Assert.That(street.PitchScale, Is.EqualTo(1f));
            Assert.That(super.PitchScale, Is.GreaterThan(street.PitchScale));
            Assert.That(super.HighGainScale,
                Is.GreaterThan(super.IdleGainScale));
            Assert.That(muscle.PitchScale, Is.LessThan(street.PitchScale));
            Assert.That(muscle.IdleGainScale,
                Is.GreaterThan(muscle.HighGainScale));
            Assert.That(muscle.BackfireGainScale,
                Is.GreaterThan(super.BackfireGainScale));
        }

        [Test]
        public void RivalVoicesCycleWithTheSilhouettes()
        {
            // CarFactory rival order: coupe / muscle / wedge.
            Assert.That(SoundEventPolicy.RivalEngineClass(1),
                Is.EqualTo(CarClass.Sport));
            Assert.That(SoundEventPolicy.RivalEngineClass(2),
                Is.EqualTo(CarClass.Muscle));
            Assert.That(SoundEventPolicy.RivalEngineClass(3),
                Is.EqualTo(CarClass.Super));
            Assert.That(SoundEventPolicy.RivalEngineClass(4),
                Is.EqualTo(CarClass.Sport));
            Assert.That(SoundEventPolicy.RivalEngineClass(0),
                Is.EqualTo(CarClass.Street));
            Assert.That(SoundEventPolicy.RivalEngineClass(-2),
                Is.EqualTo(CarClass.Street));
        }

        [Test]
        public void UpshiftNeedsThrottleAndCooldown()
        {
            var shift = SoundEventPolicy.Shift(2, 3, 0.9f, 80f, 1f);
            Assert.That(shift.IsShift, Is.True);
            Assert.That(shift.IsUpshift, Is.True);
            Assert.That(shift.GainScale, Is.EqualTo(1f));
            Assert.That(shift.PitchScale, Is.LessThan(1f)); // dip

            // Coasting across the boundary is silent.
            Assert.That(SoundEventPolicy.Shift(2, 3, 0.1f, 80f, 1f)
                .IsShift, Is.False);
            // Boundary hover inside the cooldown cannot spam.
            Assert.That(SoundEventPolicy.Shift(3, 2, 0.1f, 74f, 0.1f)
                .IsShift, Is.False);
            Assert.That(SoundEventPolicy.Shift(2, 3, 0.9f, 76f, 0.1f)
                .IsShift, Is.False);
        }

        [Test]
        public void DownshiftBlipsSofterAndReverseNeverShifts()
        {
            var shift = SoundEventPolicy.Shift(4, 3, 0.1f, 90f, 1f);
            Assert.That(shift.IsShift, Is.True);
            Assert.That(shift.IsUpshift, Is.False);
            Assert.That(shift.GainScale, Is.LessThan(1f));
            Assert.That(shift.PitchScale, Is.GreaterThan(1f)); // blip

            Assert.That(SoundEventPolicy.Shift(4, 3, 0.9f, 90f, 1f)
                .IsShift, Is.False); // still on throttle
            Assert.That(SoundEventPolicy.Shift(2, 1, 0f, 20f, 1f)
                .IsShift, Is.False); // crawling
            Assert.That(SoundEventPolicy.Shift(1, 2, 0.9f, -30f, 1f)
                .IsShift, Is.False); // reversing
            Assert.That(SoundEventPolicy.Shift(3, 3, 0.9f, 90f, 1f)
                .IsShift, Is.False); // no change
            Assert.That(SoundEventPolicy.Shift(0, 1, 0.9f, 90f, 1f)
                .IsShift, Is.False); // invalid gear
            Assert.That(SoundEventPolicy.Shift(
                2, 3, float.NaN, float.NaN, float.NaN).IsShift, Is.False);
        }

        [Test]
        public void ScrapeFollowsTangentialSlideOnly()
        {
            // Head-on press: all normal, no slide, no scrape.
            Assert.That(SoundEventPolicy.TangentialSlideSpeed(12f, 12f),
                Is.EqualTo(0f));
            // Pure slide along the wall: full speed scrapes.
            Assert.That(SoundEventPolicy.TangentialSlideSpeed(12f, 0f),
                Is.EqualTo(12f).Within(0.001f));
            // Angled contact keeps only the tangential part.
            Assert.That(SoundEventPolicy.TangentialSlideSpeed(10f, 6f),
                Is.EqualTo(8f).Within(0.001f));
            Assert.That(SoundEventPolicy.TangentialSlideSpeed(
                float.NaN, float.NaN), Is.EqualTo(0f));
        }

        [Test]
        public void NitroBurstRearmCooldown()
        {
            Assert.That(SoundEventPolicy.NitroBurstReady(0f), Is.False);
            Assert.That(SoundEventPolicy.NitroBurstReady(
                SoundEventPolicy.NitroBurstCooldownSeconds - 0.01f),
                Is.False);
            Assert.That(SoundEventPolicy.NitroBurstReady(
                SoundEventPolicy.NitroBurstCooldownSeconds), Is.True);
            Assert.That(SoundEventPolicy.NitroBurstReady(float.NaN),
                Is.False);
        }

        [Test]
        public void CountdownTextToleratesWhitespaceAndBareGo()
        {
            Assert.That(SoundEventPolicy.CountdownStep(" 2 "), Is.EqualTo(2));
            Assert.That(SoundEventPolicy.CountdownStep("GO"), Is.EqualTo(0));
            Assert.That(SoundEventPolicy.CountdownStep("GO!"), Is.EqualTo(0));
            Assert.That(SoundEventPolicy.CountdownStep("4"), Is.EqualTo(-1));
            Assert.That(SoundEventPolicy.CountdownStep(null), Is.EqualTo(-1));
        }
    }
}
