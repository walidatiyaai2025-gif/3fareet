using Afareet.Race;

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

        /// <summary>Transient drift/score callouts (NFS §12 minimal HUD):
        /// visible briefly, then gone — never a permanent panel. Duration
        /// is clamped so a bad caller value cannot pin text over the road
        /// or flash it for a single frame.</summary>
        public static bool TransientMessageVisible(float elapsedSeconds, float durationSeconds)
        {
            if (float.IsNaN(elapsedSeconds) || float.IsInfinity(elapsedSeconds) ||
                float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds))
                return false;
            var duration = durationSeconds < .8f ? .8f
                : durationSeconds > 3.5f ? 3.5f : durationSeconds;
            return elapsedSeconds >= 0f && elapsedSeconds < duration;
        }

        /// <summary>Pause/results dim the driving HUD instead of stacking
        /// readable telemetry behind the overlay panel.</summary>
        public static bool HudDimmedForOverlay(RaceOverlayMode mode) =>
            mode != RaceOverlayMode.Hidden;
    }
}
