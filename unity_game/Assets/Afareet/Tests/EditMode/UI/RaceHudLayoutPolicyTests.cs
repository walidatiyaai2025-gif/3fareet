using Afareet.Race;
using Afareet.UI;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.UI
{
    public sealed class RaceHudLayoutPolicyTests
    {
        [Test]
        public void ReferenceLayoutHasNoOverlapsAndStaysInFrame()
        {
            Assert.IsTrue(
                RaceHudLayoutPolicy.ValidateReferenceLayout(out var failure), failure);
        }

        [Test]
        public void PauseButtonNoLongerCoversTimePanel()
        {
            Assert.IsFalse(RaceHudLayoutPolicy.RectsOverlap(
                RaceHudLayoutPolicy.TimePanelRect, RaceHudLayoutPolicy.PauseButtonRect));
            Assert.Less(
                RaceHudLayoutPolicy.PauseButtonRect.yMax,
                RaceHudLayoutPolicy.TimePanelRect.yMin);
        }

        [Test]
        public void BottomPanelsSitAboveTouchRow()
        {
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.SpeedPanelRect.yMin,
                RaceHudLayoutPolicy.TouchRowBottom + RaceHudLayoutPolicy.TouchRowHeight);
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.SpiritPanelRect.yMin,
                RaceHudLayoutPolicy.TouchRowBottom + RaceHudLayoutPolicy.TouchRowHeight);
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.TouchRowHeight, RaceHudLayoutPolicy.MinimumTouchTarget);
        }

        [Test]
        public void TelemetryOnlyShowsWhileDriving()
        {
            Assert.IsTrue(RaceHudLayoutPolicy.TelemetryVisible(RaceRoundPhase.Countdown, false));
            Assert.IsTrue(RaceHudLayoutPolicy.TelemetryVisible(RaceRoundPhase.Racing, false));
            Assert.IsFalse(RaceHudLayoutPolicy.TelemetryVisible(RaceRoundPhase.Racing, true));
            Assert.IsFalse(RaceHudLayoutPolicy.TelemetryVisible(RaceRoundPhase.Ready, false));
            Assert.IsFalse(RaceHudLayoutPolicy.TelemetryVisible(RaceRoundPhase.Results, false));
        }

        [Test]
        public void SafeAreaAnchorsHandleNotchAndDegenerateInput()
        {
            RaceHudLayoutPolicy.SafeAreaAnchors(
                new Rect(100f, 0f, 2452f, 1200f), 2652, 1200, out var min, out var max);
            Assert.AreEqual(100f / 2652f, min.x, .0001f);
            Assert.AreEqual(0f, min.y, .0001f);
            Assert.AreEqual(2552f / 2652f, max.x, .0001f);
            Assert.AreEqual(1f, max.y, .0001f);

            RaceHudLayoutPolicy.SafeAreaAnchors(Rect.zero, 0, 0, out min, out max);
            Assert.AreEqual(Vector2.zero, min);
            Assert.AreEqual(Vector2.one, max);

            RaceHudLayoutPolicy.SafeAreaAnchors(
                new Rect(500f, 500f, -10f, -10f), 1280, 720, out min, out max);
            Assert.AreEqual(Vector2.zero, min);
            Assert.AreEqual(Vector2.one, max);
        }

        [Test]
        public void TextScaleIsClampedForReadability()
        {
            Assert.AreEqual(1f, RaceHudLayoutPolicy.ClampTextScale(float.NaN), .0001f);
            Assert.AreEqual(
                RaceHudLayoutPolicy.MinimumTextScale,
                RaceHudLayoutPolicy.ClampTextScale(.1f), .0001f);
            Assert.AreEqual(
                RaceHudLayoutPolicy.MaximumTextScale,
                RaceHudLayoutPolicy.ClampTextScale(3f), .0001f);
            Assert.AreEqual(26, RaceHudLayoutPolicy.ScaledFontSize(20, 1.3f));
            Assert.AreEqual(17, RaceHudLayoutPolicy.ScaledFontSize(20, .5f));
        }

        [Test]
        public void RaceTimeAndSpeedFormattingAreStable()
        {
            Assert.AreEqual("0:00.0", RaceHudLayoutPolicy.FormatRaceTime(0f));
            Assert.AreEqual("0:09.5", RaceHudLayoutPolicy.FormatRaceTime(9.5f));
            Assert.AreEqual("1:05.3", RaceHudLayoutPolicy.FormatRaceTime(65.3f));
            Assert.AreEqual("0:00.0", RaceHudLayoutPolicy.FormatRaceTime(float.NaN));
            Assert.AreEqual("0:00.0", RaceHudLayoutPolicy.FormatRaceTime(-4f));

            Assert.AreEqual("000", RaceHudLayoutPolicy.FormatSpeedKph(0f));
            Assert.AreEqual("087", RaceHudLayoutPolicy.FormatSpeedKph(-87.4f));
            Assert.AreEqual("999", RaceHudLayoutPolicy.FormatSpeedKph(1400f));
            Assert.AreEqual("000", RaceHudLayoutPolicy.FormatSpeedKph(float.PositiveInfinity));
        }

        [Test]
        public void HoldingBothSteerButtonsCancels()
        {
            Assert.AreEqual(-1, RaceHudLayoutPolicy.ResolveSteerDirection(true, false));
            Assert.AreEqual(1, RaceHudLayoutPolicy.ResolveSteerDirection(false, true));
            Assert.AreEqual(0, RaceHudLayoutPolicy.ResolveSteerDirection(true, true));
            Assert.AreEqual(0, RaceHudLayoutPolicy.ResolveSteerDirection(false, false));
        }
    }
}
