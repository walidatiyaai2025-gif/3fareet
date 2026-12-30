using System;

namespace Afareet.Rendering.NeonNight
{
    /// <summary>One original neon shop sign: invented Arabic name +
    /// saturated palette colour + layout hint. Data only — geometry is
    /// built by whoever places signs (existing ArabicSignageStrokes in
    /// World, or the NeonDensity worker) so this slice stays disjoint.</summary>
    public readonly struct NeonSignSpec
    {
        public NeonSignSpec(string name, float r, float g, float b,
            float emissionScale, bool vertical)
        {
            Name = name; R = r; G = g; B = b;
            EmissionScale = emissionScale; Vertical = vertical;
        }
        public string Name { get; }
        public float R { get; } public float G { get; } public float B { get; }
        /// <summary>Per-sign variation 1.05..1.4 around NeonEmission.</summary>
        public float EmissionScale { get; }
        /// <summary>Blade sign perpendicular to the facade (street canyon).</summary>
        public bool Vertical { get; }
    }

    /// <summary>
    /// Invented Arabic shop names (generic word combinations, no real
    /// businesses, no copied signage) and a saturated neon palette.
    /// Palette colours are normalised (max component 1, min near 0) so
    /// hue survives HDR emission + bloom instead of washing to white.
    /// </summary>
    public static class NeonSignCatalog
    {
        public static readonly string[] ShopNames =
        {
            "مقهى السهرة", "حلواني القمر", "مخبز الحارة", "عصائر النيل",
            "ورشة الأفاريت", "مكتبة الحكايات", "مشويات الدخان", "صيدلية النور",
            "بقالة البركة", "حلاق الشباب", "كشك الصحف", "فندق الليالي",
            "سينما الأحلام", "قهوة بلدي", "فول السعادة", "مكوجي الحارة",
            "عطارة الشام", "حلويات الشرق", "كبابجي الحارة", "مقهى النجوم",
            "بازار الهدايا", "صالون الأناقة", "مطعم البحر", "شاي العصاري",
            "كافيه كورنيش", "نيل رايدرز", "ورشة الفراعنة", "نيون النيل",
            "عصائر التحرير", "كشري الحارة", "حلويات النيل", "مقهى الكورنيش"
        };

        // Saturated tube colours: pink, cyan, gold, lime, violet,
        // orange, teal, magenta-red. (r,g,b) triples, max = 1.
        private static readonly float[] Palette =
        {
            1.00f, 0.15f, 0.55f,   0.10f, 0.85f, 1.00f,
            1.00f, 0.72f, 0.10f,   0.45f, 1.00f, 0.20f,
            0.50f, 0.18f, 1.00f,   1.00f, 0.42f, 0.08f,
            0.05f, 1.00f, 0.75f,   1.00f, 0.10f, 0.25f
        };

        public static int PaletteCount => Palette.Length / 3;

        public static void PaletteColor(int index, out float r, out float g, out float b)
        {
            int i = ((index % PaletteCount) + PaletteCount) % PaletteCount;
            r = Palette[i * 3]; g = Palette[i * 3 + 1]; b = Palette[i * 3 + 2];
        }

        /// <summary>Deterministic sign for a placement seed. Palette
        /// stride 3 (coprime with 8) so neighbouring shops never share
        /// a colour; every 4th sign is a vertical blade.</summary>
        public static NeonSignSpec ForSeed(int seed)
        {
            int s = Math.Abs(seed);
            string name = ShopNames[s % ShopNames.Length];
            PaletteColor(s * 3 + s / ShopNames.Length, out float r, out float g, out float b);
            float scale = 1.05f + NeonNightPolicy.Hash(s * 17 + 5) * 0.35f;
            return new NeonSignSpec(name, r, g, b, scale, s % 4 == 3);
        }

        /// <summary>HSV-style saturation of an RGB triple, 0..1.</summary>
        public static float Saturation(float r, float g, float b)
        {
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            return max <= 0f ? 0f : (max - min) / max;
        }
    }
}
