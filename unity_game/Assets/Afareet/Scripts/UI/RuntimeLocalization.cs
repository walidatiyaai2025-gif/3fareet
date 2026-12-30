using System.Collections.Generic;
using Afareet.Rendering;
using UnityEngine;

namespace Afareet.UI
{
    public enum AfareetLocale { English, Arabic }

    public static class RuntimeLocalization
    {
        private static readonly Dictionary<string, string> En = new()
        {
            ["start"] = "START RACE",
            ["drift"] = "DRIFT",
            ["spirit"] = "SPIRIT",
            ["track"] = "CAIRO NIGHT // SPIRIT CIRCUIT",
            ["pause"] = "PAUSE",
            ["resume"] = "RESUME",
            ["restart"] = "RESTART",
            ["results"] = "RACE RESULTS",
            ["position"] = "POSITION",
            ["time"] = "TIME",
            ["speed_unit"] = "KM/H",
            ["brake_rev"] = "BRAKE / REV",
            ["left"] = "LEFT",
            ["right"] = "RIGHT",
            ["recover"] = "RECOVER",
            ["go"] = "GO",
            ["master"] = "MASTER",
            ["music"] = "MUSIC",
            ["sfx"] = "SFX",
            ["mute"] = "MUTE",
            ["vehicle"] = "VEHICLE",
            ["coins"] = "COINS",
            ["stars"] = "STARS",
            ["total"] = "TOTAL",
            ["stars_earned"] = "STARS EARNED",
                        ["top3_hint"] = "FINISH TOP 3 TO EARN STARS",
            ["stages"] = "STAGES",
            ["select_stage"] = "SELECT STAGE",
            ["locked"] = "LOCKED",
            ["difficulty"] = "DIFFICULTY",
            ["loading"] = "LOADING",
            ["need_stars"] = "NEEDS STARS",
            ["or_coins"] = "OR COINS",
            ["tap_buy"] = "TAP AGAIN TO BUY",
            ["best"] = "BEST",
            ["back"] = "BACK",
            ["unlocked"] = "UNLOCKED",
            ["not_enough_coins"] = "NOT ENOUGH COINS",
            ["race_now"] = "RACE",
            ["haptics"] = "HAPTICS",
            ["quality"] = "QUALITY",
            ["handling"] = "HANDLING",
            ["on"] = "ON",
            ["off"] = "OFF",
            ["auto"] = "AUTO",
            ["wrong_way"] = "WRONG WAY!",
            ["earned"] = "EARNED",
            ["crash_sharing"] = "SHARE CRASH REPORTS",
            ["crash_sharing_hint"] = "OFF BY DEFAULT. HELPS FIX BUGS; NO PERSONAL DATA",
            ["save_recovered"] = "SAVE RECOVERED FROM BACKUP",
            ["privacy"] = "PRIVACY"
        };

        private static readonly Dictionary<string, string> Ar = new()
        {
            ["start"] = "\u0627\u0628\u062f\u0623 \u0627\u0644\u0633\u0628\u0627\u0642",
            ["drift"] = "\u062f\u0631\u064a\u0641\u062a",
            ["spirit"] = "\u0627\u0644\u0639\u0641\u0631\u064a\u062a",
            ["track"] = "\u0627\u0644\u0642\u0627\u0647\u0631\u0629 \u0644\u064a\u0644\u0627",
            ["pause"] = "\u0625\u064a\u0642\u0627\u0641",
            ["resume"] = "\u0645\u062a\u0627\u0628\u0639\u0629",
            ["restart"] = "\u0625\u0639\u0627\u062f\u0629 \u0627\u0644\u0633\u0628\u0627\u0642",
            ["results"] = "\u0646\u062a\u0627\u0626\u062c \u0627\u0644\u0633\u0628\u0627\u0642",
            ["position"] = "\u0627\u0644\u0645\u0631\u0643\u0632",
            ["time"] = "\u0627\u0644\u0648\u0642\u062a",
            ["speed_unit"] = "\u0643\u0645/\u0633",
            ["brake_rev"] = "\u0641\u0631\u0627\u0645\u0644",
            ["left"] = "\u064a\u0633\u0627\u0631",
            ["right"] = "\u064a\u0645\u064a\u0646",
            ["recover"] = "\u0627\u0633\u062a\u0639\u0627\u062f\u0629",
            ["go"] = "\u0627\u0646\u0637\u0644\u0642",
            ["master"] = "\u0627\u0644\u0635\u0648\u062a \u0627\u0644\u0631\u0626\u064a\u0633\u064a",
            ["music"] = "\u0627\u0644\u0645\u0648\u0633\u064a\u0642\u0649",
            ["sfx"] = "\u0627\u0644\u0645\u0624\u062b\u0631\u0627\u062a",
            ["mute"] = "\u0643\u062a\u0645 \u0627\u0644\u0635\u0648\u062a",
            ["vehicle"] = "\u0627\u0644\u0639\u0631\u0628\u064a\u0629",
            ["coins"] = "\u0639\u0645\u0644\u0627\u062a",
            ["stars"] = "\u0646\u062c\u0648\u0645",
            ["total"] = "\u0627\u0644\u0645\u062c\u0645\u0648\u0639",
            ["stars_earned"] = "\u0627\u0644\u0646\u062c\u0648\u0645 \u0627\u0644\u0645\u0643\u062a\u0633\u0628\u0629",
            ["top3_hint"] = "\u0627\u0646\u0647\u0650 \u0627\u0644\u0633\u0628\u0627\u0642 \u0636\u0645\u0646 \u0623\u0648\u0644 3 \u0644\u062a\u0643\u0633\u0628 \u0627\u0644\u0646\u062c\u0648\u0645",
            ["stages"] = "\u0627\u0644\u0645\u0631\u0627\u062d\u0644",
            ["select_stage"] = "\u0627\u062e\u062a\u0631 \u0627\u0644\u0645\u0631\u062d\u0644\u0629",
            ["locked"] = "\u0645\u0642\u0641\u0644",
            ["difficulty"] = "\u0627\u0644\u0635\u0639\u0648\u0628\u0629",
            ["loading"] = "\u062c\u0627\u0631\u064d \u0627\u0644\u062a\u062d\u0645\u064a\u0644",
            ["need_stars"] = "\u062a\u062d\u062a\u0627\u062c \u0646\u062c\u0648\u0645",
            ["or_coins"] = "\u0623\u0648 \u0639\u0645\u0644\u0627\u062a",
            ["tap_buy"] = "\u0627\u0636\u063a\u0637 \u0645\u0631\u0629 \u0623\u062e\u0631\u0649 \u0644\u0644\u0634\u0631\u0627\u0621",
            ["best"] = "\u0627\u0644\u0623\u0641\u0636\u0644",
            ["back"] = "\u0631\u062c\u0648\u0639",
            ["unlocked"] = "\u062a\u0645 \u0627\u0644\u0641\u062a\u062d",
            ["not_enough_coins"] = "\u0639\u0645\u0644\u0627\u062a \u063a\u064a\u0631 \u0643\u0627\u0641\u064a\u0629",
            ["race_now"] = "\u0627\u0644\u0639\u0628 \u0627\u0644\u0622\u0646",
            ["haptics"] = "\u0627\u0647\u062a\u0632\u0627\u0632",
            ["quality"] = "\u0627\u0644\u062c\u0648\u062f\u0629",
            ["handling"] = "\u0627\u0644\u062a\u062d\u0643\u0645",
            ["on"] = "\u062a\u0634\u063a\u064a\u0644",
            ["off"] = "\u0625\u064a\u0642\u0627\u0641",
            ["auto"] = "\u062a\u0644\u0642\u0627\u0626\u064a",
            ["wrong_way"] = "\u0639\u0643\u0633 \u0627\u0644\u0627\u062a\u062c\u0627\u0647!",
            ["earned"] = "\u0643\u0633\u0628\u062a",
            ["crash_sharing"] = "\u0645\u0634\u0627\u0631\u0643\u0629 \u062a\u0642\u0627\u0631\u064a\u0631 \u0627\u0644\u0623\u0639\u0637\u0627\u0644",
            ["crash_sharing_hint"] = "\u0645\u0642\u0641\u0648\u0644\u0629 \u0627\u0641\u062a\u0631\u0627\u0636\u064a\u0627\u064b. \u0628\u062a\u0633\u0627\u0639\u062f \u0646\u0635\u0644\u062d \u0627\u0644\u0623\u062e\u0637\u0627\u0621\u061b \u0645\u0646 \u063a\u064a\u0631 \u0628\u064a\u0627\u0646\u0627\u062a \u0634\u062e\u0635\u064a\u0629",
            ["save_recovered"] = "\u062a\u0645\u062a \u0627\u0633\u062a\u0639\u0627\u062f\u0629 \u0627\u0644\u062d\u0641\u0638 \u0645\u0646 \u0627\u0644\u0646\u0633\u062e\u0629 \u0627\u0644\u0627\u062d\u062a\u064a\u0627\u0637\u064a\u0629",
            ["privacy"] = "\u0627\u0644\u062e\u0635\u0648\u0635\u064a\u0629"
        };

        private const string LocalePlayerPrefsKey = "afareet.locale";

        public static AfareetLocale Locale { get; private set; } = Detect();
        public static bool IsRtl => Locale == AfareetLocale.Arabic;

        public static void SetLocale(AfareetLocale locale)
        {
            Locale = locale;
            PlayerPrefs.SetString(
                LocalePlayerPrefsKey,
                locale == AfareetLocale.Arabic ? "ar" : "en");
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Display-ready string for a standalone label: Arabic is shaped
        /// into presentation forms in RTL visual order (see
        /// <see cref="ArabicTextShaper"/>), English passes through
        /// unchanged. Do NOT interpolate the result into a longer string
        /// with numbers/names — fragment order would be wrong. Compose
        /// with <see cref="LogicalText"/> and shape the whole line once
        /// via <see cref="Display"/>.
        /// </summary>
        public static string Text(string key) => Text(key, IsRtl);

        public static string Text(string key, bool arabic) =>
            ArabicTextShaper.Shape(LogicalText(key, arabic));

        /// <summary>Unshaped logical-order string, for composition only.
        /// Never assign this directly to a label.</summary>
        public static string LogicalText(string key) =>
            LogicalText(key, IsRtl);

        public static string LogicalText(string key, bool arabic)
        {
            var table = arabic ? Ar : En;
            if (table.TryGetValue(key, out var value) &&
                !string.IsNullOrWhiteSpace(value))
                return value;
            // Missing/blank Arabic falls back to English, never to the
            // raw key on screen (parity is still enforced by tests/audit).
            return En.TryGetValue(key, out var fallback) ? fallback : key;
        }

        public static System.Collections.Generic.IReadOnlyCollection<string>
            EnglishKeys => En.Keys;
        public static System.Collections.Generic.IReadOnlyCollection<string>
            ArabicKeys => Ar.Keys;

        /// <summary>True when both tables carry identical, non-blank keys
        /// (same invariant ContentLocalization already enforced).</summary>
        public static bool ValidateParity(out string failure)
        {
            foreach (var pair in En)
            {
                if (!Ar.TryGetValue(pair.Key, out var ar) ||
                    string.IsNullOrWhiteSpace(ar) ||
                    string.IsNullOrWhiteSpace(pair.Value))
                {
                    failure = "missing/blank Arabic for key " + pair.Key;
                    return false;
                }
            }
            foreach (var key in Ar.Keys)
            {
                if (!En.ContainsKey(key))
                {
                    failure = "Arabic-only key " + key;
                    return false;
                }
            }
            failure = string.Empty;
            return true;
        }

        /// <summary>
        /// Shapes one composed logical-order line (catalog names, numbers
        /// and Latin words embedded in Arabic included) for display.
        /// This is the single display boundary for every string that does
        /// not come from a localization table — stage/mode/paint names,
        /// rival names, tips — so no screen shapes text on its own.
        /// </summary>
        public static string Display(string logical) =>
            ArabicTextShaper.Shape(logical);

        private static AfareetLocale Detect()
        {
            // Player's explicit toggle wins over device language and
            // survives restarts; first run follows the device.
            var saved = PlayerPrefs.GetString(LocalePlayerPrefsKey, string.Empty);
            if (saved == "ar") return AfareetLocale.Arabic;
            if (saved == "en") return AfareetLocale.English;
            return Application.systemLanguage == SystemLanguage.Arabic
                ? AfareetLocale.Arabic
                : AfareetLocale.English;
        }
    }
}
