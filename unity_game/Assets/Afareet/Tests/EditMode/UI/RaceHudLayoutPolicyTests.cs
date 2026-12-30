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
        public void ToastAndTouchRowDoNotOverlapAndSteerTargetsAreLarge()
        {
            // Duplicate speed/spirit panels are gone (gauge owns both);
            // the toast banner sits above the touch row, clear of it.
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.ToastRect.yMin,
                RaceHudLayoutPolicy.TouchRowBottom + RaceHudLayoutPolicy.TouchRowHeight);
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.TouchRowHeight, RaceHudLayoutPolicy.MinimumTouchTarget);
            var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(1232f, 0f);
            Assert.GreaterOrEqual(layout.Left.width, 110f);
            Assert.GreaterOrEqual(layout.Right.width, 110f);
            Assert.GreaterOrEqual(layout.Left.height, 88f);
            // PHOTO clear of minimap (top-left) and pause/time (top-right).
            Assert.Greater(RaceHudLayoutPolicy.PhotoButtonRect.xMin, 900f);
            Assert.IsFalse(RaceHudLayoutPolicy.RectsOverlap(
                RaceHudLayoutPolicy.PhotoButtonRect, RaceHudLayoutPolicy.PauseButtonRect));
            Assert.IsFalse(RaceHudLayoutPolicy.RectsOverlap(
                RaceHudLayoutPolicy.PhotoButtonRect, RaceHudLayoutPolicy.TimePanelRect));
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
            Assert.AreEqual("240", RaceHudLayoutPolicy.FormatSpeedKph(1400f));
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

        [Test]
        public void TouchButtonsFitUsableWidthWithoutOverlap()
        {
            foreach (var usable in new[] { 1280f, 1024f, 800f, 640f })
            {
                var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(usable, 100f);
                var rects = new[]
                {
                    layout.Left, layout.Right, layout.BrakeReverse, layout.Recover,
                    layout.Drift, layout.Nitro, layout.Throttle
                };
                foreach (var rect in rects)
                {
                    Assert.GreaterOrEqual(rect.xMin, 0f, $"usable={usable}");
                    Assert.LessOrEqual(rect.xMax, usable + .01f, $"usable={usable}");
                    Assert.AreEqual(RaceHudLayoutPolicy.TouchRowHeight, rect.height, .01f);
                }
                for (var i = 0; i < rects.Length; i++)
                for (var j = i + 1; j < rects.Length; j++)
                    Assert.IsFalse(RaceHudLayoutPolicy.RectsOverlap(rects[i], rects[j]),
                        $"usable={usable} rects {i}/{j}");
            }
        }

        [Test]
        public void ButtonLabelsFitTheirBoxesInEnglishAndArabic()
        {
            // The device-video truncation: "BRAKE / REV" at fixed 21pt in a
            // 132-wide box rendered as "RAKE / RE".
            var brake = RaceHudLayoutPolicy.FitFontSize("BRAKE / REV", 132f, 21);
            Assert.Less(brake, 21);
            Assert.GreaterOrEqual(brake, RaceHudLayoutPolicy.TouchButtonMinFontSize);
            Assert.AreEqual(21, RaceHudLayoutPolicy.FitFontSize("GO", 148f, 21));
            // Arabic recover label (longest localized button text).
            var recoverAr = RaceHudLayoutPolicy.FitFontSize(
                "\u0627\u0633\u062a\u0639\u0627\u062f\u0629", 132f, 21);
            Assert.GreaterOrEqual(recoverAr, RaceHudLayoutPolicy.TouchButtonMinFontSize);
            Assert.LessOrEqual(recoverAr, 21);
            // Narrow scaled-down button still gets a readable fitted size.
            var narrow = RaceHudLayoutPolicy.ComputeTouchButtonLayout(640f, 0f);
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.FitFontSize("BRAKE / REV", narrow.BrakeReverse.width, 21),
                RaceHudLayoutPolicy.TouchButtonMinFontSize);
        }

        [Test]
        public void PositionAndSpiritReadoutsAreClamped()
        {
            Assert.AreEqual(1, RaceHudLayoutPolicy.ClampPosition(0));
            Assert.AreEqual(4, RaceHudLayoutPolicy.ClampPosition(9));
            Assert.AreEqual(3, RaceHudLayoutPolicy.ClampPosition(3));
            Assert.AreEqual(100, RaceHudLayoutPolicy.SpiritPercent(1f));
            Assert.AreEqual(50, RaceHudLayoutPolicy.SpiritPercent(.5f));
            Assert.AreEqual(0, RaceHudLayoutPolicy.SpiritPercent(-.2f));
            Assert.AreEqual(0, RaceHudLayoutPolicy.SpiritPercent(float.NaN));
        }

        [Test]
        public void DebugOverlayNeverShowsInPlayerBuilds()
        {
            Assert.IsTrue(RaceHudLayoutPolicy.DebugOverlayVisible(true, false, false));
            Assert.IsFalse(RaceHudLayoutPolicy.DebugOverlayVisible(false, false, false));
            Assert.IsFalse(RaceHudLayoutPolicy.DebugOverlayVisible(false, true, false));
            Assert.IsTrue(RaceHudLayoutPolicy.DebugOverlayVisible(false, true, true));
        }
    }
}
