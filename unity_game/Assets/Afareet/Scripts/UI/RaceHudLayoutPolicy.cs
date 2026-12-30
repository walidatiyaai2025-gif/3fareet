using System;
using System.Globalization;
using Afareet.Race;
using UnityEngine;

namespace Afareet.UI
{
    /// <summary>
    /// Pure layout/formatting rules for the race HUD (U3D-UI-001/002,
    /// g95 declutter). One source of truth so the uGUI telemetry, the
    /// pause/photo buttons and the IMGUI touch controls can never be
    /// placed on top of each other again.
    /// All geometry is in the 1280x720 reference space both canvases use.
    ///
    /// g95 concept: clean minimal HUD. Visuals shrank ~40% (touch
    /// 116-148x92 opaque slabs -> 88-100x56 translucent glass, top panels
    /// 210x58 -> 84x40, pause 150x56 -> 48x40 icon) while HIT rects stay
    /// padded to >=84 reference units tall. 720 reference units map to
    /// roughly 380dp of landscape phone height, so 84 units ~= 44dp:
    /// small to look at, still a full-size target to hit. Every *Rect
    /// below is a hit rect unless named *VisualRect.
    /// </summary>
    public static class RaceHudLayoutPolicy
    {
        public const float ReferenceWidth = 1280f;
        public const float ReferenceHeight = 720f;
        public const float EdgeMargin = 16f;
        public const float TopMargin = 14f;
        public const float TopPanelHeight = 40f;
        public const float PauseButtonHeight = 40f; // visual; hit is taller
        public const float PanelGap = 8f;

        // Touch controls (PrototypeHud), two tiers per side.
        // Ergonomics pass (playtest: steer buttons uncomfortable):
        // the main tier is now a real thumb target -- hit 116 tall,
        // visual 92 (was 88/56, ~30dp tall drawn) -- raised 24 units
        // off the bottom edge into the natural thumb arc and clear of
        // the system gesture bar, still inside the safe area (the
        // caller offsets by safeLeft/safeBottom). Secondary tier
        // (recover / DRIFT / SPIRIT) hit 84, visual 48.
        // The centre of the bottom edge stays completely clear.
        public const float TouchRowBottom = 24f;
        public const float TouchRowHeight = 116f;
        public const float TouchVisualHeight = 92f;
        public const float SecondaryTouchRowHeight = 84f;
        public const float SecondaryVisualHeight = 48f;
        public const float TouchTierGap = 4f;
        public const float BottomPanelBottom =
            TouchRowBottom + TouchRowHeight + TouchTierGap +
            SecondaryTouchRowHeight + 8f; // 236: gauge/toast start here

        // Smallest acceptable HIT target in reference units (~44dp, see
        // class summary). Visuals may be smaller; hits may not.
        public const float MinimumTouchTarget = 84f;

        // Translucent dark glass + neon rim, shared by every HUD surface
        // so the road stays visible through the furniture.
        public const float GlassAlpha = .42f;
        public const float GlassActiveAlpha = .58f;
        public const float RimAlpha = .75f;

        public const float MinimumTextScale = .85f;
        public const float MaximumTextScale = 1.3f;

        /// <summary>Telemetry belongs to the driving frame only: hidden on the
        /// start screen, behind pause/results panels, so it never obstructs.</summary>
        public static bool TelemetryVisible(RaceRoundPhase phase, bool isPaused) =>
            !isPaused && (phase == RaceRoundPhase.Countdown || phase == RaceRoundPhase.Racing);

        /// <summary>Photo mode may only open from live, unpaused racing
        /// with no menu/splash/stage-select above the race. The PHOTO
        /// button is visible exactly when this holds.</summary>
        public static bool PhotoModeCanOpen(
            RaceRoundPhase phase, bool isPaused, bool menuShowing) =>
            phase == RaceRoundPhase.Racing && !isPaused && !menuShowing;

        /// <summary>Photo mode must force-exit the moment its opening
        /// conditions stop holding (pause tapped, results, restart to
        /// countdown, a menu opened). Without this, pause-&gt;resume
        /// restored timeScale=1 under the still-visible CAPTURE/EXIT
        /// panel and DRAG TO ORBIT banner, leaving both stuck over the
        /// running race (playtest video defect).</summary>
        public static bool PhotoModeMustExit(
            bool active, RaceRoundPhase phase, bool isPaused, bool menuShowing) =>
            active && !PhotoModeCanOpen(phase, isPaused, menuShowing);

        /// <summary>Pause icon shares the single top-right row with the
        /// time chip and the photo button; nothing stacks or overlaps.</summary>
        public static float PauseButtonTopOffset => -TopMargin;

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
        // Top row, left to right: minimap+position (PolishHudPolicy.
        // MinimapRect, top-left), mode banner (top-centre, intro size
        // below), then time chip / PHOTO / pause icon (top-right).
        // Position no longer has its own 210x58 panel: it is integrated
        // into the minimap header. This alias is that minimap rect, kept
        // so older references resolve to where position actually lives.
        public static Rect PositionPanelRect =>
            new(EdgeMargin, ReferenceHeight - TopMargin - 104f, 132f, 104f);

        public static Rect TimePanelRect =>
            new(1012f, ReferenceHeight - TopMargin - TopPanelHeight,
                84f, TopPanelHeight);

        // Pause: 48x40 icon visual, hit padded down/left/right to
        // 72x84, tiling exactly against the photo hit rect (no overlap,
        // no dead gap a tap can fall into between them).
        public static Rect PauseVisualRect =>
            new(1220f, ReferenceHeight - TopMargin - PauseButtonHeight,
                48f, PauseButtonHeight);
        public static Rect PauseButtonRect =>
            new(1208f, 622f, 72f, SecondaryTouchRowHeight);

        // Single-owner telemetry: speed + spirit live ONLY in the
        // RacePolishHud gauge (bottom-right, above the pedals).
        // PHOTO: 64x40 visual beside pause (was 150x52 under it),
        // hit padded to 104x84.
        public static Rect PhotoVisualRect =>
            new(1124f, ReferenceHeight - TopMargin - TopPanelHeight,
                64f, TopPanelHeight);
        public static Rect PhotoButtonRect =>
            new(1104f, 622f, 104f, SecondaryTouchRowHeight);

        // Mode banner (ModeRaceController): intro size during countdown
        // and the first seconds of racing, then it fades/shrinks to the
        // small chip. Timing lives in RaceUiPresentationPolicy.
        public static Rect BannerIntroRect =>
            new(ReferenceWidth * .5f - 280f,
                ReferenceHeight - 10f - 58f, 560f, 58f);
        public static Rect BannerChipRect =>
            new(ReferenceWidth * .5f - 190f,
                ReferenceHeight - 10f - 34f, 380f, 34f);
        public static Rect WrongWayRect =>
            new(ReferenceWidth * .5f - 150f, 604f, 300f, 44f);

        // Achievement toast: bottom-centre above both touch tiers,
        // clear of the gauge (right) and steer cluster (left).
        public static Rect ToastRect =>
            new(ReferenceWidth * .5f - 200f, BottomPanelBottom, 400f, 56f);

        // Touch cluster hit unions (both tiers) mirror PrototypeHud.
        public static Rect LeftTouchClusterRect =>
            new(EdgeMargin, TouchRowBottom, 272f,
                TouchRowHeight + TouchTierGap + SecondaryTouchRowHeight);

        public static Rect RightTouchClusterRect =>
            new(ReferenceWidth - EdgeMargin - 266f, TouchRowBottom, 266f,
                TouchRowHeight + TouchTierGap + SecondaryTouchRowHeight);


        // ---- Touch-button layout (g95 declutter) ----
        // Two tiers, edges only: steer zones bottom-left, pedals
        // (BRAKE/REV + GO) bottom-right, DRIFT/SPIRIT compact directly
        // above the pedals, RECOVER tiny above the steer zones and only
        // shown when needed (RaceUiPresentationPolicy.RecoverVisible).
        // Fields without the Visual suffix are HIT rects (input);
        // *Visual fields are the small glass rects actually drawn,
        // inset inside their hit rect. Labels get a fitted font size
        // (FitFontSize) so text can never be wider than its visual, in
        // English or Arabic.
        // 16 units between LEFT and RIGHT (was 4): a thumb bridging both
        // buttons cancelled steering / hit the wrong side.
        public const float TouchButtonGap = 16f;
        public const float TouchClusterCenterGap = 24f;
        public const int TouchButtonBaseFontSize = 16;
        public const int TouchButtonMinFontSize = 10;

        public struct TouchButtonLayout
        {
            public Rect Left;
            public Rect Right;
            public Rect BrakeReverse;
            public Rect Recover;
            public Rect Drift;
            public Rect Nitro;
            public Rect Throttle;
            public Rect LeftVisual;
            public Rect RightVisual;
            public Rect BrakeReverseVisual;
            public Rect RecoverVisual;
            public Rect DriftVisual;
            public Rect NitroVisual;
            public Rect ThrottleVisual;
        }

        /// <summary>Glass visual inset inside a hit rect. Main-tier
        /// visuals hug the top of their hit rect and secondary visuals
        /// hug the bottom, so the two drawn tiers sit close together
        /// while their invisible hit padding extends away from each
        /// other (down to the screen edge / up into empty road).</summary>
        public static Rect TouchVisualRect(Rect hit, bool secondary)
        {
            var visualHeight = secondary
                ? SecondaryVisualHeight : TouchVisualHeight;
            // IMGUI y grows downward: main visual at hit top (+8),
            // secondary visual at hit bottom (-8 from hit bottom edge).
            var y = secondary
                ? hit.yMax - 8f - visualHeight
                : hit.yMin + 8f;
            return new Rect(hit.xMin + 6f, y,
                Mathf.Max(1f, hit.width - 12f), visualHeight);
        }

        /// <summary>IMGUI-space rects (origin top-left of the safe area);
        /// rowY is the top of the main-tier hit row. Left cluster grows
        /// from x=0, right cluster ends at usableWidth, so on wider-than
        /// -16:9 phones the clusters stay in the corners and the centre
        /// opens up; on narrower usable widths (taller phones, foldables,
        /// split-screen) both clusters scale down together and never
        /// overlap or leave the safe area. Hit heights never scale.</summary>
        public static TouchButtonLayout ComputeTouchButtonLayout(float usableWidth, float rowY)
        {
            if (float.IsNaN(usableWidth) || usableWidth < 320f)
                usableWidth = 320f;
            // Preferred HIT widths: steer 128, brake 118, throttle 132
            // (was 100/104/112 -- under a thumbprint at phone scale);
            // drift matches brake and spirit matches throttle so the
            // secondary tier aligns in columns above the pedals.
            const float steerW = 128f, brakeW = 118f, throttleW = 132f;
            var leftCluster = steerW * 2f + TouchButtonGap;       // 272
            var rightCluster = brakeW + TouchButtonGap + throttleW; // 266
            var scale = Mathf.Clamp(
                (usableWidth - TouchClusterCenterGap) /
                (leftCluster + rightCluster), .6f, 1f);
            var steer = steerW * scale;
            var brake = brakeW * scale;
            var throttle = throttleW * scale;
            var gap = TouchButtonGap * scale;
            var secondaryY = rowY - TouchTierGap - SecondaryTouchRowHeight;

            var layout = new TouchButtonLayout();
            layout.Left = new Rect(0f, rowY, steer, TouchRowHeight);
            layout.Right = new Rect(steer + gap, rowY, steer, TouchRowHeight);
            layout.Recover = new Rect(0f, secondaryY, steer,
                SecondaryTouchRowHeight);
            var rightX = usableWidth - (brake + gap + throttle);
            layout.BrakeReverse = new Rect(rightX, rowY, brake, TouchRowHeight);
            layout.Throttle = new Rect(usableWidth - throttle, rowY,
                throttle, TouchRowHeight);
            layout.Drift = new Rect(rightX, secondaryY, brake,
                SecondaryTouchRowHeight);
            layout.Nitro = new Rect(usableWidth - throttle, secondaryY,
                throttle, SecondaryTouchRowHeight);

            layout.LeftVisual = TouchVisualRect(layout.Left, false);
            layout.RightVisual = TouchVisualRect(layout.Right, false);
            layout.BrakeReverseVisual = TouchVisualRect(layout.BrakeReverse, false);
            layout.ThrottleVisual = TouchVisualRect(layout.Throttle, false);
            layout.RecoverVisual = TouchVisualRect(layout.Recover, true);
            layout.RecoverVisual.height = 32f; // tiny pill, hit stays 84
            layout.DriftVisual = TouchVisualRect(layout.Drift, true);
            layout.NitroVisual = TouchVisualRect(layout.Nitro, true);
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
            // Hit rects (PositionPanelRect is the minimap alias, checked
            // with the polish widgets; banner intro is transient centre
            // furniture checked against the top row in tests).
            var rects = new[]
            {
                TimePanelRect, PauseButtonRect,
                PhotoButtonRect, ToastRect, WrongWayRect,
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
            if (TouchRowHeight < MinimumTouchTarget ||
                SecondaryTouchRowHeight < MinimumTouchTarget ||
                PauseButtonRect.height < MinimumTouchTarget ||
                PhotoButtonRect.height < MinimumTouchTarget)
            {
                failure = "a hit rect is below the minimum touch target";
                return false;
            }
            if (TouchVisualHeight >= TouchRowHeight ||
                SecondaryVisualHeight >= SecondaryTouchRowHeight)
            {
                failure = "touch visuals must stay smaller than their hits";
                return false;
            }
            failure = string.Empty;
            return true;
        }
    }
}
