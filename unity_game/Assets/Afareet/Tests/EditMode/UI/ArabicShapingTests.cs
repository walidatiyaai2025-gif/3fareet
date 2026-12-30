using Afareet.Progression;
using Afareet.Rendering;
using Afareet.UI;
using Afareet.UI.Content;
using NUnit.Framework;

namespace Afareet.Tests.UI
{
    /// <summary>
    /// Arabic shaping/RTL regression tests for the playtest defect
    /// (disconnected reversed letters in stage select). Expected values
    /// are exact presentation-form codepoints in visual order, derived
    /// from the Unicode joining rules — not snapshots of whatever the
    /// shaper happens to emit. English must pass through byte-identical.
    /// </summary>
    public sealed class ArabicShapingTests
    {
        private static string Shape(string logical) =>
            ArabicTextShaper.Shape(logical);

        [Test]
        public void JoinedWordUsesContextualFormsInVisualOrder()
        {
            // سلام: seen-initial, lam-alef final ligature, meem isolated;
            // visual order is the reverse of the logical clusters.
            Assert.AreEqual("\uFEE1\uFEFC\uFEB3", Shape("سلام"));
            // القاهرة: teh-marbuta iso, reh final, heh initial, alef
            // final, qaf medial, lam initial, alef isolated.
            Assert.AreEqual(
                "\uFE93\uFEAE\uFEEB\uFE8E\uFED8\uFEDF\uFE8D",
                Shape("القاهرة"));
            // Stage-select title, two words: second word renders first.
            Assert.AreEqual(
                "\uFE94\uFEE0\uFEA3\uFEAE\uFEE4\uFEDF\uFE8D " +
                "\uFEAE\uFE98\uFEA7\uFE8D",
                Shape("اختر المرحلة"));
        }

        [Test]
        public void LamAlefLigaturesCoverAllAlefVariants()
        {
            Assert.AreEqual("\uFEFB", Shape("لا"));   // isolated
            Assert.AreEqual("\uFEFC\uFE91", Shape("بلا")); // final after beh
            Assert.AreEqual("\uFEF5", Shape("لآ"));
            Assert.AreEqual("\uFEF7", Shape("لأ"));
            Assert.AreEqual("\uFEF9", Shape("لإ"));
            // الأسفلت: lam + alef-hamza ligature inside a word.
            Assert.AreEqual(
                "\uFE96\uFEE0\uFED4\uFEB3\uFEF7\uFE8D",
                Shape("الأسفلت"));
        }

        [Test]
        public void RightJoiningLettersBreakTheJoin()
        {
            // كورنيش النيل: waw/reh do not join forward, so the following
            // letters restart as initial/isolated forms.
            Assert.AreEqual(
                "\uFEDE\uFEF4\uFEE8\uFEDF\uFE8D " +
                "\uFEB6\uFEF4\uFEE7\uFEAD\uFEEE\uFEDB",
                Shape("كورنيش النيل"));
        }

        [Test]
        public void HarakatAndShaddaStayOnTheirLetter()
        {
            // انهِ: kasra (U+0650) follows the heh-final form in visual
            // order, i.e. it stays glued to its base letter.
            Assert.AreEqual(
                "\uFEEA\u0650\uFEE7\uFE8D", Shape("انهِ"));
            // صنّاع: shadda (U+0651) stays on the noon-medial form.
            Assert.AreEqual(
                "\uFECA\uFE8E\uFEE8\u0651\uFEBB", Shape("صنّاع"));
        }

        [Test]
        public void EmbeddedNumbersKeepInternalOrderAndMoveAsOneRun()
        {
            Assert.AreEqual(
                "2/8 \uFEB0\uFEDB\uFEAE\uFEE4\uFEDF\uFE8D",
                Shape("المركز 2/8"));
            Assert.AreEqual(
                "1:23.4 \uFE96\uFED7\uFEEE\uFEDF\uFE8D",
                Shape("الوقت 1:23.4"));
            // Arabic-Indic digit at the logical start of an RTL line
            // renders at the right end.
            Assert.AreEqual(
                "\uFEC1\uFE8E\uFEE4\uFEE7\uFE83 \u0665",
                Shape("٥ أنماط"));
            // Sign and percent stay glued to their number.
            Assert.AreEqual(
                "\uFE94\uFEE0\uFEE4\uFECB +50", Shape("+50 عملة"));
            Assert.AreEqual("50% \uFEE2\uFEBC\uFEA7", Shape("خصم 50%"));
            // Wallet line: label/amount pairs read right-to-left.
            Assert.AreEqual(
                "12 \uFEE1\uFEEE\uFEA0\uFEE7   " +
                "1500 \uFE95\uFEFC\uFEE4\uFECB",
                Shape("عملات 1500   نجوم 12"));
        }

        [Test]
        public void EmbeddedLatinKeepsInternalOrder()
        {
            Assert.AreEqual(
                "3FAREET \u2014 \uFE96\uFEF3\uFEAD\uFE8E\uFED4\uFECB",
                Shape("عفاريت — 3FAREET"));
            // Latin-first line is an LTR paragraph: only the Arabic run
            // reverses internally.
            Assert.AreEqual(
                "3FAREET \u2014 \uFE96\uFEF3\uFEAD\uFE8E\uFED4\uFECB",
                Shape("3FAREET — عفاريت"));
        }

        [Test]
        public void BracketsMirrorAndTerminalPunctuationLandsLeft()
        {
            Assert.AreEqual(
                "(\uFEDE\uFED4\uFED8\uFEE3)", Shape("(مقفل)"));
            Assert.AreEqual(
                "!\uFED6\uFEE0\uFEC4\uFEE7\uFE8D", Shape("انطلق!"));
            Assert.AreEqual(
                "\u00BB\uFE96\uFEF3\uFEAE\uFED4\uFECC\uFEDF\uFE8D\u00AB",
                Shape("«العفريت»"));
        }

        [Test]
        public void EnglishAndEmptyPassThroughUnchanged()
        {
            Assert.AreEqual("START RACE", Shape("START RACE"));
            Assert.AreEqual("COINS 1500   STARS 12",
                Shape("COINS 1500   STARS 12"));
            Assert.AreEqual("KM/H", Shape("KM/H"));
            Assert.AreEqual(string.Empty, Shape(string.Empty));
            Assert.IsNull(Shape(null));
        }

        [Test]
        public void ShapingIsIdempotentAndPerLine()
        {
            var once = Shape("المركز 2/8");
            Assert.AreEqual(once, Shape(once));
            Assert.AreEqual(
                Shape("مقفل") + "\n" + Shape("رجوع"),
                Shape("مقفل\nرجوع"));
        }

        [Test]
        public void LocalizationLayerShapesArabicOnly()
        {
            Assert.AreEqual("SELECT STAGE",
                RuntimeLocalization.Text("select_stage", arabic: false));
            Assert.AreEqual(Shape("اختر المرحلة"),
                RuntimeLocalization.Text("select_stage", arabic: true));
            // Logical access stays unshaped for composition.
            Assert.AreEqual("اختر المرحلة",
                RuntimeLocalization.LogicalText("select_stage", arabic: true));
            Assert.AreEqual("SETTINGS",
                ContentLocalization.Text("settings", arabic: false));
            Assert.AreEqual(Shape("الإعدادات"),
                ContentLocalization.Text("settings", arabic: true));
        }

        [Test]
        public void EveryArabicContentStringShapesFully()
        {
            foreach (var key in ContentLocalization.ArabicKeys)
            {
                var shaped = ContentLocalization.Text(key, arabic: true);
                Assert.IsFalse(string.IsNullOrWhiteSpace(shaped), key);
                AssertNoLogicalArabicLetters(shaped, key);
                // English twin is untouched by the boundary.
                Assert.AreEqual(
                    ContentLocalization.LogicalText(key, arabic: false),
                    ContentLocalization.Text(key, arabic: false), key);
            }
        }

        [Test]
        public void EveryStageNameShapesFullyInArabicAndNotInEnglish()
        {
            foreach (var stage in StageRegistry.All)
            {
                var arabic = RuntimeLocalization.Display(
                    stage.DisplayName(arabic: true));
                AssertNoLogicalArabicLetters(arabic, stage.Id);
                Assert.AreEqual(stage.EnglishName,
                    RuntimeLocalization.Display(
                        stage.DisplayName(arabic: false)), stage.Id);
            }
        }

        private static void AssertNoLogicalArabicLetters(
            string shaped, string context)
        {
            foreach (var c in shaped)
            {
                var isLogicalLetter = c >= '\u0621' && c <= '\u064A' &&
                    !(c >= '\u064B' && c <= '\u0652');
                Assert.IsFalse(isLogicalLetter,
                    $"{context}: unshaped U+{(int)c:X4} survived shaping");
            }
        }
    }
}
