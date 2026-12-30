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
        public void TopRightRowIsOneCleanLineTimePhotoPause()
        {
            // g95: time chip / PHOTO / pause icon share one top row,
            // visuals 84x40 / 64x40 / 48x40 (was 210x58 + 150x52 +
            // 150x56 stacked), hit rects padded and non-overlapping.
            Assert.AreEqual(84f, RaceHudLayoutPolicy.TimePanelRect.width, .01f);
            Assert.AreEqual(40f, RaceHudLayoutPolicy.TimePanelRect.height, .01f);
            Assert.AreEqual(64f, RaceHudLayoutPolicy.PhotoVisualRect.width, .01f);
            Assert.AreEqual(48f, RaceHudLayoutPolicy.PauseVisualRect.width, .01f);
            Assert.AreEqual(40f, RaceHudLayoutPolicy.PauseVisualRect.height, .01f);
            Assert.AreEqual(
                RaceHudLayoutPolicy.TimePanelRect.yMin,
                RaceHudLayoutPolicy.PhotoVisualRect.yMin, .01f);
            Assert.AreEqual(
                RaceHudLayoutPolicy.PhotoVisualRect.yMin,
                RaceHudLayoutPolicy.PauseVisualRect.yMin, .01f);
            Assert.Less(RaceHudLayoutPolicy.TimePanelRect.xMax,
                RaceHudLayoutPolicy.PhotoVisualRect.xMin);
            Assert.Less(RaceHudLayoutPolicy.PhotoVisualRect.xMax,
                RaceHudLayoutPolicy.PauseVisualRect.xMin);
            Assert.IsFalse(RaceHudLayoutPolicy.RectsOverlap(
                RaceHudLayoutPolicy.PhotoButtonRect,
                RaceHudLayoutPolicy.PauseButtonRect));
            // Hit rects tile exactly: no dead gap, no double-hit zone.
            Assert.AreEqual(RaceHudLayoutPolicy.PhotoButtonRect.xMax,
                RaceHudLayoutPolicy.PauseButtonRect.xMin, .01f);
            Assert.GreaterOrEqual(RaceHudLayoutPolicy.PhotoButtonRect.height,
                RaceHudLayoutPolicy.MinimumTouchTarget);
            Assert.GreaterOrEqual(RaceHudLayoutPolicy.PauseButtonRect.height,
                RaceHudLayoutPolicy.MinimumTouchTarget);
            // Banner intro/chip clear the whole top-right row.
            Assert.Less(RaceHudLayoutPolicy.BannerIntroRect.xMax,
                RaceHudLayoutPolicy.TimePanelRect.xMin);
            Assert.Less(RaceHudLayoutPolicy.BannerChipRect.width,
                RaceHudLayoutPolicy.BannerIntroRect.width);
        }

        [Test]
        public void ToastClearsTouchTiersAndVisualsShrankHitsDidNot()
        {
            Assert.GreaterOrEqual(RaceHudLayoutPolicy.ToastRect.yMin,
                RaceHudLayoutPolicy.BottomPanelBottom);
            Assert.AreEqual(84f, RaceHudLayoutPolicy.MinimumTouchTarget, .01f);
            // Reference usable width: 1280 - 2*EdgeMargin.
            var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(1248f, 622f);
            // Ergonomic thumb targets (playtest defect): steer visual
            // 116x92, raised off the bottom edge, real gap between
            // LEFT and RIGHT so one thumb cannot bridge both.
            Assert.AreEqual(116f, layout.LeftVisual.width, .01f);
            Assert.AreEqual(92f, layout.LeftVisual.height, .01f);
            Assert.AreEqual(92f, layout.ThrottleVisual.height, .01f);
            Assert.AreEqual(48f, layout.DriftVisual.height, .01f);
            Assert.AreEqual(48f, layout.NitroVisual.height, .01f);
            Assert.GreaterOrEqual(
                layout.Right.xMin - layout.Left.xMax, 16f);
            Assert.GreaterOrEqual(RaceHudLayoutPolicy.TouchRowBottom, 24f);
            Assert.AreEqual(32f, layout.RecoverVisual.height, .01f);
            // ...while every hit rect stays >=44dp-equivalent tall.
            foreach (var hit in new[]
                     {
                         layout.Left, layout.Right, layout.BrakeReverse,
                         layout.Recover, layout.Drift, layout.Nitro,
                         layout.Throttle
                     })
            {
                Assert.GreaterOrEqual(hit.height,
                    RaceHudLayoutPolicy.MinimumTouchTarget);
                Assert.GreaterOrEqual(hit.width,
                    RaceHudLayoutPolicy.MinimumTouchTarget);
            }
            // Steer left, pedals right, DRIFT/SPIRIT above the pedals
            // (IMGUI y grows downward, so above = smaller y), recover
            // above steer, centre bottom completely clear.
            Assert.Less(layout.Right.xMax, 300f);
            Assert.Greater(layout.BrakeReverse.xMin, 948f);
            Assert.Less(layout.Drift.yMax, layout.BrakeReverse.yMin + 1f);
            Assert.AreEqual(layout.BrakeReverse.xMin, layout.Drift.xMin, .01f);
            Assert.AreEqual(layout.Throttle.xMin, layout.Nitro.xMin, .01f);
            Assert.Less(layout.Recover.yMax, layout.Left.yMin + 1f);
            Assert.Greater(layout.BrakeReverse.xMin - layout.Right.xMax, 600f);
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
            // 1248 = 16:9 reference, wider = wider phones (centre opens
            // up), narrower = taller phones / foldables / split-screen.
            foreach (var usable in new[] { 1600f, 1248f, 1024f, 800f, 640f, 480f, 400f })
            {
                var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(usable, 500f);
                var rects = new[]
                {
                    layout.Left, layout.Right, layout.BrakeReverse, layout.Recover,
                    layout.Drift, layout.Nitro, layout.Throttle
                };
                foreach (var rect in rects)
                {
                    Assert.GreaterOrEqual(rect.xMin, 0f, $"usable={usable}");
                    Assert.LessOrEqual(rect.xMax, usable + .01f, $"usable={usable}");
                    // Hit heights never scale down with width.
                    Assert.GreaterOrEqual(rect.height,
                        RaceHudLayoutPolicy.MinimumTouchTarget,
                        $"usable={usable}");
                }
                if (usable >= 480f)
                    foreach (var rect in rects)
                        Assert.GreaterOrEqual(rect.width,
                            RaceHudLayoutPolicy.MinimumTouchTarget,
                            $"usable={usable}");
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
            var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(1248f, 0f);
            var baseSize = RaceHudLayoutPolicy.TouchButtonBaseFontSize;
            Assert.AreEqual(16, baseSize);
            var brake = RaceHudLayoutPolicy.FitFontSize(
                "BRAKE / REV", layout.BrakeReverseVisual.width, baseSize);
            Assert.Less(brake, baseSize);
            Assert.GreaterOrEqual(brake, RaceHudLayoutPolicy.TouchButtonMinFontSize);
            Assert.AreEqual(baseSize, RaceHudLayoutPolicy.FitFontSize(
                "GO", layout.ThrottleVisual.width, baseSize));
            Assert.AreEqual(baseSize, RaceHudLayoutPolicy.FitFontSize(
                "SPIRIT", layout.NitroVisual.width, baseSize));
            Assert.AreEqual(baseSize, RaceHudLayoutPolicy.FitFontSize(
                "DRIFT", layout.DriftVisual.width, baseSize));
            // Arabic labels preserved and fitted at the small sizes.
            foreach (var label in new[]
                     {
                         "\u0641\u0631\u0627\u0645\u0644", // brake
                         "\u0627\u0646\u0637\u0644\u0642", // go
                         "\u0627\u0644\u0639\u0641\u0631\u064a\u062a", // spirit
                         "\u062f\u0631\u064a\u0641\u062a", // drift
                         "\u0627\u0633\u062a\u0639\u0627\u062f\u0629", // recover
                     })
            {
                var fitted = RaceHudLayoutPolicy.FitFontSize(
                    label, layout.BrakeReverseVisual.width, baseSize);
                Assert.GreaterOrEqual(fitted,
                    RaceHudLayoutPolicy.TouchButtonMinFontSize, label);
                Assert.LessOrEqual(fitted, baseSize, label);
            }
            // Narrow scaled-down button still gets a readable fitted size.
            var narrow = RaceHudLayoutPolicy.ComputeTouchButtonLayout(640f, 0f);
            Assert.GreaterOrEqual(
                RaceHudLayoutPolicy.FitFontSize(
                    "BRAKE / REV", narrow.BrakeReverseVisual.width, baseSize),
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
        public void PhotoModeOnlyOpensInLiveRacingAndForceExitsOtherwise()
        {
            // Opens only from live, unpaused racing with no menu above.
            Assert.IsTrue(RaceHudLayoutPolicy.PhotoModeCanOpen(
                RaceRoundPhase.Racing, false, false));
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeCanOpen(
                RaceRoundPhase.Racing, true, false));
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeCanOpen(
                RaceRoundPhase.Countdown, false, false));
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeCanOpen(
                RaceRoundPhase.Results, false, false));
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeCanOpen(
                RaceRoundPhase.Racing, false, true));

            // Active photo mode force-exits on pause/results/menu so the
            // CAPTURE/EXIT panel + orbit banner can never stick over a
            // running race (pause->resume timeScale defect).
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeMustExit(
                true, RaceRoundPhase.Racing, false, false));
            Assert.IsTrue(RaceHudLayoutPolicy.PhotoModeMustExit(
                true, RaceRoundPhase.Racing, true, false));
            Assert.IsTrue(RaceHudLayoutPolicy.PhotoModeMustExit(
                true, RaceRoundPhase.Results, false, false));
            Assert.IsTrue(RaceHudLayoutPolicy.PhotoModeMustExit(
                true, RaceRoundPhase.Countdown, false, false));
            Assert.IsTrue(RaceHudLayoutPolicy.PhotoModeMustExit(
                true, RaceRoundPhase.Racing, false, true));
            // Inactive photo mode never needs an exit.
            Assert.IsFalse(RaceHudLayoutPolicy.PhotoModeMustExit(
                false, RaceRoundPhase.Results, true, true));
        }

        [Test]
        public void SteeringButtonsHaveTextLabelsInBothLocales()
        {
            Assert.AreEqual("LEFT", RuntimeLocalization.Text("left", false));
            Assert.AreEqual("RIGHT", RuntimeLocalization.Text("right", false));
            Assert.IsFalse(string.IsNullOrWhiteSpace(
                RuntimeLocalization.Text("left", true)));
            Assert.IsFalse(string.IsNullOrWhiteSpace(
                RuntimeLocalization.Text("right", true)));
            // Every touch-button label fits its visual at a readable size.
            var layout = RaceHudLayoutPolicy.ComputeTouchButtonLayout(1248f, 622f);
            foreach (var (label, visual) in new[]
                     {
                         ("LEFT", layout.LeftVisual),
                         ("RIGHT", layout.RightVisual),
                         ("BRAKE\nREV", layout.BrakeReverseVisual),
                         ("DRIFT", layout.DriftVisual),
                         ("SPIRIT", layout.NitroVisual),
                         ("GO", layout.ThrottleVisual),
                     })
            {
                Assert.GreaterOrEqual(
                    RaceHudLayoutPolicy.FitFontSize(label, visual.width,
                        RaceHudLayoutPolicy.TouchButtonBaseFontSize),
                    RaceHudLayoutPolicy.TouchButtonMinFontSize, label);
            }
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
