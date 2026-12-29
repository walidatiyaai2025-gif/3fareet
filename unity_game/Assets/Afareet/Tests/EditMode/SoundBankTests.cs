using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    public sealed class SoundBankTests
    {
        [Test]
        public void StageHelpersMapEveryStage()
        {
            Assert.That(SoundBank.Id.RaceMusicForStage("nile_corniche"), Is.EqualTo("music/race_corniche"));
            Assert.That(SoundBank.Id.RaceMusicForStage("downtown"), Is.EqualTo("music/race_downtown"));
            Assert.That(SoundBank.Id.RaceMusicForStage("giza"), Is.EqualTo("music/race_giza"));
            Assert.That(SoundBank.Id.RaceMusicForStage("ring_road"), Is.EqualTo("music/race_ring_road"));
            Assert.That(SoundBank.Id.RaceMusicForStage("cairo_night"), Is.EqualTo("music/race_cairo_night"));
            Assert.That(SoundBank.Id.AmbienceForStage("giza"), Is.EqualTo("ambience/desert_wind"));
            Assert.That(SoundBank.Id.SurfaceLoop("asphalt"), Is.Null);
            Assert.That(SoundBank.Id.SurfaceLoop("sand"), Is.EqualTo("driving/surface_sand"));
        }

        [Test]
        public void MissingClipFailsSilent()
        {
            Assert.That(SoundBank.Load("nope/missing"), Is.Null);
            Assert.That(SoundBank.Play("nope/missing"), Is.False);
            Assert.That(SoundBank.PlayLoop("nope/missing"), Is.False);
        }

        [Test]
        public void AllIdsAreUniqueAndComplete()
        {
            Assert.That(SoundBank.Id.All.Length, Is.EqualTo(67));
            Assert.That(new System.Collections.Generic.HashSet<string>(
                SoundBank.Id.All).Count, Is.EqualTo(67));
            foreach (var id in SoundBank.Id.All)
            {
                Assert.That(id, Does.Contain("/"));
                Assert.That(SoundBank.GainFor(id),
                    Is.GreaterThanOrEqualTo(0f), id);
                Assert.That(SoundBank.TrimFor(id),
                    Is.GreaterThan(0f).And.LessThanOrEqualTo(1.5f), id);
            }
        }

        [Test]
        public void CrashTiersAndLayersFollowImpactSpeed()
        {
            Assert.That(SoundEventPolicy.CrashId(2f), Is.Null);
            Assert.That(SoundEventPolicy.KerbId(1.5f),
                Is.EqualTo(SoundBank.Id.Bump));
            Assert.That(SoundEventPolicy.KerbId(3f),
                Is.EqualTo(SoundBank.Id.KerbBump));
            Assert.That(SoundEventPolicy.CrashId(5f),
                Is.EqualTo(SoundBank.Id.CrashLight));
            Assert.That(SoundEventPolicy.CrashId(12f),
                Is.EqualTo(SoundBank.Id.CrashMedium));
            Assert.That(SoundEventPolicy.CrashId(25f),
                Is.EqualTo(SoundBank.Id.CrashHeavy));
            Assert.That(SoundEventPolicy.LayerMetal(5f), Is.False);
            Assert.That(SoundEventPolicy.LayerMetal(12f), Is.True);
            Assert.That(SoundEventPolicy.LayerGlass(12f), Is.False);
            Assert.That(SoundEventPolicy.LayerGlass(25f), Is.True);
            Assert.That(SoundEventPolicy.CrashId(float.NaN), Is.Null);
        }

        [Test]
        public void CountdownStepsMapToClips()
        {
            Assert.That(SoundEventPolicy.CountdownStep("3"), Is.EqualTo(3));
            Assert.That(SoundEventPolicy.CountdownStep("GO!"), Is.EqualTo(0));
            Assert.That(SoundEventPolicy.CountdownStep(""), Is.EqualTo(-1));
            Assert.That(SoundEventPolicy.CountdownId(3),
                Is.EqualTo("music/countdown_3"));
            Assert.That(SoundEventPolicy.CountdownId(0),
                Is.EqualTo("music/countdown_go"));
            Assert.That(SoundEventPolicy.CountdownId(4), Is.Null);
        }

        [Test]
        public void SurfaceLoopsFollowGroundKindAndStage()
        {
            Assert.That(SoundEventPolicy.SurfaceLoopId(
                ArcadeSurfaceKind.Asphalt, "giza"), Is.Null);
            Assert.That(SoundEventPolicy.SurfaceLoopId(
                ArcadeSurfaceKind.OffRoad, "giza"),
                Is.EqualTo(SoundBank.Id.SurfaceSand));
            Assert.That(SoundEventPolicy.SurfaceLoopId(
                ArcadeSurfaceKind.OffRoad, "downtown"),
                Is.EqualTo(SoundBank.Id.SurfaceGravel));
            Assert.That(SoundEventPolicy.SurfaceLoopId(
                ArcadeSurfaceKind.Slippery, "downtown"),
                Is.EqualTo(SoundBank.Id.SurfaceWet));
            Assert.That(SoundEventPolicy.SurfaceGain(0f), Is.EqualTo(0f));
            Assert.That(SoundEventPolicy.SurfaceGain(120f),
                Is.GreaterThan(0f));
        }

        [Test]
        public void WindBackfireFinalLapAndEliminationPolicies()
        {
            Assert.That(SoundEventPolicy.WindHighBlend(50f), Is.EqualTo(0f));
            Assert.That(SoundEventPolicy.WindHighBlend(200f), Is.EqualTo(1f));
            Assert.That(SoundEventPolicy.ShouldBackfire(
                .9f, .1f, 100f, false), Is.True);
            Assert.That(SoundEventPolicy.ShouldBackfire(
                .9f, .1f, 100f, true), Is.False);
            Assert.That(SoundEventPolicy.ShouldBackfire(
                .5f, .1f, 100f, false), Is.False);
            Assert.That(SoundEventPolicy.FinalLapGain(.5f), Is.EqualTo(0f));
            Assert.That(SoundEventPolicy.FinalLapGain(1f),
                Is.GreaterThan(0f));
            Assert.That(SoundEventPolicy.EliminationWarningSecond(4.2f),
                Is.EqualTo(5));
            Assert.That(SoundEventPolicy.EliminationWarningSecond(9f),
                Is.EqualTo(-1));
            Assert.That(SoundEventPolicy.EliminationWarningSecond(0f),
                Is.EqualTo(-1));
        }

        [Test]
        public void UiSoundQueueReplacesGenericClick()
        {
            string consumed;
            while (AudioSettings.TryConsumeUiSound(out consumed)) { }
            AudioSettings.RequestUiClick();
            AudioSettings.RequestUiSound(
                SoundBank.Id.UiPurchase, replaceClick: true);
            Assert.That(AudioSettings.TryConsumeUiSound(out consumed),
                Is.True);
            Assert.That(consumed, Is.EqualTo(SoundBank.Id.UiPurchase));
            Assert.That(AudioSettings.TryConsumeUiSound(out consumed),
                Is.False);
        }

        [Test]
        public void GainsAreNonNegative()
        {
            Assert.That(SoundBank.GainFor("music/main_menu"), Is.GreaterThanOrEqualTo(0f));
            Assert.That(SoundBank.GainFor("ambience/nile"), Is.GreaterThanOrEqualTo(0f));
            Assert.That(SoundBank.GainFor("ui/click"), Is.GreaterThanOrEqualTo(0f));
        }
    }
}
