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
        public void GainsAreNonNegative()
        {
            Assert.That(SoundBank.GainFor("music/main_menu"), Is.GreaterThanOrEqualTo(0f));
            Assert.That(SoundBank.GainFor("ambience/nile"), Is.GreaterThanOrEqualTo(0f));
            Assert.That(SoundBank.GainFor("ui/click"), Is.GreaterThanOrEqualTo(0f));
        }
    }
}
