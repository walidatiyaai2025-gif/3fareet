using UnityEngine;

namespace Afareet.Vehicle.Presentation
{
    /// <summary>
    /// Persisted underglow colour choice for the hero car. Garage/settings
    /// UI merge point: call <see cref="CycleNext"/> / set
    /// <see cref="ColorIndex"/> / <see cref="Enabled"/>; the presentation
    /// rig re-reads these every scan, so no event wiring is required.
    /// Palette is original (named after Cairo night moods, not products).
    /// </summary>
    public static class UnderglowSettings
    {
        private const string IndexKey = "afareet.car.underglow.index";
        private const string EnabledKey = "afareet.car.underglow.enabled";

        public static readonly string[] PaletteNames =
        {
            "Nile Cyan", "Corniche Violet", "Taxi Amber",
            "Palm Green", "Bazaar Magenta", "Headlight Ice",
        };

        /// <summary>First-run default: Corniche Violet, the concept car's
        /// pool colour. Existing saved choices are untouched.</summary>
        public const int DefaultIndex = 1;

        public static readonly Color[] Palette =
        {
            new Color(0.05f, 0.85f, 1f),
            CarPresentationPolicy.HeroUnderglow,
            new Color(1f, 0.62f, 0.08f),
            new Color(0.15f, 1f, 0.45f),
            new Color(1f, 0.15f, 0.75f),
            new Color(0.75f, 0.88f, 1f),
        };

        public static int NormalizeIndex(int index)
        {
            var n = Palette.Length;
            return ((index % n) + n) % n;
        }

        public static int ColorIndex
        {
            get => NormalizeIndex(PlayerPrefs.GetInt(IndexKey, DefaultIndex));
            set
            {
                PlayerPrefs.SetInt(IndexKey, NormalizeIndex(value));
                PlayerPrefs.Save();
            }
        }

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static Color CurrentColor => Palette[ColorIndex];

        /// <summary>True once the player explicitly picked a colour;
        /// before that the rig follows the per-stage neon underglow.</summary>
        public static bool HasSavedChoice => PlayerPrefs.HasKey(IndexKey);

        public static string CurrentName => PaletteNames[ColorIndex];

        public static int CycleNext()
        {
            ColorIndex = ColorIndex + 1;
            return ColorIndex;
        }
    }
}
