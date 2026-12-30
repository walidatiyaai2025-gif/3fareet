using Afareet.Vehicle;
using NUnit.Framework;

namespace Afareet.Tests
{
    public sealed class HapticsPolicyTests
    {
        [Test]
        public void CrashScalesWithImpactAndIgnoresTaps()
        {
            Assert.That(HapticsPolicy.Crash(1.5f).IsEmpty, Is.True);
            var light = HapticsPolicy.Crash(4f);
            var hard = HapticsPolicy.Crash(18f);
            Assert.That(hard.PeakAmplitude, Is.GreaterThan(light.PeakAmplitude));
            Assert.That(hard.TotalDurationMs, Is.GreaterThan(light.TotalDurationMs));
            Assert.That(hard.Priority, Is.GreaterThan(light.Priority));
        }

        [Test]
        public void BumpNeedsRealVerticalAccelAndSpeed()
        {
            Assert.That(HapticsPolicy.Bump(3f, 80f).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.Bump(30f, 5f).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.Bump(30f, 80f).PeakAmplitude, Is.GreaterThan(180));
        }

        [Test]
        public void AsphaltIsSilentOffRoadRumblesWithSpeed()
        {
            Assert.That(
                HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.Asphalt, 120f).IsEmpty,
                Is.True);
            Assert.That(
                HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.OffRoad, 5f).IsEmpty,
                Is.True);
            var slow = HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.OffRoad, 40f);
            var fast = HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.OffRoad, 110f);
            Assert.That(fast.PeakAmplitude, Is.GreaterThan(slow.PeakAmplitude));
        }

        [Test]
        public void LandingNeedsAirOrFall()
        {
            Assert.That(HapticsPolicy.Landing(1f, 0.05f).IsEmpty, Is.True);
            var soft = HapticsPolicy.Landing(4f, 0.3f);
            var hard = HapticsPolicy.Landing(12f, 1.0f);
            Assert.That(hard.PeakAmplitude, Is.GreaterThan(soft.PeakAmplitude));
        }

        [Test]
        public void ScaleRespectsToggleIntensityAndReducedMotion()
        {
            var crash = HapticsPolicy.Crash(15f);
            Assert.That(HapticsPolicy.Scale(crash, false, 1f, false).IsEmpty, Is.True);
            Assert.That(HapticsPolicy.Scale(crash, true, 0f, false).IsEmpty, Is.True);
            var full = HapticsPolicy.Scale(crash, true, 1f, false);
            var half = HapticsPolicy.Scale(crash, true, 0.5f, false);
            var reduced = HapticsPolicy.Scale(crash, true, 1f, true);
            Assert.That(half.PeakAmplitude, Is.LessThan(full.PeakAmplitude));
            Assert.That(reduced.PeakAmplitude, Is.LessThan(half.PeakAmplitude));
            Assert.That(reduced.IsEmpty, Is.False); // softer, not silent
            // Faint UI tap at low intensity drops below perception floor.
            Assert.That(
                HapticsPolicy.Scale(HapticsPolicy.UiTap(), true, 0.2f, false).IsEmpty,
                Is.True);
        }

        [Test]
        public void CoalescingDropsRumbleSpamButCrashPreempts()
        {
            // Same kind inside its min interval: dropped.
            Assert.That(HapticsPolicy.ShouldPlay(
                HapticEventKind.SurfaceRumble, 22, 10.05f, 10f, 10f, 22), Is.False);
            // Lower priority inside global window: dropped.
            Assert.That(HapticsPolicy.ShouldPlay(
                HapticEventKind.DriftScrub, 25, 10.02f, 9f, 10f, 40), Is.False);
            // Crash preempts rumble inside the window.
            Assert.That(HapticsPolicy.ShouldPlay(
                HapticEventKind.Crash, 90, 10.02f, 9f, 10f, 22), Is.True);
            // After intervals pass, normal play resumes.
            Assert.That(HapticsPolicy.ShouldPlay(
                HapticEventKind.SurfaceRumble, 22, 10.5f, 10f, 10.2f, 22), Is.True);
        }

        [Test]
        public void PatternsAreWellFormedWaveforms()
        {
            var patterns = new[]
            {
                HapticsPolicy.UiTap(), HapticsPolicy.Checkpoint(),
                HapticsPolicy.CountdownTick(), HapticsPolicy.CountdownGo(),
                HapticsPolicy.NearMiss(2f, 15f), HapticsPolicy.NitroPulse(true),
                HapticsPolicy.DriftScrub(6f, 90f),
                HapticsPolicy.SurfaceRumble(ArcadeSurfaceKind.OffRoad, 90f),
                HapticsPolicy.Bump(25f, 90f), HapticsPolicy.KerbStrike(4f),
                HapticsPolicy.WallScrape(15f), HapticsPolicy.Crash(15f),
                HapticsPolicy.Landing(9f, 0.7f)
            };
            foreach (var pattern in patterns)
            {
                Assert.That(pattern.IsEmpty, Is.False);
                Assert.That(pattern.Timings.Length, Is.EqualTo(pattern.Amplitudes.Length));
                Assert.That(pattern.Timings[0], Is.EqualTo(0)); // no leading delay
                Assert.That(pattern.TotalDurationMs, Is.LessThan(600));
                foreach (var amp in pattern.Amplitudes)
                    Assert.That(amp, Is.InRange(0, 255));
            }
        }
    }
}
