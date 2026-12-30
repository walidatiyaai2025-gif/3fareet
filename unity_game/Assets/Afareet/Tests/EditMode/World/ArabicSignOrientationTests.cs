using Afareet.Rendering;
using Afareet.Rendering.NeonNight;
using Afareet.World.Environment;
using Afareet.World.NeonDensity;
using Afareet.World.Stages;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.World
{
    /// <summary>
    /// Regression tests for the mirrored/garbled Arabic neon signs.
    /// Root cause was geometry handedness, not shaping: roadside frames
    /// run local +x along the street, which points at the viewer's
    /// LEFT on one/both road sides, so stroke signs drawn without a
    /// handedness correction read mirrored. LayoutSegments x is
    /// viewer-right; draw sites multiply by ViewerRightSign.
    /// </summary>
    public sealed class ArabicSignOrientationTests
    {
        [Test]
        public void ViewerRightSignMatchesEveryRoadsideFrame()
        {
            // NeonDensity SideFrame, tangent +Z: side +1 shop at +X
            // (towardRoad -X, Right +Z), side -1 mirrored pair. Both
            // point local +x at the viewer's left.
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.forward, Vector3.left));
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.back, Vector3.right));
            // Environment detail frame: u = tangent +Z always, w toward
            // road. Side +1 (w -X) mirrored, side -1 (w +X) correct.
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.forward, Vector3.left));
            Assert.AreEqual(1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.forward, Vector3.right));
            // Gantry frame (Right +X, Forward +Z) and both blade faces.
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.right, Vector3.forward));
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.forward, Vector3.left));
            Assert.AreEqual(-1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.back, Vector3.right));
            // A frame already in viewer coordinates needs no flip.
            Assert.AreEqual(1f, ArabicSignageStrokes.ViewerRightSign(
                Vector3.left, Vector3.forward));
        }

        [Test]
        public void FirstLetterIsRightmostInViewerCoordinates()
        {
            // نيل رايدرز: strokes exist in the right third (first word)
            // and the left third (last word), x within -0.5..0.5.
            var segments = ArabicSignageStrokes.LayoutSegments("نيل رايدرز");
            Assert.That(segments.Count, Is.GreaterThan(20));
            bool right = false, left = false;
            foreach (var (a, b) in segments)
            {
                Assert.That(a.x, Is.InRange(-0.51f, 0.51f));
                if (a.x > 0.32f) right = true;
                if (a.x < -0.32f) left = true;
            }
            Assert.IsTrue(right && left);
        }

        [Test]
        public void DualJoiningLettersGetBaselineConnectors()
        {
            // مقهى: meem-qaf and qaf-heh join; heh-alef-maksura joins
            // from the right. Connectors sit on y=0.34.
            int connectors = 0;
            foreach (var (a, b) in ArabicSignageStrokes.LayoutSegments("مقهى"))
                if (Mathf.Approximately(a.y, 0.34f) &&
                    Mathf.Approximately(b.y, 0.34f) &&
                    Mathf.Abs(a.x - b.x) > 0.02f)
                    connectors++;
            Assert.That(connectors, Is.GreaterThanOrEqualTo(2));
            // Right-joining break: ورشة has no connector out of waw/reh
            // into the next letter, but sheen-teh-marbuta joins.
            int breaks = 0;
            foreach (var (a, b) in ArabicSignageStrokes.LayoutSegments("ورشة"))
                if (Mathf.Approximately(a.y, 0.34f) &&
                    Mathf.Approximately(b.y, 0.34f) &&
                    Mathf.Abs(a.x - b.x) > 0.02f)
                    breaks++;
            Assert.AreEqual(1, breaks);
        }

        [Test]
        public void EveryCatalogNameHasStrokeGlyphs()
        {
            foreach (var name in NeonSignCatalog.ShopNames)
            foreach (var c in name)
                Assert.IsTrue(ArabicSignageStrokes.HasGlyph(c),
                    $"{name}: U+{(int)c:X4}");
            Assert.DoesNotThrow(ArabicSignageStrokes.ValidateCatalogue);
            Assert.That(NeonSignCatalog.ShopNames.Length,
                Is.GreaterThanOrEqualTo(28));
        }

        [Test]
        public void ShaperOrdersConceptSignWordsRightToLeft()
        {
            // Exact presentation-form visual order (Unicode joining
            // rules), for the concept-art sign words.
            Assert.AreEqual(
                "\uFEB6\uFEF4\uFEE7\uFEAD\uFEEE\uFEDB \uFEEA\uFEF4\uFED3\uFE8E\uFEDB",
                ArabicTextShaper.Shape("كافيه كورنيش"));
            Assert.AreEqual(
                "\uFEAF\uFEAD\uFEAA\uFEF3\uFE8D\uFEAD \uFEDE\uFEF4\uFEE7",
                ArabicTextShaper.Shape("نيل رايدرز"));
            Assert.AreEqual(
                "\uFE94\uFEE8\uFECB\uFE8D\uFEAE\uFED4\uFEDF\uFE8D \uFE94\uFEB7\uFEAD\uFEED",
                ArabicTextShaper.Shape("ورشة الفراعنة"));
            Assert.AreEqual(
                "\uFEAE\uFEF3\uFEAE\uFEA4\uFE98\uFEDF\uFE8D \uFEAE\uFE8B\uFE8E\uFEBC\uFECB",
                ArabicTextShaper.Shape("عصائر التحرير"));
            // Idempotent: already-shaped text passes through unchanged.
            var once = ArabicTextShaper.Shape("كافيه كورنيش");
            Assert.AreEqual(once, ArabicTextShaper.Shape(once));
        }

[Test]
        public void GantryFaceFrameReadsForApproachingDriver()
        {
            // NeonStructures.Gantry frame: Right across road (+X),
            // Forward = travel (+Z). The panel/strokes live on the
            // upstream face via a flipped face frame (Right -X,
            // Forward -Z = toward the approaching driver). First
            // letter (segment x +0.5, negated by ViewerRightSign,
            // placed along face Right -X) must land on the driver's
            // right (+X), and strokes must sit upstream (z < 0).
            var faceRight = Vector3.left;
            var faceForward = Vector3.back;
            float sign = ArabicSignageStrokes.ViewerRightSign(
                faceRight, faceForward);
            Assert.AreEqual(-1f, sign);
            float firstLetterWorldX = sign * 0.5f * faceRight.x;
            Assert.That(firstLetterWorldX, Is.GreaterThan(0f));
            Assert.That(0.33f * faceForward.z, Is.LessThan(0f));
        }

        [Test]
        public void EveryDowntownSignNameHasStrokeGlyphs()
        {
            // Downtown boards draw the real name as strokes; a missing
            // glyph would silently drop a letter (garbled sign).
            foreach (var name in DowntownStage.ShopNames)
            foreach (var c in name)
                Assert.IsTrue(ArabicSignageStrokes.HasGlyph(c),
                    $"{name}: U+{(int)c:X4}");
            foreach (var name in new[]
                     { DowntownStage.ArabicName, "محطة الترام", "عفاريت الأسفلت" })
            foreach (var c in name)
                Assert.IsTrue(ArabicSignageStrokes.HasGlyph(c),
                    $"{name}: U+{(int)c:X4}");
        }

        [Test]
        public void RingRoadRightArrowEndsUpOnVisualRight()
        {
            // Trailing neutrals land on the visual left in RTL order,
            // so the right-pointing legend carries its arrow first in
            // logical order and last (rightmost) after shaping.
            string legend = null;
            foreach (var candidate in RingRoadStage.GantryLegends)
                if (candidate.Contains("\u2192")) legend = candidate;
            Assert.IsNotNull(legend);
            var shaped = ArabicTextShaper.Shape(legend);
            Assert.That(shaped[shaped.Length - 1], Is.EqualTo('\u2192'));
        }

        [Test]
        public void StorefrontCarriesUpperFacadeWithinMaterialCap()
        {
            NeonDensityContext.Wetness01 = .8f;
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    var batch = new EnvironmentMeshBatch();
                    NeonStorefrontBuilder.Build(batch,
                        new NeonFrame(Vector3.zero, Vector3.right,
                            Vector3.forward), 7, i, true);
                    // Shop + sign + 2-4 facade floors of windows,
                    // balconies and side returns.
                    Assert.That(batch.TriangleCount, Is.GreaterThan(900),
                        $"shop {i}");
                    Assert.That(batch.TriangleCount, Is.LessThan(6500),
                        $"shop {i}");
                    Assert.That(batch.MaterialCount,
                        Is.LessThanOrEqualTo(
                            NeonDensityMaterials.MaterialCap));
                }
            }
            finally { NeonDensityContext.Wetness01 = 0f; }
        }
    }
}
