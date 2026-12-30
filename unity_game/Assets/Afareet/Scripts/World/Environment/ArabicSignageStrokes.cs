using System;
using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World.Environment
{
    /// <summary>
    /// Original Arabic shop signage as stroke geometry: a small hand-authored
    /// stroke font (simplified isolated letterforms drawn as neon-tube
    /// polylines, the way real Cairo shop signs bend tube/LED strip into
    /// letter shapes) plus a catalogue of invented shop names. No textures,
    /// no fonts, no real brands — signs are merged into the same material
    /// batch as the rest of the environment, so a whole street of Arabic
    /// signage costs no extra draw calls.
    ///
    /// LayoutSegments returns x in VIEWER coordinates: +x is the
    /// viewer's right when facing the sign, first (rightmost) letter
    /// at +x. Callers whose local +x axis points at the viewer's LEFT
    /// (every roadside frame in this game: local X runs along the
    /// street, so it flips with the side of the road) must multiply
    /// segment x by ViewerRightSign(localX, towardViewer) — omitting
    /// that was the mirrored/garbled-sign playtest defect. Dual-joining
    /// letters get a baseline connector stroke to the next letter so
    /// words read joined, not as isolated glyphs. Honest limit:
    /// letterforms are stylised, not calligraphy.
    /// </summary>
    public static class ArabicSignageStrokes
    {
        /// <summary>Invented shop names (original combinations of generic
        /// words; no real businesses).</summary>
        public static readonly string[] ShopNames =
        {
            "مقهى السهرة",   // cafe of the late evening
            "حلواني القمر",  // moon confectioner
            "مخبز الحارة",   // neighbourhood bakery
            "عصائر النيل",   // Nile juices
            "ورشة الأفاريت", // the Afareet workshop
            "مكتبة الحكايات",// story bookshop
            "مشويات الدخان", // smoke grill
            "صيدلية النور",  // light pharmacy
            "بقالة البركة",  // blessing grocery
            "حلاق الشباب",   // youth barber
            "كشك الصحف",     // newspaper kiosk
            "فندق الليالي",  // nights hotel
            "سينما الأحلام", // dreams cinema
            "قهوة بلدي",     // local coffee
            "فول السعادة",   // happiness ful
            "مكوجي الحارة",  // neighbourhood ironing
            "كافيه كورنيش",  // corniche cafe
            "نيل رايدرز",    // Nile riders
            "ورشة الفراعنة", // pharaohs' workshop
            "نيون النيل",    // Nile neon
            "عصائر التحرير"  // Tahrir juices
        };

        // Glyph spec: polylines separated by ';', points "x,y" separated by
        // spaces, dots prefixed 'd'. Unit cell: x 0..0.85, baseline y=0.30,
        // ascender y=1.0, descender y=0.02.
        private static readonly Dictionary<char, string> GlyphSpecs =
            new Dictionary<char, string>
        {
            { 'ا', "0.42,0.30 0.42,1.00" },
            { 'آ', "0.42,0.30 0.42,1.00;0.28,1.08 0.56,1.08" },
            { 'أ', "0.42,0.30 0.42,1.00;d0.42,1.10" },
            { 'إ', "0.42,0.30 0.42,1.00;d0.42,0.14" },
            { 'ب', "0.78,0.56 0.78,0.36 0.56,0.28 0.26,0.28 0.06,0.36 0.06,0.56;d0.42,0.12" },
            { 'ت', "0.78,0.56 0.78,0.36 0.56,0.28 0.26,0.28 0.06,0.36 0.06,0.56;d0.28,0.74;d0.56,0.74" },
            { 'ث', "0.78,0.56 0.78,0.36 0.56,0.28 0.26,0.28 0.06,0.36 0.06,0.56;d0.22,0.72;d0.42,0.84;d0.62,0.72" },
            { 'ج', "0.72,0.70 0.28,0.70 0.16,0.46 0.30,0.18 0.58,0.08 0.76,0.20;d0.44,0.42" },
            { 'ح', "0.72,0.70 0.28,0.70 0.16,0.46 0.30,0.18 0.58,0.08 0.76,0.20" },
            { 'خ', "0.72,0.70 0.28,0.70 0.16,0.46 0.30,0.18 0.58,0.08 0.76,0.20;d0.44,0.90" },
            { 'د', "0.12,0.32 0.52,0.32 0.70,0.52 0.60,0.74 0.28,0.78" },
            { 'ذ', "0.12,0.32 0.52,0.32 0.70,0.52 0.60,0.74 0.28,0.78;d0.48,0.92" },
            { 'ر', "0.62,0.56 0.56,0.30 0.36,0.10 0.10,0.05" },
            { 'ز', "0.62,0.56 0.56,0.30 0.36,0.10 0.10,0.05;d0.52,0.76" },
            { 'س', "0.85,0.52 0.72,0.34 0.58,0.52 0.45,0.34 0.32,0.52 0.20,0.34 0.06,0.44" },
            { 'ش', "0.85,0.52 0.72,0.34 0.58,0.52 0.45,0.34 0.32,0.52 0.20,0.34 0.06,0.44;d0.26,0.72;d0.46,0.84;d0.66,0.72" },
            { 'ص', "0.58,0.62 0.32,0.62 0.24,0.46 0.38,0.35 0.62,0.35;0.62,0.35 0.85,0.35 0.85,0.18 0.58,0.08 0.20,0.08" },
            { 'ض', "0.58,0.62 0.32,0.62 0.24,0.46 0.38,0.35 0.62,0.35;0.62,0.35 0.85,0.35 0.85,0.18 0.58,0.08 0.20,0.08;d0.44,0.82" },
            { 'ط', "0.52,0.56 0.30,0.56 0.24,0.40 0.40,0.31 0.64,0.31 0.70,0.44 0.56,0.56;0.46,0.31 0.46,1.00" },
            { 'ظ', "0.52,0.56 0.30,0.56 0.24,0.40 0.40,0.31 0.64,0.31 0.70,0.44 0.56,0.56;0.46,0.31 0.46,1.00;d0.66,0.82" },
            { 'ع', "0.64,0.68 0.36,0.72 0.28,0.56 0.46,0.43 0.68,0.43 0.76,0.26 0.56,0.09 0.26,0.07 0.10,0.19" },
            { 'غ', "0.64,0.68 0.36,0.72 0.28,0.56 0.46,0.43 0.68,0.43 0.76,0.26 0.56,0.09 0.26,0.07 0.10,0.19;d0.46,0.90" },
            { 'ف', "0.46,0.73 0.29,0.67 0.27,0.51 0.43,0.43 0.59,0.51 0.57,0.67 0.46,0.73;0.57,0.51 0.82,0.43 0.82,0.30;d0.43,0.90" },
            { 'ق', "0.46,0.73 0.29,0.67 0.27,0.51 0.43,0.43 0.59,0.51 0.57,0.67 0.46,0.73;0.57,0.51 0.83,0.43 0.83,0.17 0.60,0.05 0.30,0.05 0.14,0.17;d0.32,0.90;d0.56,0.90" },
            { 'ك', "0.66,0.30 0.66,1.00;0.14,0.30 0.66,0.30;0.30,0.64 0.56,0.50 0.30,0.37" },
            { 'ل', "0.56,1.00 0.56,0.36 0.42,0.20 0.16,0.18 0.05,0.31" },
            { 'م', "0.46,0.69 0.29,0.63 0.29,0.47 0.46,0.41 0.61,0.49 0.59,0.63 0.46,0.69;0.46,0.41 0.46,0.02" },
            { 'ن', "0.79,0.61 0.79,0.31 0.61,0.15 0.31,0.13 0.11,0.29 0.11,0.61;d0.45,0.39" },
            { 'ه', "0.46,0.73 0.21,0.65 0.17,0.43 0.33,0.29 0.59,0.29 0.73,0.45 0.67,0.67 0.46,0.73;0.34,0.58 0.58,0.44" },
            { 'ة', "0.46,0.73 0.21,0.65 0.17,0.43 0.33,0.29 0.59,0.29 0.73,0.45 0.67,0.67 0.46,0.73;d0.32,0.90;d0.58,0.90" },
            { 'و', "0.51,0.71 0.31,0.65 0.29,0.49 0.46,0.41 0.63,0.49 0.61,0.65 0.51,0.71;0.61,0.49 0.79,0.35 0.71,0.15 0.43,0.09 0.18,0.17" },
            { 'ؤ', "0.51,0.71 0.31,0.65 0.29,0.49 0.46,0.41 0.63,0.49 0.61,0.65 0.51,0.71;0.61,0.49 0.79,0.35 0.71,0.15 0.43,0.09 0.18,0.17;0.56,0.92 0.38,0.96 0.36,0.84" },
            { 'ي', "0.78,0.56 0.78,0.36 0.56,0.28 0.26,0.28 0.06,0.36 0.06,0.56;d0.28,0.12;d0.56,0.12" },
            { 'ئ', "0.78,0.56 0.78,0.36 0.56,0.28 0.26,0.28 0.06,0.36 0.06,0.56;d0.28,0.12;d0.56,0.12;0.56,0.92 0.38,0.96 0.36,0.84" },
            { 'ى', "0.76,0.56 0.76,0.36 0.52,0.26 0.22,0.26 0.06,0.38 0.06,0.56" },
            { 'ء', "0.56,0.76 0.36,0.81 0.31,0.63 0.51,0.56 0.36,0.43" },
            { 'ـ', "0.02,0.32 0.84,0.32" }
        };

        private static readonly Dictionary<char, List<Vector2[]>> ParsedPolylines =
            new Dictionary<char, List<Vector2[]>>();
        private static readonly Dictionary<char, List<Vector2>> ParsedDots =
            new Dictionary<char, List<Vector2>>();

        public static bool HasGlyph(char c) => c == ' ' || GlyphSpecs.ContainsKey(c);

        public static IEnumerable<char> SupportedCharacters => GlyphSpecs.Keys;

        private static void EnsureParsed(char c)
        {
            if (ParsedPolylines.ContainsKey(c)) return;
            var lines = new List<Vector2[]>();
            var dots = new List<Vector2>();
            if (GlyphSpecs.TryGetValue(c, out var spec))
            {
                foreach (var part in spec.Split(';'))
                {
                    var trimmed = part.Trim();
                    if (trimmed.Length == 0) continue;
                    if (trimmed[0] == 'd')
                    {
                        dots.Add(ParsePoint(trimmed.Substring(1)));
                        continue;
                    }
                    var tokens = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    var points = new Vector2[tokens.Length];
                    for (var i = 0; i < tokens.Length; i++) points[i] = ParsePoint(tokens[i]);
                    if (points.Length >= 2) lines.Add(points);
                }
            }
            ParsedPolylines[c] = lines;
            ParsedDots[c] = dots;
        }

        private static Vector2 ParsePoint(string token)
        {
            var comma = token.IndexOf(',');
            var x = float.Parse(token.Substring(0, comma),
                System.Globalization.CultureInfo.InvariantCulture);
            var y = float.Parse(token.Substring(comma + 1),
                System.Globalization.CultureInfo.InvariantCulture);
            return new Vector2(x, y);
        }

        /// <summary>Advance width of one character cell, in unit cells.</summary>
        public static float Advance(char c) => c == ' ' ? 0.55f : 0.92f;

        // Joining classes (same rules as ArabicTextShaper): dual letters
        // connect to both neighbours, right-joining only to the previous.
        private static bool IsDualJoining(char c) =>
            "ئبتثجحخسشصضطظعغفقكلمنهي".IndexOf(c) >= 0;
        private static bool JoinsFromRight(char c) =>
            IsDualJoining(c) || "آأؤإاةدذرزوى".IndexOf(c) >= 0;

        /// <summary>+1 when a sign-local +x axis already points at the
        /// viewer's right, -1 when it points at the viewer's left and
        /// segment x must be negated or the Arabic reads mirrored.
        /// Viewer right = Cross(towardViewer, up) in Unity's left-handed
        /// space (viewer looks along -towardViewer).</summary>
        public static float ViewerRightSign(Vector3 localX, Vector3 towardViewer) =>
            Vector3.Dot(localX, Vector3.Cross(towardViewer, Vector3.up)) >= 0f
                ? 1f : -1f;

        public static float MeasureWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var width = 0f;
            foreach (var c in text) width += Advance(c);
            return width;
        }

        /// <summary>
        /// Lays text out right-to-left as stroke segments in sign-local space:
        /// x from -width/2..width/2 (scaled so total width = 1 unit before the
        /// caller's scale), y 0..1. Dots become short vertical ticks. Unknown
        /// characters are skipped (catalogue is test-covered to have none).
        /// </summary>
        public static List<(Vector2 A, Vector2 B)> LayoutSegments(string text)
        {
            var segments = new List<(Vector2, Vector2)>();
            if (string.IsNullOrEmpty(text)) return segments;
            var total = MeasureWidth(text);
            if (total <= 0f) return segments;
            var cursor = total * 0.5f; // RTL: first character at the right.
            var prevOriginX = 0f;
            var prevChar = '\0';
            foreach (var c in text)
            {
                var advance = Advance(c);
                cursor -= advance;
                if (c == ' ') { prevChar = '\0'; continue; }
                // Baseline connector: previous letter (to the right)
                // joins forward into this one.
                if (prevChar != '\0' && IsDualJoining(prevChar) &&
                    JoinsFromRight(c))
                    segments.Add((
                        new Vector2((cursor + 0.86f) / total, 0.34f),
                        new Vector2((prevOriginX + 0.04f) / total, 0.34f)));
                prevChar = c;
                prevOriginX = cursor;
                EnsureParsed(c);
                var originX = cursor;
                foreach (var line in ParsedPolylines[c])
                    for (var i = 1; i < line.Length; i++)
                        segments.Add((
                            new Vector2((originX + line[i - 1].x) / total, line[i - 1].y),
                            new Vector2((originX + line[i].x) / total, line[i].y)));
                foreach (var dot in ParsedDots[c])
                    segments.Add((
                        new Vector2((originX + dot.x) / total, dot.y - 0.045f),
                        new Vector2((originX + dot.x) / total, dot.y + 0.045f)));
            }
            return segments;
        }

        public static void ValidateCatalogue()
        {
            if (ShopNames.Length < 12)
                throw new InvalidOperationException("Signage catalogue too small.");
            var seen = new HashSet<string>();
            foreach (var name in ShopNames)
            {
                if (!seen.Add(name))
                    throw new InvalidOperationException($"Duplicate shop name: {name}");
                foreach (var c in name)
                    if (!HasGlyph(c))
                        throw new InvalidOperationException(
                            $"Shop name '{name}' uses unsupported character U+{(int)c:X4}.");
                if (LayoutSegments(name).Count < 12)
                    throw new InvalidOperationException($"Shop name '{name}' draws too few strokes.");
            }
        }
    }
}
