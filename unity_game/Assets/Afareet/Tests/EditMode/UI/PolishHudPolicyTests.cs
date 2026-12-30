using Afareet.UI;
using Afareet.UI.Polish;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.UI
{
    public sealed class PolishHudPolicyTests
    {
        [Test]
        public void GaugeNeedleAndArcSweep()
        {
            Assert.AreEqual(135f, PolishHudPolicy.NeedleAngleDegrees(0f), 0.01f);
            Assert.AreEqual(-135f,
                PolishHudPolicy.NeedleAngleDegrees(PolishHudPolicy.GaugeMaxKph), 0.01f);
            Assert.AreEqual(0f,
                PolishHudPolicy.NeedleAngleDegrees(
                    PolishHudPolicy.GaugeMaxKph * 0.5f), 0.01f);
            Assert.AreEqual(0f, PolishHudPolicy.ArcFill(0f), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.ArcFill(999f), 0.001f);
            Assert.AreEqual(0f, PolishHudPolicy.ArcFill(float.NaN), 0.001f);
            // Reverse speed reads as magnitude, like the digital readout.
            Assert.Greater(PolishHudPolicy.Gauge01(-110f), 0.4f);
        }

        [Test]
        public void RpmAndPulse()
        {
            Assert.Less(PolishHudPolicy.Rpm01(0f, 0f, false), 0.2f);
            Assert.Greater(PolishHudPolicy.Rpm01(180f, 1f, false), 0.8f);
            Assert.IsTrue(PolishHudPolicy.RpmRedline(
                PolishHudPolicy.Rpm01(60f, 1f, nitroActive: true)));
            Assert.AreEqual(1f, PolishHudPolicy.BarPulse(1.23f, false), 0.001f);
            var pulse = PolishHudPolicy.BarPulse(0.4f, true);
            Assert.GreaterOrEqual(pulse, 0.75f);
            Assert.LessOrEqual(pulse, 1.25f);
        }

        [Test]
        public void PositionPopAndDelta()
        {
            Assert.AreEqual(1, PolishHudPolicy.PositionDelta(3, 2, 4));
            Assert.AreEqual(-2, PolishHudPolicy.PositionDelta(1, 3, 4));
            Assert.AreEqual(0, PolishHudPolicy.PositionDelta(0, 2, 4));
            Assert.AreEqual(0, PolishHudPolicy.PositionDelta(2, 9, 4));
            Assert.AreEqual(1f, PolishHudPolicy.PositionPopScale(0f), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.PositionPopScale(1f), 0.001f);
            Assert.Greater(PolishHudPolicy.PositionPopScale(0.55f), 1f); // overshoot
            Assert.AreEqual("1ST", PolishHudPolicy.Ordinal(1));
            Assert.AreEqual("2ND", PolishHudPolicy.Ordinal(2));
            Assert.AreEqual("4TH", PolishHudPolicy.Ordinal(4));
            Assert.AreEqual("11TH", PolishHudPolicy.Ordinal(11));
        }

        [Test]
        public void SplitFormattingAndImprovement()
        {
            Assert.AreEqual("12.34", PolishHudPolicy.FormatSplit(12.34f, -1f));
            Assert.AreEqual("-1.24", PolishHudPolicy.FormatSplit(11.10f, 12.34f));
            Assert.AreEqual("+0.87", PolishHudPolicy.FormatSplit(13.21f, 12.34f));
            Assert.IsTrue(PolishHudPolicy.SplitImproved(11f, 12f));
            Assert.IsFalse(PolishHudPolicy.SplitImproved(13f, 12f));
            Assert.IsFalse(PolishHudPolicy.SplitImproved(11f, -1f));
        }

        [Test]
        public void WrongWayPulseSteadyUnderReducedMotion()
        {
            var a = PolishHudPolicy.WrongWayPulseAlpha(0.1f, true);
            var b = PolishHudPolicy.WrongWayPulseAlpha(2.7f, true);
            Assert.AreEqual(a, b, 0.001f);
            var blink = PolishHudPolicy.WrongWayPulseAlpha(0.3f, false);
            Assert.GreaterOrEqual(blink, 0.25f);
            Assert.LessOrEqual(blink, 0.85f);
        }

        [Test]
        public void StartLightsSequence()
        {
            Assert.AreEqual(1, PolishHudPolicy.StartRedLamps("3"));
            Assert.AreEqual(2, PolishHudPolicy.StartRedLamps("2"));
            Assert.AreEqual(3, PolishHudPolicy.StartRedLamps("1"));
            Assert.AreEqual(0, PolishHudPolicy.StartRedLamps("GO!"));
            Assert.AreEqual(-1, PolishHudPolicy.StartRedLamps(""));
            Assert.AreEqual(-1, PolishHudPolicy.StartRedLamps(null));
            Assert.IsTrue(PolishHudPolicy.StartGreenLit("GO!"));
            Assert.IsFalse(PolishHudPolicy.StartGreenLit("1"));
            Assert.Greater(PolishHudPolicy.StartBeepPitch("GO!"),
                PolishHudPolicy.StartBeepPitch("3"));
        }

        [Test]
        public void FinishSlowMoConfettiEntrance()
        {
            Assert.AreEqual(1f, PolishHudPolicy.FinishTimeScale(0.45f, true), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.FinishTimeScale(-1f, false), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.FinishTimeScale(2f, false), 0.001f);
            var mid = PolishHudPolicy.FinishTimeScale(
                PolishHudPolicy.FinishSlowMoSeconds * 0.5f, false);
            Assert.Less(mid, 0.5f);
            Assert.Greater(mid, 0.2f);
            Assert.Greater(PolishHudPolicy.ConfettiCount(1, 4),
                PolishHudPolicy.ConfettiCount(4, 4));
            Assert.AreEqual(0, PolishHudPolicy.ConfettiCount(0, 4));
            Assert.AreEqual(1f, PolishHudPolicy.ResultsEntrance01(0f, true), 0.001f);
            Assert.AreEqual(0f, PolishHudPolicy.ResultsEntrance01(0f, false), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.ResultsEntrance01(2f, false), 0.001f);
        }

        [Test]
        public void MinimapProjectionPreservesAspectAndClamps()
        {
            var min = new Vector2(-100f, -50f);
            var max = new Vector2(100f, 50f);
            var size = new Vector2(164f, 112f);
            var centre = PolishHudPolicy.MinimapProject(
                Vector2.zero, min, max, size, 10f);
            Assert.AreEqual(0f, centre.x, 0.01f);
            Assert.AreEqual(0f, centre.y, 0.01f);
            var east = PolishHudPolicy.MinimapProject(
                new Vector2(100f, 0f), min, max, size, 10f);
            var north = PolishHudPolicy.MinimapProject(
                new Vector2(0f, 50f), min, max, size, 10f);
            Assert.Greater(east.x, 60f);
            Assert.Greater(north.y, 30f);
            // Aspect preserved: 200m span vs 100m span -> x reach ~2x y reach
            // is bounded by the smaller scale, so north stays inside.
            Assert.LessOrEqual(north.y, size.y * 0.5f);
            var far = PolishHudPolicy.MinimapProject(
                new Vector2(10000f, 10000f), min, max, size, 10f);
            Assert.LessOrEqual(Mathf.Abs(far.x), size.x * 0.5f);
            Assert.LessOrEqual(Mathf.Abs(far.y), size.y * 0.5f);
            Assert.AreEqual(Vector2.zero, PolishHudPolicy.MinimapProject(
                new Vector2(5f, 5f), Vector2.zero, Vector2.zero, size, 10f));
            Assert.AreEqual(1, PolishHudPolicy.MinimapStride(40, 56));
            Assert.AreEqual(2, PolishHudPolicy.MinimapStride(72, 56));
        }

        [Test]
        public void NameplateFadeOcclusionAndNames()
        {
            Assert.AreEqual(0f, PolishHudPolicy.NameplateAlpha(3f, false), 0.001f);
            Assert.AreEqual(1f, PolishHudPolicy.NameplateAlpha(30f, false), 0.001f);
            Assert.AreEqual(0f, PolishHudPolicy.NameplateAlpha(150f, false), 0.001f);
            var occluded = PolishHudPolicy.NameplateAlpha(30f, true);
            Assert.Greater(occluded, 0f);
            Assert.Less(occluded, 0.3f);
            Assert.Greater(PolishHudPolicy.NameplateScale(10f),
                PolishHudPolicy.NameplateScale(100f));
            Assert.AreEqual("SAQR", PolishHudPolicy.RivalName(0, false));
            Assert.AreNotEqual(PolishHudPolicy.RivalName(0, false),
                PolishHudPolicy.RivalName(0, true));
            Assert.AreEqual(PolishHudPolicy.RivalName(0, false),
                PolishHudPolicy.RivalName(6, false)); // wraps
            Assert.AreEqual(PolishHudPolicy.RivalName(5, false),
                PolishHudPolicy.RivalName(-1, false));
        }

        [Test]
        public void PolishLayoutClearsProductionHud()
        {
            Assert.IsTrue(PolishHudPolicy.PolishLayoutValid(out var failure),
                failure);
        }

        [Test]
        public void MinimapAndGaugeAreCompactAndCornerPlaced()
        {
            // Minimap top-left with position integrated (was 180x150
            // under a separate 210x58 position panel).
            Assert.AreEqual(132f, PolishHudPolicy.MinimapRect.width, .01f);
            Assert.AreEqual(104f, PolishHudPolicy.MinimapRect.height, .01f);
            Assert.AreEqual(RaceHudLayoutPolicy.EdgeMargin,
                PolishHudPolicy.MinimapRect.xMin, .01f);
            Assert.AreEqual(720f - RaceHudLayoutPolicy.TopMargin,
                PolishHudPolicy.MinimapRect.yMax, .01f);
            Assert.AreEqual(PolishHudPolicy.MinimapRect,
                RaceHudLayoutPolicy.PositionPanelRect);
            // Compact speedo bottom-right above both touch tiers
            // (was 180 wide x 224 tall backing).
            Assert.AreEqual(132f, PolishHudPolicy.GaugeRect.width, .01f);
            Assert.AreEqual(108f, PolishHudPolicy.GaugeRect.height, .01f);
            Assert.GreaterOrEqual(PolishHudPolicy.GaugeRect.yMin,
                RaceHudLayoutPolicy.RightTouchClusterRect.yMax);
            Assert.AreEqual(1280f - RaceHudLayoutPolicy.EdgeMargin,
                PolishHudPolicy.GaugeRect.xMax, .01f);
            Assert.Less(PolishHudPolicy.GaugeRect.yMax, 720f * .5f);
            // Start lights smaller and clear of the banner chip.
            Assert.AreEqual(240f, PolishHudPolicy.StartLightsRect.width, .01f);
            Assert.Less(PolishHudPolicy.StartLightsRect.yMax,
                RaceHudLayoutPolicy.WrongWayRect.yMin);
        }
    }
}
