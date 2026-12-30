using System.Collections.Generic;
using System.Text;

namespace Afareet.Rendering
{
    /// <summary>
    /// Arabic shaping + bidi visual ordering for Unity's legacy text
    /// paths (uGUI <c>Text</c> and IMGUI), which render a string strictly
    /// left-to-right with no joining and no bidi reordering. Feeding them
    /// logical-order Arabic produces the playtest defect: disconnected,
    /// reversed letters.
    ///
    /// <see cref="Shape"/> converts a logical-order string into the
    /// visual-order string those renderers need:
    ///   * contextual presentation forms (isolated / final / initial /
    ///     medial, U+FE80..U+FEF4) chosen by each letter's joining class,
    ///   * lam-alef ligatures (U+FEF5..U+FEFC),
    ///   * harakat/shadda stay attached to their base letter's cluster,
    ///   * RTL runs are reversed cluster-by-cluster; embedded Latin words
    ///     and numbers (European or Arabic-Indic digits, "2/8", "12:30",
    ///     "+50", "50%") keep their internal left-to-right order and move
    ///     as one run,
    ///   * brackets in RTL context are mirrored,
    ///   * each '\n' line is shaped independently.
    ///
    /// Strings without Arabic letters are returned unchanged (English is
    /// byte-identical), and already-shaped strings (presentation forms,
    /// no logical Arabic letters) are returned unchanged, so Shape is
    /// idempotent and safe to apply at a display boundary.
    ///
    /// FONT LIMIT: this only helps if the font actually contains the
    /// presentation-form glyphs. The game ships no font asset; every
    /// label uses the builtin LegacyRuntime font, so on device the
    /// glyphs come from the OS font-fallback chain. If a device shows
    /// tofu boxes instead of joined Arabic, the fix is to bundle an
    /// Arabic font that includes U+FE80..U+FEFC and assign it in the
    /// CreateText helpers — the shaping itself is font-independent.
    /// Pure C# (no UnityEngine) so EditMode tests cover it directly.
    /// Lives in the Rendering assembly (which UI and World both
    /// reference) so uGUI/IMGUI labels and world TextMesh signs share
    /// one shaper; the localization boundary that calls it for UI text
    /// is RuntimeLocalization.Display.
    /// </summary>
    public static class ArabicTextShaper
    {
        private enum Joining { None, Right, Dual }

        private enum Direction { Neutral, RightToLeft, LeftToRight }

        private sealed class Cluster
        {
            public string Text;          // shaped base + attached marks
            public char Base;            // logical base character
            public Joining Joining;      // Arabic letters only
            public bool IsArabicLetter;
            public bool IsLamAlef;
            public Direction Direction;
            public bool StrongLatin;     // sets paragraph direction
            public bool IsDigit;
        }

        public static string Shape(string logical)
        {
            if (string.IsNullOrEmpty(logical)) return logical;
            if (!ContainsLogicalArabic(logical)) return logical;
            if (logical.IndexOf('\n') < 0) return ShapeLine(logical);
            var lines = logical.Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = ShapeLine(lines[i]);
            return string.Join("\n", lines);
        }

        private static bool ContainsLogicalArabic(string text)
        {
            foreach (var c in text)
                if (c >= '\u0621' && c <= '\u064A' || c == '\u0671' ||
                    c >= '\u066E' && c <= '\u06D3' && !IsTransparent(c) &&
                    !IsArabicDigit(c))
                    return true;
            return false;
        }

        private static string ShapeLine(string line)
        {
            if (!ContainsLogicalArabic(line)) return line;
            var clusters = BuildClusters(line);
            ApplyContextualForms(clusters);
            return VisualOrder(clusters);
        }

        // ------------------------------------------------------------------
        // Clustering: one cluster per base character plus its trailing
        // transparent marks; lam + alef-variant collapses to one ligature
        // cluster. Marks therefore never separate from their letter when
        // the RTL run is reversed.
        // ------------------------------------------------------------------

        private static List<Cluster> BuildClusters(string line)
        {
            var clusters = new List<Cluster>(line.Length);
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (IsTransparent(c) && clusters.Count > 0)
                {
                    clusters[clusters.Count - 1].Text += c;
                    continue;
                }
                if (c == '\u0644' && i + 1 < line.Length &&
                    IsLamAlefPartner(line[i + 1]))
                {
                    clusters.Add(new Cluster
                    {
                        Base = line[i + 1],
                        Text = line[i + 1].ToString(),
                        IsArabicLetter = true,
                        IsLamAlef = true,
                        Joining = Joining.Right,
                        Direction = Direction.RightToLeft,
                    });
                    i++; // consume the alef
                    continue;
                }
                clusters.Add(MakeCluster(c));
            }
            return clusters;
        }

        private static Cluster MakeCluster(char c)
        {
            var cluster = new Cluster { Base = c, Text = c.ToString() };
            if (IsArabicLetter(c))
            {
                cluster.IsArabicLetter = true;
                cluster.Joining = JoiningOf(c);
                cluster.Direction = Direction.RightToLeft;
            }
            else if (IsDigit(c))
            {
                cluster.IsDigit = true;
                cluster.Direction = Direction.LeftToRight;
            }
            else if (char.IsLetter(c))
            {
                cluster.Direction = Direction.LeftToRight;
                cluster.StrongLatin = true;
            }
            else
            {
                cluster.Direction = Direction.Neutral;
            }
            return cluster;
        }

        private static bool IsLamAlefPartner(char c) =>
            c == '\u0622' || c == '\u0623' || c == '\u0625' || c == '\u0627';

        private static bool IsArabicLetter(char c) =>
            c >= '\u0621' && c <= '\u064A' && !IsTransparent(c) ||
            c == '\u0671' || c == '\u067E' || c == '\u0686' ||
            c == '\u06A4' || c == '\u06AF' || c == '\u06CC';

        private static bool IsArabicDigit(char c) =>
            c >= '\u0660' && c <= '\u0669' || c >= '\u06F0' && c <= '\u06F9';

        private static bool IsDigit(char c) =>
            c >= '0' && c <= '9' || IsArabicDigit(c);

        /// <summary>Harakat and other combining marks: transparent for
        /// joining, glued to the preceding cluster.</summary>
        private static bool IsTransparent(char c) =>
            c >= '\u064B' && c <= '\u065F' || c == '\u0670' ||
            c >= '\u06D6' && c <= '\u06DC' ||
            c >= '\u06DF' && c <= '\u06E4' ||
            c == '\u06E7' || c == '\u06E8' ||
            c >= '\u06EA' && c <= '\u06ED';

        private static Joining JoiningOf(char c)
        {
            switch (c)
            {
                // Dual-joining: connect to both neighbours.
                case '\u0626': case '\u0628': case '\u062A': case '\u062B':
                case '\u062C': case '\u062D': case '\u062E': case '\u0633':
                case '\u0634': case '\u0635': case '\u0636': case '\u0637':
                case '\u0638': case '\u0639': case '\u063A': case '\u0641':
                case '\u0642': case '\u0643': case '\u0644': case '\u0645':
                case '\u0646': case '\u0647': case '\u064A': case '\u0640':
                case '\u067E': case '\u0686': case '\u06A4': case '\u06AF':
                case '\u06CC':
                    return Joining.Dual;
                // Right-joining: connect to the previous letter only
                // (alef family, dal/reh/zain family, waw, teh marbuta,
                // alef maksura — its initial/medial forms live in
                // Presentation Forms-A and are avoided on purpose).
                case '\u0622': case '\u0623': case '\u0624': case '\u0625':
                case '\u0627': case '\u0629': case '\u062F': case '\u0630':
                case '\u0631': case '\u0632': case '\u0648': case '\u0649':
                case '\u0671':
                    return Joining.Right;
                default: // hamza and anything unlisted: never joins
                    return Joining.None;
            }
        }

        // ------------------------------------------------------------------
        // Contextual forms. A letter connects to its predecessor when the
        // predecessor is dual-joining and this letter accepts a join from
        // before (dual or right); it connects to its successor when it is
        // dual-joining and the successor accepts. Only immediately
        // adjacent Arabic-letter clusters join — spaces and punctuation
        // break the word, exactly as in real Arabic typesetting.
        // ------------------------------------------------------------------

        private static void ApplyContextualForms(List<Cluster> clusters)
        {
            for (var i = 0; i < clusters.Count; i++)
            {
                var cluster = clusters[i];
                if (!cluster.IsArabicLetter) continue;
                var prev = i > 0 ? clusters[i - 1] : null;
                var next = i + 1 < clusters.Count ? clusters[i + 1] : null;
                var connectPrev = prev != null && prev.IsArabicLetter &&
                    prev.Joining == Joining.Dual &&
                    cluster.Joining != Joining.None;
                var connectNext = next != null && next.IsArabicLetter &&
                    cluster.Joining == Joining.Dual &&
                    next.Joining != Joining.None;
                var marks = cluster.Text.Length > 1
                    ? cluster.Text.Substring(1)
                    : string.Empty;
                cluster.Text = FormOf(cluster, connectPrev, connectNext) + marks;
            }
        }

        private static char FormOf(Cluster cluster, bool connectPrev, bool connectNext)
        {
            if (cluster.IsLamAlef)
            {
                // Isolated / final ligature per alef variant.
                switch (cluster.Base)
                {
                    case '\u0622': return connectPrev ? '\uFEF6' : '\uFEF5';
                    case '\u0623': return connectPrev ? '\uFEF8' : '\uFEF7';
                    case '\u0625': return connectPrev ? '\uFEFA' : '\uFEF9';
                    default: return connectPrev ? '\uFEFC' : '\uFEFB';
                }
            }
            if (!Forms.TryGetValue(cluster.Base, out var forms))
                return cluster.Base; // no presentation form: pass through
            if (connectPrev && connectNext)
                return forms.Medial != '\0' ? forms.Medial : forms.Final;
            if (connectPrev)
                return forms.Final != '\0' ? forms.Final : forms.Isolated;
            if (connectNext)
                return forms.Initial != '\0' ? forms.Initial : forms.Isolated;
            return forms.Isolated;
        }

        private readonly struct Forms4
        {
            public readonly char Isolated, Final, Initial, Medial;
            public Forms4(char isolated, char final, char initial, char medial)
            {
                Isolated = isolated; Final = final;
                Initial = initial; Medial = medial;
            }
        }

        // Presentation forms (isolated/final/initial/medial) for the
        // Arabic letters the game uses. '\0' = form does not exist.
        private static readonly Dictionary<char, Forms4> Forms =
            new Dictionary<char, Forms4>
        {
            ['\u0621'] = new Forms4('\uFE80', '\0', '\0', '\0'),
            ['\u0622'] = new Forms4('\uFE81', '\uFE82', '\0', '\0'),
            ['\u0623'] = new Forms4('\uFE83', '\uFE84', '\0', '\0'),
            ['\u0624'] = new Forms4('\uFE85', '\uFE86', '\0', '\0'),
            ['\u0625'] = new Forms4('\uFE87', '\uFE88', '\0', '\0'),
            ['\u0626'] = new Forms4('\uFE89', '\uFE8A', '\uFE8B', '\uFE8C'),
            ['\u0627'] = new Forms4('\uFE8D', '\uFE8E', '\0', '\0'),
            ['\u0628'] = new Forms4('\uFE8F', '\uFE90', '\uFE91', '\uFE92'),
            ['\u0629'] = new Forms4('\uFE93', '\uFE94', '\0', '\0'),
            ['\u062A'] = new Forms4('\uFE95', '\uFE96', '\uFE97', '\uFE98'),
            ['\u062B'] = new Forms4('\uFE99', '\uFE9A', '\uFE9B', '\uFE9C'),
            ['\u062C'] = new Forms4('\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0'),
            ['\u062D'] = new Forms4('\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4'),
            ['\u062E'] = new Forms4('\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8'),
            ['\u062F'] = new Forms4('\uFEA9', '\uFEAA', '\0', '\0'),
            ['\u0630'] = new Forms4('\uFEAB', '\uFEAC', '\0', '\0'),
            ['\u0631'] = new Forms4('\uFEAD', '\uFEAE', '\0', '\0'),
            ['\u0632'] = new Forms4('\uFEAF', '\uFEB0', '\0', '\0'),
            ['\u0633'] = new Forms4('\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4'),
            ['\u0634'] = new Forms4('\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8'),
            ['\u0635'] = new Forms4('\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC'),
            ['\u0636'] = new Forms4('\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0'),
            ['\u0637'] = new Forms4('\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4'),
            ['\u0638'] = new Forms4('\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8'),
            ['\u0639'] = new Forms4('\uFEC9', '\uFECA', '\uFECB', '\uFECC'),
            ['\u063A'] = new Forms4('\uFECD', '\uFECE', '\uFECF', '\uFED0'),
            ['\u0641'] = new Forms4('\uFED1', '\uFED2', '\uFED3', '\uFED4'),
            ['\u0642'] = new Forms4('\uFED5', '\uFED6', '\uFED7', '\uFED8'),
            ['\u0643'] = new Forms4('\uFED9', '\uFEDA', '\uFEDB', '\uFEDC'),
            ['\u0644'] = new Forms4('\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0'),
            ['\u0645'] = new Forms4('\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4'),
            ['\u0646'] = new Forms4('\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8'),
            ['\u0647'] = new Forms4('\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC'),
            ['\u0648'] = new Forms4('\uFEED', '\uFEEE', '\0', '\0'),
            ['\u0649'] = new Forms4('\uFEEF', '\uFEF0', '\0', '\0'),
            ['\u064A'] = new Forms4('\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4'),
            ['\u067E'] = new Forms4('\uFB56', '\uFB57', '\uFB58', '\uFB59'),
            ['\u0686'] = new Forms4('\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D'),
            ['\u06A4'] = new Forms4('\uFB6A', '\uFB6B', '\uFB6C', '\uFB6D'),
            ['\u06AF'] = new Forms4('\uFB92', '\uFB93', '\uFB94', '\uFB95'),
            ['\u06CC'] = new Forms4('\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF'),
        };

        // ------------------------------------------------------------------
        // Visual ordering (UAX#9 subset covering this game's strings).
        // Paragraph direction = first strong character (Arabic letter or
        // Latin letter); digits are weak and never set it, so a line
        // starting "٥ أنماط" is still an RTL paragraph. Neutrals between
        // same-direction runs take that direction, otherwise the
        // paragraph direction; neutrals inside a Latin/number run
        // ("12:30", "KM/H", "2/8") and a leading sign / trailing % stay
        // glued to that run. RTL paragraph: run order reverses and each
        // RTL run reverses internally. LTR paragraph: only RTL runs
        // reverse internally.
        // ------------------------------------------------------------------

        private static string VisualOrder(List<Cluster> clusters)
        {
            var paragraph = Direction.LeftToRight;
            foreach (var cluster in clusters)
            {
                if (cluster.IsArabicLetter)
                {
                    paragraph = Direction.RightToLeft;
                    break;
                }
                if (cluster.StrongLatin) break;
            }

            ResolveNeutrals(clusters, paragraph);

            // Group into same-direction runs.
            var runs = new List<List<Cluster>>();
            foreach (var cluster in clusters)
            {
                if (runs.Count == 0 ||
                    runs[runs.Count - 1][0].Direction != cluster.Direction)
                    runs.Add(new List<Cluster>());
                runs[runs.Count - 1].Add(cluster);
            }
            if (paragraph == Direction.RightToLeft) runs.Reverse();

            var builder = new StringBuilder();
            foreach (var run in runs)
            {
                if (run[0].Direction == Direction.RightToLeft)
                {
                    for (var i = run.Count - 1; i >= 0; i--)
                        builder.Append(Mirror(run[i]));
                }
                else
                {
                    foreach (var cluster in run) builder.Append(cluster.Text);
                }
            }
            return builder.ToString();
        }

        private static void ResolveNeutrals(
            List<Cluster> clusters, Direction paragraph)
        {
            var i = 0;
            while (i < clusters.Count)
            {
                if (clusters[i].Direction != Direction.Neutral)
                {
                    i++;
                    continue;
                }
                var start = i;
                while (i < clusters.Count &&
                       clusters[i].Direction == Direction.Neutral)
                    i++;
                var before = start > 0 ? clusters[start - 1] : null;
                var after = i < clusters.Count ? clusters[i] : null;
                for (var j = start; j < i; j++)
                {
                    var cluster = clusters[j];
                    // A sign/hash directly before a number ("+50", "#2")
                    // and a % directly after one ("50%") belong to the
                    // number run, not to the surrounding Arabic.
                    if (j == i - 1 && after != null && after.IsDigit &&
                        (cluster.Base == '+' || cluster.Base == '-' ||
                         cluster.Base == '#'))
                        cluster.Direction = Direction.LeftToRight;
                    else if (j == start && before != null && before.IsDigit &&
                             (cluster.Base == '%' || cluster.Base == '\u066A'))
                        cluster.Direction = Direction.LeftToRight;
                    else if (before != null && after != null &&
                             before.Direction == after.Direction)
                        cluster.Direction = before.Direction;
                    else
                        cluster.Direction = paragraph;
                }
            }
        }

        /// <summary>Brackets mirror inside RTL runs: after reversal the
        /// opening bracket sits on the right and must use the glyph that
        /// opens toward the text.</summary>
        private static string Mirror(Cluster cluster)
        {
            if (cluster.Text.Length != 1) return cluster.Text;
            switch (cluster.Base)
            {
                case '(': return ")";
                case ')': return "(";
                case '[': return "]";
                case ']': return "[";
                case '{': return "}";
                case '}': return "{";
                case '<': return ">";
                case '>': return "<";
                default: return cluster.Text;
            }
        }
    }
}
