using Afareet.CareerRuntime.Modes;
using UnityEngine;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Original loading-screen tips (Arabic + English). The stage-select
    /// loading panel asks for one tip per load; the tip rotates by time
    /// and, when a mode is selected, mode-specific tips join the pool.
    /// </summary>
    public static class LoadingTips
    {
        private static readonly string[] ArabicTips =
        {
            "الدريفت الطويل بيبني سلسلة نقاط وبيشحن النيترو أسرع",
            "طوّر المحرك والكاوتش من الجراج قبل ما تدخل كأس العفاريت",
            "في سباق الإقصاء، متبقاش الأخير لما العداد يوصل صفر",
            "الحدث اليومي بيديك عملات إضافية كل يوم — حافظ على السلسلة",
            "ضد الساعة: الزمن الذهبي هو الهدف، والفضي والبرونزي بعده",
            "الكاوتش المطوّر بيخلي العربية تمسك في الملفات الضيقة",
            "النيترو أقوى وانت ماشي بسرعة — متضيعوش وانت واقف",
            "اكسب كؤوس البطولة عشان تجمع عملات وروح العفريت",
            "جرّب وضع التصوير من زرار الكاميرا وانت سايق",
            "كل مرحلة ليها ٥ أنماط سباق — جرّبهم كلهم",
        };

        private static readonly string[] EnglishTips =
        {
            "Long held drifts build a score chain and charge nitro faster",
            "Upgrade engine and tires in the garage before the Afareet Cup",
            "In Elimination, never be last when the timer hits zero",
            "The daily event pays bonus coins every day — keep the streak",
            "Time Trial: gold is par time, silver and bronze follow",
            "Upgraded tires hold the car through tight corners",
            "Nitro hits hardest at speed — don't waste it standing still",
            "Win championship cups for big coin and spirit payouts",
            "Try photo mode from the camera button while racing",
            "Every stage has 5 race modes — try them all",
        };

        public static string TipForNow()
        {
            var tips = RuntimeLocalization.IsRtl ? ArabicTips : EnglishTips;
            var index = Mathf.Abs((int)(Time.realtimeSinceStartup / 7f)
                                  + CareerModesStore.TotalModeWins) % tips.Length;
            // Shaped at the shared localization boundary; English tips
            // pass through unchanged.
            return RuntimeLocalization.Display(tips[index]);
        }
    }
}
