using Afareet.Race;
using UnityEngine;

namespace Afareet.UI
{
    public enum RaceOverlayMode
    {
        Hidden,
        Pause,
        Results
    }

    public static class RaceUiPresentationPolicy
    {
        public static RaceOverlayMode Resolve(RaceRoundPhase phase, bool isPaused)
        {
            if (phase == RaceRoundPhase.Results)
                return RaceOverlayMode.Results;
            if (phase == RaceRoundPhase.Racing && isPaused)
                return RaceOverlayMode.Pause;
            return RaceOverlayMode.Hidden;
        }

        public static bool CanPause(RaceRoundPhase phase, bool isPaused) =>
            phase == RaceRoundPhase.Racing && !isPaused;

        public static bool CanResume(RaceRoundPhase phase, bool isPaused) =>
            phase == RaceRoundPhase.Racing && isPaused;

        public static bool CanRestart(RaceRoundPhase phase) =>
            phase == RaceRoundPhase.Results;

        // ---- mode banner (g95 declutter) ------------------------------
        // The top-centre mode/stage banner used to sit at full size for
        // the whole race. Now: intro size through countdown and the
        // first BannerIntroSeconds of racing, then a 1s fade/shrink to
        // a small translucent chip carrying only the detail line (lap /
        // score / flash), title dropped. Hidden behind pause/results.
        public const float BannerIntroSeconds = 3f;
        public const float BannerFadeSeconds = 1f;

        public struct BannerPresentation
        {
            public float Width;
            public float Height;
            public float Alpha;
            public bool TitleVisible;
        }

        public static BannerPresentation ResolveBanner(
            RaceRoundPhase phase, bool isPaused, float raceTimeSeconds)
        {
            var intro = new BannerPresentation
            {
                Width = RaceHudLayoutPolicy.BannerIntroRect.width,
                Height = RaceHudLayoutPolicy.BannerIntroRect.height,
                Alpha = .92f,
                TitleVisible = true,
            };
            if (isPaused || phase == RaceRoundPhase.Results)
                return new BannerPresentation
                {
                    Width = intro.Width, Height = intro.Height,
                    Alpha = 0f, TitleVisible = false,
                };
            if (phase != RaceRoundPhase.Racing)
                return intro;
            var t = float.IsNaN(raceTimeSeconds) ||
                    float.IsInfinity(raceTimeSeconds)
                ? BannerIntroSeconds + BannerFadeSeconds
                : raceTimeSeconds;
            if (t <= BannerIntroSeconds)
                return intro;
            var chip = RaceHudLayoutPolicy.BannerChipRect;
            var u = Mathf.Clamp01(
                (t - BannerIntroSeconds) / BannerFadeSeconds);
            var eased = u * u * (3f - 2f * u); // smoothstep
            return new BannerPresentation
            {
                Width = Mathf.Lerp(intro.Width, chip.width, eased),
                Height = Mathf.Lerp(intro.Height, chip.height, eased),
                Alpha = Mathf.Lerp(intro.Alpha, .62f, eased),
                TitleVisible = u < .5f,
            };
        }

        // ---- recover ---------------------------------------------------
        /// <summary>RECOVER is a tiny pill shown only when the driver
        /// plausibly needs it: sustained wrong-way, or stopped dead well
        /// into the race (wedged). Hidden at the start (speed is 0 for
        /// everyone) and while actually driving.</summary>
        public static bool RecoverVisible(
            RaceRoundPhase phase, bool isPaused, bool wrongWay,
            float raceTimeSeconds, float speedKph)
        {
            if (phase != RaceRoundPhase.Racing || isPaused)
                return false;
            if (wrongWay)
                return true;
            if (float.IsNaN(raceTimeSeconds) || float.IsNaN(speedKph))
                return false;
            return raceTimeSeconds > 6f && Mathf.Abs(speedKph) < 2.5f;
        }
    }
}
