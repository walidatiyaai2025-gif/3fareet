using System;
using System.Globalization;
using Afareet.Race;
using UnityEngine;

namespace Afareet.UI
{
    /// <summary>
    /// Pure layout/formatting rules for the race HUD (U3D-UI-001/002).
    /// One source of truth so the uGUI telemetry panels, the pause button and
    /// the IMGUI touch row can never be placed on top of each other again:
    /// previously the pause button covered the time panel (both anchored
    /// top-right at the same offset) and the bottom speed/spirit panels sat
    /// underneath the touch controls.
    /// All geometry is in the 1280x720 reference space both canvases use.
    /// </summary>
    public static class RaceHudLayoutPolicy
    {
        public const float ReferenceWidth = 1280f;
        public const float ReferenceHeight = 720f;
        public const float EdgeMargin = 24f;
        public const float TopPanelHeight = 58f;
        public const float PauseButtonHeight = 56f;
        public const float PanelGap = 12f;

        // Touch row (PrototypeHud): buttons sit TouchRowBottom above the safe
        // bottom edge and are TouchRowHeight tall. Bottom telemetry panels
        // must start above that row, never behind the driver's thumbs.
        public const float TouchRowBottom = 20f;
        public const float TouchRowHeight = 76f;
        public const float BottomPanelBottom = TouchRowBottom + TouchRowHeight + 16f;

        // Smallest acceptable touch target in reference units (~9mm on the
        // HONOR-class target once the canvas scaler is applied).
        public const float MinimumTouchTarget = 64f;

        public const float MinimumTextScale = .85f;
        public const float MaximumTextScale = 1.3f;

        /// <summary>Telemetry belongs to the driving frame only: hidden on the
        /// start screen, behind pause/results panels, so it never obstructs.</summary>
        public static bool TelemetryVisible(RaceRoundPhase phase, bool isPaused) =>
            !isPaused && (phase == RaceRoundPhase.Countdown || phase == RaceRoundPhase.Racing);

        /// <summary>Pause sits below the time panel instead of covering it.</summary>
        public static float PauseButtonTopOffset =>
            -(EdgeMargin + TopPanelHeight + PanelGap);

        /// <summary>
        /// Safe-area anchor fractions with degenerate-input guards: a zero or
        /// inverted screen/safe rect falls back to the full screen instead of
        /// dividing by zero or producing inverted anchors on foldables,
        /// split-screen and orientation flips.
        /// </summary>
        public static void SafeAreaAnchors(
            Rect safeArea, int screenWidth, int screenHeight,
            out Vector2 anchorMin, out Vector2 anchorMax)
        {
            anchorMin = Vector2.zero;
            anchorMax = Vector2.one;
            if (screenWidth <= 0 || screenHeight <= 0)
                return;
            if (safeArea.width <= 0f || safeArea.height <= 0f)
                return;

            anchorMin = new Vector2(
                Mathf.Clamp01(safeArea.xMin / screenWidth),
                Mathf.Clamp01(safeArea.yMin / screenHeight));
            anchorMax = new Vector2(
                Mathf.Clamp01(safeArea.xMax / screenWidth),
                Mathf.Clamp01(safeArea.yMax / screenHeight));
            if (anchorMax.x <= anchorMin.x || anchorMax.y <= anchorMin.y)
            {
                anchorMin = Vector2.zero;
                anchorMax = Vector2.one;
            }
        }

        public static float ClampTextScale(float requestedScale)
        {
            if (float.IsNaN(requestedScale) || float.IsInfinity(requestedScale))
                return 1f;
            return Mathf.Clamp(requestedScale, MinimumTextScale, MaximumTextScale);
        }

        public static int ScaledFontSize(int baseFontSize, float requestedScale) =>
            Mathf.Max(1, Mathf.RoundToInt(baseFontSize * ClampTextScale(requestedScale)));

        /// <summary>m:ss.t race clock; non-finite/negative input reads 0:00.0
        /// instead of leaking NaN into the HUD.</summary>
        public static string FormatRaceTime(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f)
                seconds = 0f;
            var minutes = (int)(seconds / 60f);
            var remainder = seconds - minutes * 60f;
            return string.Format(
                CultureInfo.InvariantCulture, "{0}:{1:00.0}", minutes, remainder);
        }

        public static string FormatSpeedKph(float speedKph)
        {
            if (float.IsNaN(speedKph) || float.IsInfinity(speedKph))
                speedKph = 0f;
            var magnitude = Mathf.Clamp(Mathf.Abs(speedKph), 0f, 999f);
            return Mathf.RoundToInt(magnitude).ToString("000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Multi-touch steering: holding both steer buttons cancels out
        /// instead of "last touch processed wins", which depended on the
        /// order Unity happened to report the touches that frame.
        /// </summary>
        public static int ResolveSteerDirection(bool leftHeld, bool rightHeld)
        {
            if (leftHeld == rightHeld)
                return 0;
            return leftHeld ? -1 : 1;
        }

        public static bool RectsOverlap(Rect a, Rect b)
        {
            const float epsilon = .01f;
            return a.xMin < b.xMax - epsilon && b.xMin < a.xMax - epsilon &&
                   a.yMin < b.yMax - epsilon && b.yMin < a.yMax - epsilon;
        }

        // Reference-space rects (origin bottom-left, matching uGUI anchors).
        public static Rect PositionPanelRect =>
            new(EdgeMargin, ReferenceHeight - EdgeMargin - TopPanelHeight, 210f, TopPanelHeight);

        public static Rect TimePanelRect =>
            new(ReferenceWidth - EdgeMargin - 210f, ReferenceHeight - EdgeMargin - TopPanelHeight, 210f, TopPanelHeight);

        public static Rect PauseButtonRect =>
            new(ReferenceWidth - EdgeMargin - 150f,
                ReferenceHeight + PauseButtonTopOffset - PauseButtonHeight, 150f, PauseButtonHeight);

        public static Rect SpeedPanelRect =>
            new(ReferenceWidth - EdgeMargin - 230f, BottomPanelBottom, 230f, 105f);

        public static Rect SpiritPanelRect =>
            new(EdgeMargin, BottomPanelBottom, 275f, 74f);

        // Touch clusters mirror PrototypeHud's button geometry.
        public static Rect LeftTouchClusterRect =>
            new(24f, TouchRowBottom, 484f, TouchRowHeight);

        public static Rect RightTouchClusterRect =>
            new(ReferenceWidth - 420f, TouchRowBottom, 396f, TouchRowHeight);

        /// <summary>
        /// The whole reference layout is valid only if no telemetry panel,
        /// pause button or touch cluster overlaps another and everything
        /// stays inside the reference frame.
        /// </summary>
        public static bool ValidateReferenceLayout(out string failure)
        {
            var rects = new[]
            {
                PositionPanelRect, TimePanelRect, PauseButtonRect,
                SpeedPanelRect, SpiritPanelRect,
                LeftTouchClusterRect, RightTouchClusterRect
            };
            for (var i = 0; i < rects.Length; i++)
            {
                var rect = rects[i];
                if (rect.xMin < 0f || rect.yMin < 0f ||
                    rect.xMax > ReferenceWidth || rect.yMax > ReferenceHeight)
                {
                    failure = $"rect {i} escapes the reference frame: {rect}";
                    return false;
                }
                for (var j = i + 1; j < rects.Length; j++)
                {
                    if (!RectsOverlap(rect, rects[j]))
                        continue;
                    failure = $"rects {i} and {j} overlap: {rect} vs {rects[j]}";
                    return false;
                }
            }
            if (TouchRowHeight < MinimumTouchTarget)
            {
                failure = "touch row is below the minimum touch target";
                return false;
            }
            failure = string.Empty;
            return true;
        }
    }
}
