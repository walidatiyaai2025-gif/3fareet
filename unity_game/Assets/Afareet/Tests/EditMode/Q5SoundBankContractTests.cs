using Afareet.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests
{
    /// <summary>
    /// Q5 SoundBank/synth contract (NFS instructions s11): the bank is
    /// complete against Resources/Audio, pitch/gain layering is
    /// clamped and NaN-safe, and the synth fallback is layered and
    /// cached. Static/EditMode evidence only -- audibility, loop
    /// seams and mix balance still need owner-judged device video;
    /// this never passes Gate Q5.
    /// </summary>
    public sealed class Q5SoundBankContractTests
    {
        [Test]
        public void EveryBankIdLoadsARealClip()
        {
            Assert.That(SoundBank.Id.All.Length, Is.EqualTo(67));
            foreach (var id in SoundBank.Id.All)
                Assert.That(SoundBank.Load(id), Is.Not.Null, id);
        }

        [Test]
        public void StageHelpersReturnNamedIdsInTheBank()
        {
            var bank = new System.Collections.Generic.HashSet<string>(
                SoundBank.Id.All);
            foreach (var stage in new[]
                     { "nile_corniche", "downtown", "giza", "ring_road",
                       "cairo_night", "unknown", null })
            {
                Assert.That(bank, Does.Contain(
                    SoundBank.Id.RaceMusicForStage(stage)), stage);
                Assert.That(bank, Does.Contain(
                    SoundBank.Id.AmbienceForStage(stage)), stage);
            }
            Assert.That(SoundBank.Id.RaceMusicForStage("giza"),
                Is.EqualTo(SoundBank.Id.RaceGiza));
            Assert.That(SoundBank.Id.AmbienceForStage("giza"),
                Is.EqualTo(SoundBank.Id.AmbienceDesertWind));
        }

        [Test]
        public void PitchAndGainLayeringIsClampedAndNanSafe()
        {
            Assert.That(SoundBank.ClampPitch(1f), Is.EqualTo(1f));
            Assert.That(SoundBank.ClampPitch(0.1f), Is.EqualTo(0.5f));
            Assert.That(SoundBank.ClampPitch(9f), Is.EqualTo(2f));
            Assert.That(SoundBank.ClampPitch(float.NaN), Is.EqualTo(1f));
            Assert.That(SoundBank.ClampPitch(float.PositiveInfinity),
                Is.EqualTo(1f));
            Assert.That(SoundBank.ClampGain(0.5f), Is.EqualTo(0.5f));
            Assert.That(SoundBank.ClampGain(1.15f), Is.EqualTo(1f));
            Assert.That(SoundBank.ClampGain(-1f), Is.EqualTo(0f));
            Assert.That(SoundBank.ClampGain(float.NaN), Is.EqualTo(0f));
        }

        [Test]
        public void CategoryTrimsAndGainsStayBounded()
        {
            Assert.That(SoundBank.TrimFor(SoundBank.Id.EngineIdle),
                Is.LessThan(1f));
            Assert.That(SoundBank.TrimFor(SoundBank.Id.MusicMainMenu),
                Is.LessThan(1f));
            Assert.That(SoundBank.TrimFor(null), Is.EqualTo(1f));
            foreach (var id in SoundBank.Id.All)
            {
                Assert.That(SoundBank.GainFor(id),
                    Is.InRange(0f, 1f), id);
                // Layered one-shot gain can never exceed unity.
                Assert.That(SoundBank.ClampGain(
                        SoundBank.GainFor(id) * SoundBank.TrimFor(id)),
                    Is.LessThanOrEqualTo(1f), id);
            }
        }

        [Test]
        public void SynthFallbackClipsAreCachedAndNonEmpty()
        {
            AudioClip[] clips =
            {
                ProceduralAudioSynth.EngineIdleLoop(),
                ProceduralAudioSynth.EngineLowLoop(),
                ProceduralAudioSynth.EngineMidLoop(),
                ProceduralAudioSynth.EngineHighLoop(),
                ProceduralAudioSynth.EngineLoadLoop(),
                ProceduralAudioSynth.EngineNitroLoop(),
                ProceduralAudioSynth.WindLoop(),
                ProceduralAudioSynth.SkidLoop(),
                ProceduralAudioSynth.ScrapeLoop(),
                ProceduralAudioSynth.NitroRushLoop(),
                ProceduralAudioSynth.NitroBurst(),
                ProceduralAudioSynth.ImpactSoft(),
                ProceduralAudioSynth.ImpactHard(),
                ProceduralAudioSynth.Whoosh(),
                ProceduralAudioSynth.CheckpointStinger(),
                ProceduralAudioSynth.CountdownBeep(),
                ProceduralAudioSynth.GoTone(),
                ProceduralAudioSynth.FinishWin(),
                ProceduralAudioSynth.FinishLose(),
                ProceduralAudioSynth.UiClick(),
                ProceduralAudioSynth.CrowdLoop(),
            };
            foreach (var clip in clips)
            {
                Assert.That(clip, Is.Not.Null);
                Assert.That(clip.samples, Is.GreaterThan(0), clip.name);
                Assert.That(clip.frequency,
                    Is.EqualTo(ProceduralAudioSynth.SampleRate), clip.name);
            }
            // Built once, then cached: repeat calls allocate nothing new.
            Assert.That(ProceduralAudioSynth.EngineIdleLoop(),
                Is.SameAs(clips[0]));
            Assert.That(ProceduralAudioSynth.CountdownBeep(),
                Is.SameAs(clips[15]));
        }

        [Test]
        public void SynthLayerIndicesAreClamped()
        {
            Assert.That(ProceduralAudioSynth.MusicLayer(-3),
                Is.SameAs(ProceduralAudioSynth.MusicLayer(0)));
            Assert.That(ProceduralAudioSynth.MusicLayer(99),
                Is.SameAs(ProceduralAudioSynth.MusicLayer(2)));
            var invalid = (AudioMixPolicy.StageAmbienceKind)99;
            Assert.That(ProceduralAudioSynth.AmbienceBed(invalid),
                Is.SameAs(ProceduralAudioSynth.AmbienceBed(
                    AudioMixPolicy.StageAmbienceKind.RingRoad)));
            Assert.That(ProceduralAudioSynth.AmbienceDetail(invalid),
                Is.Not.Null);
        }

        [Test]
        public void MissingClipStillFailsSilent()
        {
            Assert.That(SoundBank.Play("nope/missing"), Is.False);
            Assert.That(SoundBank.PlayLoop("nope/missing"), Is.False);
            Assert.That(SoundBank.ClipOr("nope/missing", null), Is.Null);
            SoundBank.StopLoop(null);
            SoundBank.SetLoopVolume(null, float.NaN);
            SoundBank.SetLoopPitch(null, float.NaN);
        }
    }
}
