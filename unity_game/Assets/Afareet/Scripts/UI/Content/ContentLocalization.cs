using System.Collections.Generic;

namespace Afareet.UI.Content
{
    /// <summary>
    /// Strings for the content slice (tutorial / achievements /
    /// leaderboards / settings / credits). Kept in its own table so the
    /// HUD worker's RuntimeLocalization edits never conflict with these;
    /// locale itself is still RuntimeLocalization's single truth.
    /// Invariant (EditMode-tested): En and Ar expose exactly the same
    /// keys, and no value is blank.
    /// </summary>
    public static class ContentLocalization
    {
        private static readonly Dictionary<string, string> En = new()
        {
            ["settings"] = "SETTINGS",
            ["achievements"] = "ACHIEVEMENTS",
            ["leaderboards"] = "LEADERBOARDS",
            ["credits"] = "CREDITS",
            ["back"] = "BACK",
            ["on"] = "ON",
            ["off"] = "OFF",
            ["auto"] = "AUTO",
            ["graphics_quality"] = "GRAPHICS QUALITY",
            ["fps_target"] = "FPS TARGET",
            ["fps_default"] = "DEFAULT",
            ["quality_low"] = "LOW",
            ["quality_mid"] = "MEDIUM",
            ["quality_high"] = "HIGH",
            ["quality_ultra"] = "ULTRA",
            ["quality_desc_low"] = "30 FPS, short shadows, less traffic — lightest on battery",
            ["quality_desc_mid"] = "60 FPS, soft shadows, post FX, medium traffic",
            ["quality_desc_high"] = "60 FPS, longer shadows, reflections, more traffic",
            ["quality_desc_ultra"] = "60 FPS, maximum shadows, detail and traffic",
            ["quality_auto_desc"] = "Picked for your device; drops a tier only if FPS stays low",
            ["audio_master"] = "MASTER VOLUME",
            ["audio_music"] = "MUSIC VOLUME",
            ["audio_sfx"] = "SFX VOLUME",
            ["audio_ambience"] = "AMBIENCE VOLUME",
            ["audio_mute"] = "MUTE ALL",
            ["haptics"] = "HAPTICS",
            ["haptics_intensity"] = "HAPTIC INTENSITY",
            ["controls_mode"] = "STEERING",
            ["controls_hybrid"] = "TILT + TOUCH",
            ["controls_touch"] = "TOUCH ONLY",
            ["controls_tilt"] = "TILT ONLY",
            ["controls_tilt_warning"] = "TILT ONLY NEEDS A GYROSCOPE — TOUCH STEERING IS OFF",
            ["touch_sensitivity"] = "TOUCH SENSITIVITY",
            ["tilt_sensitivity"] = "TILT SENSITIVITY",
            ["steering_buttons"] = "STEERING BUTTONS",
            ["language"] = "LANGUAGE",
            ["reduced_motion"] = "REDUCED MOTION",
            ["replay_tutorial"] = "REPLAY TUTORIAL",
            ["replay_tutorial_hint"] = "SHOWS IN YOUR NEXT RACE",
            ["player_name"] = "PLAYER NAME",
            ["tap_to_edit"] = "TAP TO EDIT",
            ["done"] = "DONE",
            ["clear"] = "CLEAR",
            ["tutorial_title"] = "FIRST RACE GUIDE",
            ["tutorial_steer"] = "STEER: tilt the phone or hold the < > buttons",
            ["tutorial_steer_tilt"] = "STEER: tilt the phone like a steering wheel",
            ["tutorial_nitro"] = "NITRO: hold SPIRIT when the meter has charge",
            ["tutorial_drift"] = "DRIFT: hold DRIFT through a corner, then release",
            ["tutorial_checkpoint"] = "CHECKPOINTS: follow the glowing gates in order",
            ["tutorial_done"] = "YOU ARE READY — GOOD LUCK, CHAMPION!",
            ["tutorial_skip"] = "SKIP",
            ["achievement_unlocked"] = "ACHIEVEMENT UNLOCKED",
            ["locked"] = "LOCKED",
            ["progress"] = "PROGRESS",
            ["leaderboard_empty"] = "NO TIMES YET — FINISH A RACE HERE",
            ["leaderboard_rank"] = "LEADERBOARD",
            ["new_best"] = "NEW PERSONAL BEST!",
            ["best"] = "BEST",
            ["score"] = "SCORE",
            ["time"] = "TIME",
            ["credits_body"] =
                "3FAREET — AFAREET AL-ASFALT\n" +
                "Original night racing on Egypt's streets.\n\n" +
                "Game design, code, art and sound:\n" +
                "the 3Fareet team.\n\n" +
                "Every car, street, song and sound in this game\n" +
                "was created for 3Fareet. No third-party game\n" +
                "assets, names or music are used.\n\n" +
                "Built with Unity.\n\n" +
                "Thank you for racing with us.",
            ["ach_first_race"] = "First Steps",
            ["ach_first_race_desc"] = "Finish your first race",
            ["ach_first_win"] = "First Victory",
            ["ach_first_win_desc"] = "Win a race",
            ["ach_podium_10"] = "Podium Regular",
            ["ach_podium_10_desc"] = "Finish in the top 3 ten times",
            ["ach_wins_10"] = "Street King",
            ["ach_wins_10_desc"] = "Win 10 races",
            ["ach_drift_master"] = "Drift Master",
            ["ach_drift_master_desc"] = "Drift for 120 seconds in total",
            ["ach_drift_score"] = "Smoke Show",
            ["ach_drift_score_desc"] = "Score 15,000 drift points in one race",
            ["ach_clean_race"] = "Clean Racer",
            ["ach_clean_race_desc"] = "Finish a race with no hard impacts",
            ["ach_near_miss_25"] = "Threading the Needle",
            ["ach_near_miss_25_desc"] = "25 near misses in total",
            ["ach_near_miss_100"] = "Ghost of the Asphalt",
            ["ach_near_miss_100_desc"] = "100 near misses in total",
            ["ach_stage_all"] = "Cairo Explorer",
            ["ach_stage_all_desc"] = "Finish a race on every stage",
            ["ach_cup_first"] = "Cup Holder",
            ["ach_cup_first_desc"] = "Complete a championship cup",
            ["ach_cups_all"] = "Triple Crown",
            ["ach_cups_all_desc"] = "Complete all three cups",
            ["ach_nitro_50"] = "Spirit Burner",
            ["ach_nitro_50_desc"] = "Use nitro 50 times in total",
            ["ach_races_25"] = "Night Regular",
            ["ach_races_25_desc"] = "Finish 25 races"
        };

        private static readonly Dictionary<string, string> Ar = new()
        {
            ["settings"] = "الإعدادات",
            ["achievements"] = "الإنجازات",
            ["leaderboards"] = "لوحة المتصدرين",
            ["credits"] = "صنّاع اللعبة",
            ["back"] = "رجوع",
            ["on"] = "تشغيل",
            ["off"] = "إيقاف",
            ["auto"] = "تلقائي",
            ["graphics_quality"] = "جودة الرسوم",
            ["fps_target"] = "معدل الإطارات",
            ["fps_default"] = "افتراضي",
            ["quality_low"] = "منخفضة",
            ["quality_mid"] = "متوسطة",
            ["quality_high"] = "عالية",
            ["quality_ultra"] = "فائقة",
            ["quality_desc_low"] = "30 إطار، ظلال قصيرة، مرور أقل — أخف على البطارية",
            ["quality_desc_mid"] = "60 إطار، ظلال ناعمة، بوست-إفكتس، مرور متوسط",
            ["quality_desc_high"] = "60 إطار، ظلال أطول، انعكاسات، مرور أكتر",
            ["quality_desc_ultra"] = "60 إطار، أقصى ظلال وتفاصيل ومرور",
            ["quality_auto_desc"] = "مختارة لجهازك؛ بتنزل درجة بس لو الإطارات فضلت واطية",
            ["audio_master"] = "الصوت الرئيسي",
            ["audio_music"] = "الموسيقى",
            ["audio_sfx"] = "المؤثرات الصوتية",
            ["audio_ambience"] = "أجواء الشارع",
            ["audio_mute"] = "كتم الكل",
            ["haptics"] = "الاهتزاز",
            ["haptics_intensity"] = "قوة الاهتزاز",
            ["controls_mode"] = "التوجيه",
            ["controls_hybrid"] = "إمالة + لمس",
            ["controls_touch"] = "لمس فقط",
            ["controls_tilt"] = "إمالة فقط",
            ["controls_tilt_warning"] = "الإمالة فقط تحتاج جيروسكوب — توجيه اللمس مقفول",
            ["touch_sensitivity"] = "حساسية اللمس",
            ["tilt_sensitivity"] = "حساسية الإمالة",
            ["steering_buttons"] = "أزرار التوجيه",
            ["language"] = "اللغة",
            ["reduced_motion"] = "تقليل الحركة",
            ["replay_tutorial"] = "إعادة الشرح",
            ["replay_tutorial_hint"] = "هيظهر في سباقك الجاي",
            ["player_name"] = "اسم اللاعب",
            ["tap_to_edit"] = "دوس للتعديل",
            ["done"] = "تمام",
            ["clear"] = "مسح",
            ["tutorial_title"] = "شرح أول سباق",
            ["tutorial_steer"] = "التوجيه: ميّل الموبايل أو دوس مطولاً على أزرار < >",
            ["tutorial_steer_tilt"] = "التوجيه: ميّل الموبايل زي دركسيون العربية",
            ["tutorial_nitro"] = "النيترو: دوس مطولاً على «العفريت» لما العداد يشحن",
            ["tutorial_drift"] = "الدريفت: دوس مطولاً على «دريفت» في المنحنى وبعدين سيّب",
            ["tutorial_checkpoint"] = "نقاط العبور: عدّي البوابات المضيئة بالترتيب",
            ["tutorial_done"] = "إنت جاهز — بالتوفيق يا بطل!",
            ["tutorial_skip"] = "تخطي",
            ["achievement_unlocked"] = "إنجاز جديد!",
            ["locked"] = "مقفل",
            ["progress"] = "التقدم",
            ["leaderboard_empty"] = "لسه مفيش أوقات — خلّص سباق هنا",
            ["leaderboard_rank"] = "المتصدرين",
            ["new_best"] = "رقم شخصي جديد!",
            ["best"] = "الأفضل",
            ["score"] = "النقاط",
            ["time"] = "الوقت",
            ["credits_body"] =
                "عفاريت الأسفلت — 3FAREET\n" +
                "سباقات ليلية أصلية في شوارع مصر.\n\n" +
                "تصميم اللعبة والبرمجة والرسوم والصوت:\n" +
                "فريق عفاريت الأسفلت.\n\n" +
                "كل عربية وشارع وأغنية وصوت في اللعبة دي\n" +
                "اتعمل مخصوص لعفاريت الأسفلت. مفيش أصول\n" +
                "أو أسماء أو موسيقى من ألعاب تانية.\n\n" +
                "مبنية بمحرك Unity.\n\n" +
                "شكراً إنك بتسابق معانا.",
            ["ach_first_race"] = "أول خطوة",
            ["ach_first_race_desc"] = "خلّص أول سباق ليك",
            ["ach_first_win"] = "أول فوز",
            ["ach_first_win_desc"] = "اكسب سباق",
            ["ach_podium_10"] = "زبون منصات",
            ["ach_podium_10_desc"] = "اخلص ضمن أول ٣ عشر مرات",
            ["ach_wins_10"] = "ملك الشارع",
            ["ach_wins_10_desc"] = "اكسب ١٠ سباقات",
            ["ach_drift_master"] = "أستاذ الدريفت",
            ["ach_drift_master_desc"] = "اعمل دريفت ١٢٠ ثانية في المجمل",
            ["ach_drift_score"] = "عرض الدخان",
            ["ach_drift_score_desc"] = "اجمع ١٥٠٠٠ نقطة دريفت في سباق واحد",
            ["ach_clean_race"] = "سواقة نظيفة",
            ["ach_clean_race_desc"] = "خلّص سباق من غير خبطات جامدة",
            ["ach_near_miss_25"] = "بيعدّي من خرم الإبرة",
            ["ach_near_miss_25_desc"] = "٢٥ مرة تعدية قريبة في المجمل",
            ["ach_near_miss_100"] = "شبح الأسفلت",
            ["ach_near_miss_100_desc"] = "١٠٠ مرة تعدية قريبة في المجمل",
            ["ach_stage_all"] = "مستكشف القاهرة",
            ["ach_stage_all_desc"] = "خلّص سباق في كل مرحلة",
            ["ach_cup_first"] = "صاحب كأس",
            ["ach_cup_first_desc"] = "كمّل بطولة كأس",
            ["ach_cups_all"] = "التاج الثلاثي",
            ["ach_cups_all_desc"] = "كمّل الكؤوس الثلاثة",
            ["ach_nitro_50"] = "حارق العفريت",
            ["ach_nitro_50_desc"] = "استخدم النيترو ٥٠ مرة في المجمل",
            ["ach_races_25"] = "زبون الليل",
            ["ach_races_25_desc"] = "خلّص ٢٥ سباق"
        };

        public static IReadOnlyCollection<string> EnglishKeys => En.Keys;
        public static IReadOnlyCollection<string> ArabicKeys => Ar.Keys;

        /// <summary>Display-ready string: Arabic shaped into RTL visual
        /// order via the shared localization boundary
        /// (<see cref="RuntimeLocalization.Display"/>); English unchanged.
        /// Compose longer lines from <see cref="LogicalText"/> and shape
        /// the whole line once instead of interpolating this result.</summary>
        public static string Text(string key) => Text(key, RuntimeLocalization.IsRtl);

        public static string Text(string key, bool arabic) =>
            RuntimeLocalization.Display(LogicalText(key, arabic));

        /// <summary>Unshaped logical-order string, for composition only.</summary>
        public static string LogicalText(string key) =>
            LogicalText(key, RuntimeLocalization.IsRtl);

        public static string LogicalText(string key, bool arabic)
        {
            var table = arabic ? Ar : En;
            if (table.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
            return En.TryGetValue(key, out var fallback) ? fallback : key;
        }

        /// <summary>True when both tables carry identical, non-blank keys.</summary>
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
    }
}
