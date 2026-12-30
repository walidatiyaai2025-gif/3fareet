using UnityEngine;

namespace Afareet.UI.Content
{
    public enum TutorialStep
    {
        Steer = 0,
        Nitro = 1,
        Drift = 2,
        Checkpoint = 3,
        Done = 4
    }

    /// <summary>Live driving signals the tracker feeds the tutorial.</summary>
    public struct TutorialSignals
    {
        public bool Steered;
        public bool NitroUsed;
        public bool Drifted;
        public bool CheckpointPassed;
    }

    /// <summary>
    /// Pure first-race tutorial state machine: steer, nitro, drift,
    /// checkpoint, in that order. A step completes when its signal fires
    /// or after <see cref="StepTimeoutSeconds"/> so a player who cannot
    /// (or will not) perform an action is never stuck behind a prompt.
    /// Skip finishes immediately from any step.
    /// </summary>
    public sealed class TutorialPolicy
    {
        public const float StepTimeoutSeconds = 14f;
        public const float DoneHoldSeconds = 3f;

        public TutorialStep Step { get; private set; } = TutorialStep.Steer;
        public bool Skipped { get; private set; }
        public bool IsFinished => Step == TutorialStep.Done && doneElapsed >= DoneHoldSeconds;

        private float stepElapsed;
        private float doneElapsed;

        public string PromptKey => Step switch
        {
            TutorialStep.Steer => "tutorial_steer",
            TutorialStep.Nitro => "tutorial_nitro",
            TutorialStep.Drift => "tutorial_drift",
            TutorialStep.Checkpoint => "tutorial_checkpoint",
            _ => "tutorial_done"
        };

        public void Skip()
        {
            Skipped = true;
            Step = TutorialStep.Done;
            doneElapsed = DoneHoldSeconds;
        }

        /// <summary>Advance with one frame of signals. Returns true on the
        /// frame the step changes.</summary>
        public bool Tick(TutorialSignals signals, float deltaSeconds)
        {
            if (IsFinished)
                return false;
            var dt = Mathf.Max(0f, deltaSeconds);
            if (Step == TutorialStep.Done)
            {
                doneElapsed += dt;
                return false;
            }

            stepElapsed += dt;
            var satisfied = Step switch
            {
                TutorialStep.Steer => signals.Steered,
                TutorialStep.Nitro => signals.NitroUsed,
                TutorialStep.Drift => signals.Drifted,
                TutorialStep.Checkpoint => signals.CheckpointPassed,
                _ => false
            };
            if (!satisfied && stepElapsed < StepTimeoutSeconds)
                return false;

            Step = (TutorialStep)((int)Step + 1);
            stepElapsed = 0f;
            if (Step == TutorialStep.Done)
                doneElapsed = 0f;
            return true;
        }
    }

    /// <summary>
    /// Persistence for the tutorial: shown on the first race only, then
    /// never again unless the player asks for a replay from Settings
    /// (one-shot flag consumed by the next race).
    /// </summary>
    public static class TutorialStore
    {
        public const string CompletedKey = "afareet.tutorial.completed.v1";
        public const string ReplayRequestedKey = "afareet.tutorial.replay_requested";

        public static bool Completed => PlayerPrefs.GetInt(CompletedKey, 0) == 1;
        public static bool ReplayRequested =>
            PlayerPrefs.GetInt(ReplayRequestedKey, 0) == 1;

        /// <summary>First run, or an explicit Settings replay.</summary>
        public static bool ShouldShowInNextRace => !Completed || ReplayRequested;

        public static void MarkCompleted()
        {
            PlayerPrefs.SetInt(CompletedKey, 1);
            PlayerPrefs.SetInt(ReplayRequestedKey, 0);
            PlayerPrefs.Save();
        }

        public static void RequestReplay()
        {
            PlayerPrefs.SetInt(ReplayRequestedKey, 1);
            PlayerPrefs.Save();
        }
    }
}
