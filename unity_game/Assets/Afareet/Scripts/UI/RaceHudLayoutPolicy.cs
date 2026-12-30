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
        public const float TouchRowHeight = 92f;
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
            // Vehicle top speed is ~173 km/h (190 boosted); cap the readout at a
            // sane 240 so a physics spike never shows an absurd 999.
            var magnitude = Mathf.Clamp(Mathf.Abs(speedKph), 0f, 240f);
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

        // Single-owner telemetry (playtest declutter): speed + spirit live
        // ONLY in the RacePolishHud gauge (bottom-right, above the touch
        // row). ProductionRaceHud owns position/time/wrong-way only; the
        // old duplicate speed/spirit panels here are gone. GaugeRect in
        // PolishHudPolicy is the one speed/spirit rect.
        public static Rect PhotoButtonRect =>
            new(ReferenceWidth - EdgeMargin - 150f, 510f, 150f, 52f);

        // Achievement/leaderboard toast: bottom-centre above the touch
        // row, clear of the menu title, start lights and wrong-way banner.
        public static Rect ToastRect =>
            new(ReferenceWidth * .5f - 280f, BottomPanelBottom + 8f, 560f, 92f);

        // Touch clusters mirror PrototypeHud's button geometry.
        public static Rect LeftTouchClusterRect =>
            new(24f, TouchRowBottom, 532f, TouchRowHeight);

        public static Rect RightTouchClusterRect =>
            new(ReferenceWidth - 24f - 416f, TouchRowBottom, 416f, TouchRowHeight);


        // ---- Touch-button layout (device-video fix) ----
        // Preferred widths at the 1280 reference. Labels such as
        // "BRAKE / REV" at the old fixed 21pt were wider than their 132-wide
        // box and IMGUI clipped them symmetrically ("RAKE / RE" on device).
        // The row now shrinks proportionally on narrow usable widths and
        // every label gets a fitted font size (FitFontSize) so text can
        // never be wider than its button, in English or Arabic.
        public const float TouchButtonGap = 12f;
        public const float TouchClusterCenterGap = 24f;
        public const int TouchButtonBaseFontSize = 21;
        public const int TouchButtonMinFontSize = 11;

        public struct TouchButtonLayout
        {
            public Rect Left;
            public Rect Right;
            public Rect BrakeReverse;
            public Rect Recover;
            public Rect Drift;
            public Rect Nitro;
            public Rect Throttle;
        }

        /// <summary>IMGUI-space rects (origin top-left of the safe area).
        /// Left cluster grows from x=0, right cluster ends at usableWidth;
        /// both scale down together when the usable width cannot hold the
        /// preferred widths plus the centre gap, so clusters never overlap
        /// or leave the safe area on narrow/foldable/split-screen widths.</summary>
        public static TouchButtonLayout ComputeTouchButtonLayout(float usableWidth, float rowY)
        {
            if (float.IsNaN(usableWidth) || usableWidth < 320f)
                usableWidth = 320f;
            // Steering targets enlarged (116x92): the old 92x76 buttons
            // with a 21pt '<' glyph read as tiny/broken on device.
            float[] preferred = { 116f, 116f, 132f, 132f, 112f, 132f, 148f };
            var gaps = TouchButtonGap * 5f; // 3 left + 2 right internal gaps
            var preferredTotal = gaps + TouchClusterCenterGap;
            foreach (var width in preferred) preferredTotal += width;
            var scale = Mathf.Clamp((usableWidth - gaps - TouchClusterCenterGap) /
                                    (preferredTotal - gaps - TouchClusterCenterGap), .45f, 1f);
            var w = new float[preferred.Length];
            for (var i = 0; i < preferred.Length; i++) w[i] = preferred[i] * scale;

            var layout = new TouchButtonLayout();
            var x = 0f;
            layout.Left = new Rect(x, rowY, w[0], TouchRowHeight); x += w[0] + TouchButtonGap;
            layout.Right = new Rect(x, rowY, w[1], TouchRowHeight); x += w[1] + TouchButtonGap;
            layout.BrakeReverse = new Rect(x, rowY, w[2], TouchRowHeight); x += w[2] + TouchButtonGap;
            layout.Recover = new Rect(x, rowY, w[3], TouchRowHeight);
            var rightX = usableWidth - (w[4] + w[5] + w[6] + TouchButtonGap * 2f);
            layout.Drift = new Rect(rightX, rowY, w[4], TouchRowHeight);
            layout.Nitro = new Rect(rightX + w[4] + TouchButtonGap, rowY, w[5], TouchRowHeight);
            layout.Throttle = new Rect(usableWidth - w[6], rowY, w[6], TouchRowHeight);
            return layout;
        }

        /// <summary>Largest font size (<= base) whose estimated bold-label
        /// width fits the rect. Conservative per-character factors cover
        /// Latin capitals/digits and Arabic; IMGUI has no shrink-to-fit.</summary>
        public static int FitFontSize(string label, float rectWidth, int baseFontSize,
            int minFontSize = TouchButtonMinFontSize)
        {
            if (string.IsNullOrEmpty(label) || rectWidth <= 0f)
                return baseFontSize;
            // Multi-line labels fit by their longest line.
            var factor = 0f;
            var lineFactor = 0f;
            foreach (var c in label)
            {
                if (c == '\n') { factor = Mathf.Max(factor, lineFactor); lineFactor = 0f; continue; }
                lineFactor += c == ' ' ? .35f : c >= '\u0600' && c <= '\u06ff' ? .62f : .68f;
            }
            factor = Mathf.Max(factor, lineFactor);
            if (factor <= 0f) return baseFontSize;
            var fitted = Mathf.FloorToInt((rectWidth - 12f) / factor);
            return Mathf.Clamp(fitted, minFontSize, baseFontSize);
        }

        /// <summary>Position readout clamped into the field; a ranking
        /// glitch must never render "0/4" or "5/4".</summary>
        public static int ClampPosition(int position, int fieldSize = 4) =>
            Mathf.Clamp(position, 1, Mathf.Max(1, fieldSize));

        /// <summary>Spirit percent from the live 0..1 nitro energy.</summary>
        public static int SpiritPercent(float energy01)
        {
            if (float.IsNaN(energy01) || float.IsInfinity(energy01))
                return 0;
            return Mathf.RoundToInt(Mathf.Clamp01(energy01) * 100f);
        }

        /// <summary>Debug readouts are Editor-only by default; a player
        /// build shows one only when it is a debug build AND explicitly
        /// opted in. Release/trial APKs never draw debug text.</summary>
        public static bool DebugOverlayVisible(bool isEditor, bool isDebugBuild, bool optedIn) =>
            isEditor || (isDebugBuild && optedIn);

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
                PhotoButtonRect, ToastRect,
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
