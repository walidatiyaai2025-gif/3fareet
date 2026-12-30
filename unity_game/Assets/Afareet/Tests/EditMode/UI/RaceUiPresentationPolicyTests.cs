using Afareet.Race;
using Afareet.UI;
using NUnit.Framework;

namespace Afareet.Tests.UI
{
    public sealed class RaceUiPresentationPolicyTests
    {
        [Test]
        public void PauseOverlayAppearsOnlyWhileRacingAndPaused()
        {
            Assert.AreEqual(RaceOverlayMode.Pause, RaceUiPresentationPolicy.Resolve(RaceRoundPhase.Racing, true));
            Assert.AreEqual(RaceOverlayMode.Hidden, RaceUiPresentationPolicy.Resolve(RaceRoundPhase.Racing, false));
            Assert.AreEqual(RaceOverlayMode.Hidden, RaceUiPresentationPolicy.Resolve(RaceRoundPhase.Countdown, true));
        }

        [Test]
        public void ResultsOverlayHasPriorityOverPauseFlag()
        {
            Assert.AreEqual(RaceOverlayMode.Results, RaceUiPresentationPolicy.Resolve(RaceRoundPhase.Results, false));
            Assert.AreEqual(RaceOverlayMode.Results, RaceUiPresentationPolicy.Resolve(RaceRoundPhase.Results, true));
        }

        [Test]
        public void PauseResumeAndRestartActionsArePhaseGuarded()
        {
            Assert.IsTrue(RaceUiPresentationPolicy.CanPause(RaceRoundPhase.Racing, false));
            Assert.IsFalse(RaceUiPresentationPolicy.CanPause(RaceRoundPhase.Countdown, false));
            Assert.IsTrue(RaceUiPresentationPolicy.CanResume(RaceRoundPhase.Racing, true));
            Assert.IsFalse(RaceUiPresentationPolicy.CanResume(RaceRoundPhase.Results, true));
            Assert.IsTrue(RaceUiPresentationPolicy.CanRestart(RaceRoundPhase.Results));
            Assert.IsFalse(RaceUiPresentationPolicy.CanRestart(RaceRoundPhase.Racing));
        }

        [Test]
        public void BannerIntroThenFadesToSmallChipAfterThreeSeconds()
        {
            var countdown = RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Countdown, false, 0f);
            Assert.AreEqual(560f, countdown.Width, .01f);
            Assert.AreEqual(58f, countdown.Height, .01f);
            Assert.IsTrue(countdown.TitleVisible);

            var early = RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Racing, false, 2.9f);
            Assert.AreEqual(countdown.Width, early.Width, .01f);
            Assert.IsTrue(early.TitleVisible);

            var midFade = RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Racing, false, 3.5f);
            Assert.Less(midFade.Width, countdown.Width);
            Assert.Greater(midFade.Width, 380f);
            Assert.Less(midFade.Alpha, countdown.Alpha);

            var chip = RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Racing, false, 30f);
            Assert.AreEqual(380f, chip.Width, .01f);
            Assert.AreEqual(34f, chip.Height, .01f);
            Assert.IsFalse(chip.TitleVisible);
            Assert.Less(chip.Alpha, .7f);

            Assert.AreEqual(0f, RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Racing, true, 1f).Alpha, .01f);
            Assert.AreEqual(0f, RaceUiPresentationPolicy.ResolveBanner(
                RaceRoundPhase.Results, false, 60f).Alpha, .01f);
        }

        [Test]
        public void RecoverOnlyWhenWrongWayOrWedged()
        {
            Assert.IsFalse(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Racing, false, false, 1f, 0f)); // start
            Assert.IsFalse(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Racing, false, false, 30f, 80f)); // driving
            Assert.IsTrue(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Racing, false, true, 30f, 80f)); // wrong way
            Assert.IsTrue(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Racing, false, false, 30f, 0f)); // wedged
            Assert.IsFalse(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Countdown, false, true, 0f, 0f));
            Assert.IsFalse(RaceUiPresentationPolicy.RecoverVisible(
                RaceRoundPhase.Racing, true, true, 30f, 0f));
        }

        [Test]
        public void ReviewedRoundFlowTransitionsToResultsAndRestart()
        {
            var flow = new RaceRoundFlowState();
            flow.BeginCountdown(3f);

            Assert.AreEqual(RaceRoundPhase.Countdown, flow.Phase);
            Assert.IsFalse(flow.TickCountdown(1f));
            Assert.IsTrue(flow.TickCountdown(2f));
            Assert.AreEqual(RaceRoundPhase.Racing, flow.Phase);

            flow.Finish(12.5f);
            Assert.AreEqual(RaceRoundPhase.Results, flow.Phase);
            Assert.AreEqual(12.5f, flow.FinishTime, 0.001f);

            flow.Restart();
            Assert.AreEqual(RaceRoundPhase.Ready, flow.Phase);
            Assert.AreEqual(2, flow.RoundNumber);
            Assert.AreEqual(-1f, flow.FinishTime, 0.001f);
        }

        [Test]
        public void OrderedCheckpointContractRejectsSkippedCheckpoint()
        {
            var checkpoints = new OrderedCheckpointValidator(4, firstExpectedCheckpointIndex: 1);
            Assert.AreEqual(CheckpointValidationResult.OutOfOrder, checkpoints.TryAccept(2));
            Assert.AreEqual(CheckpointValidationResult.Accepted, checkpoints.TryAccept(1));
            Assert.AreEqual(CheckpointValidationResult.Accepted, checkpoints.TryAccept(2));
        }
    }
}
