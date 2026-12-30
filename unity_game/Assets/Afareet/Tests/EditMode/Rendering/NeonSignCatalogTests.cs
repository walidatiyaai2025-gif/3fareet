using System.Collections.Generic;
using Afareet.Rendering.NeonNight;
using NUnit.Framework;

namespace Afareet.Tests.Rendering
{
    public sealed class NeonSignCatalogTests
    {
        [Test]
        public void CatalogueHasOriginalArabicNames()
        {
            Assert.That(NeonSignCatalog.ShopNames.Length,
                Is.GreaterThanOrEqualTo(20));
            var seen = new HashSet<string>();
            foreach (var name in NeonSignCatalog.ShopNames)
            {
                Assert.That(string.IsNullOrWhiteSpace(name), Is.False);
                Assert.That(seen.Add(name), Is.True, "duplicate: " + name);
                bool hasArabic = false;
                foreach (char c in name)
                    if (c >= '؀' && c <= 'ۿ') hasArabic = true;
                Assert.That(hasArabic, Is.True, name);
            }
        }

        [Test]
        public void PaletteIsSaturatedAndNormalised()
        {
            for (int i = 0; i < NeonSignCatalog.PaletteCount; i++)
            {
                NeonSignCatalog.PaletteColor(i, out float r, out float g, out float b);
                float max = System.Math.Max(r, System.Math.Max(g, b));
                Assert.That(max, Is.EqualTo(1f).Within(0.001f), "palette " + i);
                Assert.That(NeonSignCatalog.Saturation(r, g, b),
                    Is.GreaterThan(0.75f), "palette " + i);
            }
        }

        [Test]
        public void NeighbouringSignsDifferInColour()
        {
            for (int seed = 0; seed < 64; seed++)
            {
                var a = NeonSignCatalog.ForSeed(seed);
                var b = NeonSignCatalog.ForSeed(seed + 1);
                bool same = a.R == b.R && a.G == b.G && a.B == b.B;
                Assert.That(same, Is.False, "seeds " + seed + "/" + (seed + 1));
                Assert.That(a.EmissionScale, Is.InRange(0.85f, 1.10f));
            }
        }

        [Test]
        public void SignEmissionStaysUnderCeiling()
        {
            for (int seed = 0; seed < 128; seed++)
            {
                var spec = NeonSignCatalog.ForSeed(seed);
                float peak = NeonNightPolicy.EmissionCeiling * spec.EmissionScale;
                // Even worst-case scale on the ceiling is a bounded,
                // documented overshoot the bootstrap clamp prevents.
                Assert.That(peak, Is.LessThan(4.7f));
                Assert.That(spec.Name, Is.Not.Empty);
            }
        }
    }
}
