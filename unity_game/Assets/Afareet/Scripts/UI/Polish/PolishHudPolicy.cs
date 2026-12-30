using System;
using System.Globalization;
using UnityEngine;

namespace Afareet.UI.Polish
{
    /// <summary>
    /// Pure HUD-polish math: speedometer gauge, RPM/nitro pulse, position
    /// pop, checkpoint split, wrong-way pulse, start-light state, finish
    /// slow-mo/confetti/entrance, minimap projection and rival-nameplate
    /// fading. No scene access — everything here is EditMode-testable.
    /// </summary>
    public static class PolishHudPolicy
    {
        public const float GaugeMaxKph = 220f;
        public const float GaugeStartAngle = 135f;  // needle rotation at 0
        public const float GaugeSweepAngle = 270f;  // total needle travel

        private static float Clean(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

        public static float Gauge01(float speedKph) =>
            Mathf.Clamp01(Mathf.Abs(Clean(speedKph)) / GaugeMaxKph);

        /// <summary>Needle Z rotation: +135deg (pointing down-left) at rest,
        /// sweeping clockwise to -135deg at gauge max.</summary>
        public static float NeedleAngleDegrees(float speedKph) =>
            GaugeStartAngle - Gauge01(speedKph) * GaugeSweepAngle;

        /// <summary>Arc fill fraction for the radial gauge image. The arc
        /// image is authored as a 270deg ring, so fill == gauge fraction.</summary>
        public static float ArcFill(float speedKph) => Gauge01(speedKph);

        /// <summary>Fake RPM 0..1 from speed + throttle: idle floor, climbs
        /// with speed, throttle adds load. Nitro pins near redline.</summary>
        public static float Rpm01(float speedKph, float throttle01, bool nitroActive)
        {
            var speed = Gauge01(speedKph);
            var rpm = 0.14f + speed * 0.72f +
                      Mathf.Clamp01(Clean(throttle01)) * 0.10f;
            if (nitroActive) rpm = Mathf.Max(rpm, 0.92f);
            return Mathf.Clamp01(rpm);
        }

        public static bool RpmRedline(float rpm01) => Clean(rpm01) >= 0.86f;

        /// <summary>Pulse multiplier 0.75..1.25 for bars that are full or
        /// active; calm (1.0) otherwise. phaseSeconds = unscaled time.</summary>
        public static float BarPulse(float phaseSeconds, bool active)
        {
            if (!active) return 1f;
            return 1f + 0.25f * Mathf.Sin(Clean(phaseSeconds) * 9f);
        }

        /// <summary>Position-pop scale: overshoot then settle over 0.45s.
        /// t01 outside [0,1] reads as settled (1.0).</summary>
        public static float PositionPopScale(float t01)
        {
            var t = Clean(t01);
            if (t <= 0f || t >= 1f) return 1f;
            // easeOutBack with a modest overshoot.
            const float c1 = 1.70158f;
            var u = t - 1f;
            return 1f + (c1 + 1f) * u * u * u + c1 * u * u;
        }

        /// <summary>+1 gained a place, -1 lost one, 0 unchanged/invalid.</summary>
        public static int PositionDelta(int previous, int current, int fieldSize)
        {
            if (previous < 1 || current < 1 || fieldSize < 1) return 0;
            if (previous > fieldSize || current > fieldSize) return 0;
            return previous - current;
        }

        /// <summary>Checkpoint split text vs the previous split of this run:
        /// "-1.24" faster, "+0.87" slower, plain time for the first split.</summary>
        public static string FormatSplit(float splitSeconds, float previousSplitSeconds)
        {
            var split = Mathf.Max(0f, Clean(splitSeconds));
            if (previousSplitSeconds <= 0f || float.IsNaN(previousSplitSeconds))
                return split.ToString("0.00", CultureInfo.InvariantCulture);
            var delta = split - previousSplitSeconds;
            var sign = delta <= 0f ? "-" : "+";
            return sign + Mathf.Abs(delta).ToString("0.00",
                CultureInfo.InvariantCulture);
        }

        /// <summary>True when the split beat the previous one (green flash).</summary>
        public static bool SplitImproved(float splitSeconds, float previousSplitSeconds) =>
            previousSplitSeconds > 0f && Clean(splitSeconds) < previousSplitSeconds;

        /// <summary>Wrong-way frame pulse alpha 0.25..0.85, ~2.2 Hz blink.
        /// Reduced motion holds a steady mid alpha instead of blinking.</summary>
        public static float WrongWayPulseAlpha(float phaseSeconds, bool reducedMotion)
        {
            if (reducedMotion) return 0.55f;
            return 0.55f + 0.30f * Mathf.Sin(Clean(phaseSeconds) * 13.8f);
        }

        // ---- start lights -------------------------------------------------
        /// <summary>Lit red lamps for a countdown reading: "3"->1, "2"->2,
        /// "1"->3, "GO!"->0 reds (green instead). -1 = lights hidden.</summary>
        public static int StartRedLamps(string countdownText)
        {
            switch (countdownText)
            {
                case "3": return 1;
                case "2": return 2;
                case "1": return 3;
                case "GO!": return 0;
                default: return -1;
            }
        }

        public static bool StartGreenLit(string countdownText) =>
            countdownText == "GO!";

        /// <summary>Beep pitch rises with the lamps; GO is the high beep.</summary>
        public static float StartBeepPitch(string countdownText)
        {
            switch (countdownText)
            {
                case "3": return 0.82f;
                case "2": return 0.94f;
                case "1": return 1.06f;
                case "GO!": return 1.45f;
                default: return 1f;
            }
        }

        // ---- finish -------------------------------------------------------
        public const float FinishSlowMoSeconds = 0.9f;
        public const float FinishSlowMoScale = 0.35f;

        /// <summary>Time scale during the finish beat: brief slow-mo easing
        /// back to 1. Reduced motion skips slow-mo entirely.</summary>
        public static float FinishTimeScale(float elapsedUnscaled, bool reducedMotion)
        {
            if (reducedMotion) return 1f;
            var t = Clean(elapsedUnscaled);
            if (t < 0f || t >= FinishSlowMoSeconds) return 1f;
            var u = t / FinishSlowMoSeconds;
            // Dip fast, recover smoothly: scale = 1 - depth * sin(pi*u)^0.7
            var depth = 1f - FinishSlowMoScale;
            return 1f - depth * Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.7f);
        }

        /// <summary>Confetti burst size by finishing position (podium gets
        /// the celebration; last place gets a token sprinkle).</summary>
        public static int ConfettiCount(int position, int fieldSize)
        {
            if (position < 1 || fieldSize < 1) return 0;
            switch (position)
            {
                case 1: return 160;
                case 2: return 110;
                case 3: return 80;
                default: return 36;
            }
        }

        /// <summary>Results-entrance progress: slide/fade ease over 0.55s,
        /// overshoot-free so text stays readable. Reduced motion = instant.</summary>
        public static float ResultsEntrance01(float elapsedUnscaled, bool reducedMotion)
        {
            if (reducedMotion) return 1f;
            var t = Mathf.Clamp01(Clean(elapsedUnscaled) / 0.55f);
            return 1f - Mathf.Pow(1f - t, 3f); // easeOutCubic
        }

        // ---- minimap ------------------------------------------------------
        /// <summary>
        /// Projects a world XZ point into minimap local space (centred,
        /// y-up, aspect preserved, padded). Bounds come from the route
        /// polyline; degenerate bounds project to centre.
        /// </summary>
        public static Vector2 MinimapProject(Vector2 worldXZ, Vector2 boundsMin,
            Vector2 boundsMax, Vector2 mapSize, float padding)
        {
            var span = boundsMax - boundsMin;
            var usable = new Vector2(
                Mathf.Max(1f, mapSize.x - padding * 2f),
                Mathf.Max(1f, mapSize.y - padding * 2f));
            if (span.x < 0.01f && span.y < 0.01f) return Vector2.zero;
            var scale = Mathf.Min(
                span.x > 0.01f ? usable.x / span.x : float.MaxValue,
                span.y > 0.01f ? usable.y / span.y : float.MaxValue);
            var centre = (boundsMin + boundsMax) * 0.5f;
            var local = (worldXZ - centre) * scale;
            // North-up: world +Z is map +Y, world +X is map +X.
            return new Vector2(
                Mathf.Clamp(local.x, -mapSize.x * 0.5f, mapSize.x * 0.5f),
                Mathf.Clamp(local.y, -mapSize.y * 0.5f, mapSize.y * 0.5f));
        }

        /// <summary>Downsample stride so a route of N waypoints draws at
        /// most maxSegments polyline segments.</summary>
        public static int MinimapStride(int waypointCount, int maxSegments)
        {
            if (waypointCount <= 0 || maxSegments <= 0) return 1;
            return Mathf.Max(1, Mathf.CeilToInt(waypointCount / (float)maxSegments));
        }

        // ---- rival nameplates ---------------------------------------------
        /// <summary>Nameplate alpha by distance: full inside 45m, fading to
        /// invisible at 110m, hidden point-blank (the car fills the screen).
        /// Occluded plates drop to a faint ghost instead of vanishing, so
        /// the player keeps spatial awareness without wall-hack clarity.</summary>
        public static float NameplateAlpha(float distanceMeters, bool occluded)
        {
            var d = Clean(distanceMeters);
            if (d < 5f) return 0f;
            float alpha;
            if (d <= 45f) alpha = 1f;
            else if (d >= 110f) alpha = 0f;
            else alpha = 1f - (d - 45f) / 65f;
            if (occluded) alpha *= 0.22f;
            return Mathf.Clamp01(alpha);
        }

        /// <summary>Nameplate scale shrinks modestly with distance but never
        /// below readable size.</summary>
        public static float NameplateScale(float distanceMeters)
        {
            var d = Mathf.Clamp(Clean(distanceMeters), 5f, 110f);
            return Mathf.Lerp(1.12f, 0.72f, (d - 5f) / 105f);
        }

        /// <summary>Original rival display names (EN / AR), indexed by grid
        /// slot. No branded or real-person names.</summary>
        public static string RivalName(int rivalIndex, bool arabic)
        {
            string[] en = { "SAQR", "LAYL", "RIMAL", "BARQ", "NIL", "SAHRA" };
            string[] ar =
            {
                "\u0635\u0642\u0631",   // صقر
                "\u0644\u064a\u0644",   // ليل
                "\u0631\u0645\u0627\u0644", // رمال
                "\u0628\u0631\u0642",   // برق
                "\u0646\u064a\u0644",   // نيل
                "\u0635\u062d\u0631\u0627\u0621", // صحراء
            };
            var table = arabic ? ar : en;
            var index = ((rivalIndex % table.Length) + table.Length) % table.Length;
            return table[index];
        }

        /// <summary>Ordinal suffix for position readouts (EN only; Arabic
        /// uses the bare number with the position label).</summary>
        public static string Ordinal(int position)
        {
            if (position < 1) return "--";
            var mod100 = position % 100;
            if (mod100 >= 11 && mod100 <= 13)
                return position.ToString(CultureInfo.InvariantCulture) + "TH";
            switch (position % 10)
            {
                case 1: return position + "ST";
                case 2: return position + "ND";
                case 3: return position + "RD";
                default: return position + "TH";
            }
        }

        /// <summary>Layout guard: polish widgets (minimap, gauge) must not
        /// overlap the production HUD panels/touch clusters in the
        /// 1280x720 reference space. Rects are bottom-left origin.</summary>
        // g95 declutter: minimap is the single top-left widget with the
        // position integrated into its header (was a 210x58 position
        // panel stacked over a 180x150 minimap). Gauge is a compact
        // 132x108 speedo bottom-right above the pedals/DRIFT/SPIRIT
        // tiers (was a 180x224 box). PHOTO sits beside pause top-right
        // (RaceHudLayoutPolicy.PhotoButtonRect).
        public static Rect MinimapRect =>
            new Rect(RaceHudLayoutPolicy.EdgeMargin,
                720f - RaceHudLayoutPolicy.TopMargin - 104f, 132f, 104f);
        public static Rect GaugeRect => new Rect(
            1280f - RaceHudLayoutPolicy.EdgeMargin - 132f,
            RaceHudLayoutPolicy.BottomPanelBottom, 132f, 108f);
        public static Rect StartLightsRect =>
            new Rect(1280f * 0.5f - 120f, 540f, 240f, 52f);

        public static bool PolishLayoutValid(out string failure)
        {
            var mine = new[] { MinimapRect, GaugeRect, StartLightsRect };
            var theirs = new[]
            {
                // PositionPanelRect is now the minimap alias itself.
                RaceHudLayoutPolicy.TimePanelRect,
                RaceHudLayoutPolicy.PauseButtonRect,
                RaceHudLayoutPolicy.PhotoButtonRect,
                RaceHudLayoutPolicy.ToastRect,
                RaceHudLayoutPolicy.LeftTouchClusterRect,
                RaceHudLayoutPolicy.RightTouchClusterRect,
            };
            for (var i = 0; i < mine.Length; i++)
            {
                if (mine[i].xMin < 0f || mine[i].yMin < 0f ||
                    mine[i].xMax > 1280f || mine[i].yMax > 720f)
                {
                    failure = $"polish rect {i} escapes frame: {mine[i]}";
                    return false;
                }
                for (var j = 0; j < theirs.Length; j++)
                {
                    // Start lights sit centre-top over the 3D view by design;
                    // only the persistent widgets must clear HUD furniture.
                    if (i == 2) continue;
                    if (RaceHudLayoutPolicy.RectsOverlap(mine[i], theirs[j]))
                    {
                        failure = $"polish rect {i} overlaps HUD rect {j}";
                        return false;
                    }
                }
            }
            failure = string.Empty;
            return true;
        }
    }
}
