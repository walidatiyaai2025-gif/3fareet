using System;

namespace Afareet.Race
{
    public enum RaceRoundPhase { Ready, Countdown, Racing, Results }

    public sealed class RaceRoundFlowState
    {
        private const float CountdownEpsilonSeconds = 0.0001f;

        public RaceRoundPhase Phase { get; private set; } = RaceRoundPhase.Ready;
        public float CountdownRemaining { get; private set; }
        public float FinishTime { get; private set; } = -1f;
        public int RoundNumber { get; private set; } = 1;

        public void BeginCountdown(float seconds)
        {
            if (seconds <= 0f) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (Phase != RaceRoundPhase.Ready) throw new InvalidOperationException();
            CountdownRemaining = seconds;
            Phase = RaceRoundPhase.Countdown;
        }

        public bool TickCountdown(float deltaTime)
        {
            if (deltaTime < 0f) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (Phase != RaceRoundPhase.Countdown) return false;

            CountdownRemaining = Math.Max(0f, CountdownRemaining - deltaTime);
            if (CountdownRemaining > CountdownEpsilonSeconds) return false;

            CountdownRemaining = 0f;
            Phase = RaceRoundPhase.Racing;
            return true;
        }

        public void Finish(float finishTime)
        {
            if (Phase != RaceRoundPhase.Racing) throw new InvalidOperationException();
            if (finishTime < 0f) throw new ArgumentOutOfRangeException(nameof(finishTime));
            FinishTime = finishTime;
            Phase = RaceRoundPhase.Results;
        }

        public void Restart()
        {
            if (Phase != RaceRoundPhase.Results) throw new InvalidOperationException();
            ResetToReady();
        }

        /// <summary>Abort back to Ready from any phase (pause-menu
        /// restart mid-race / during countdown). No result is recorded
        /// for the aborted run; settlement only happens on Results.</summary>
        public void ResetToReady()
        {
            RoundNumber++;
            CountdownRemaining = 0f;
            FinishTime = -1f;
            Phase = RaceRoundPhase.Ready;
        }
    }
}
