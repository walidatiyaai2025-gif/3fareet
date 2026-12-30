using System;

namespace Afareet.Rendering
{
    public enum DynamicResolutionAction
    {
        None,
        ScaleChanged,
        StepTierDown,
        StepTierUp
    }

    /// <summary>
    /// Pure dynamic-resolution + frame-time guardrail state machine.
    /// Feed it one smoothed frame time per rendered frame; it returns what
    /// the controller should do. Hysteresis is deliberate and asymmetric:
    /// scale drops fast (protect frame rate), recovers slowly (avoid
    /// oscillation/pumping), and a whole-tier step only happens after the
    /// scale has been pinned at its floor/ceiling while still missing /
    /// beating the budget for a sustained window. A step DOWN additionally
    /// requires a severe miss (see SevereOverBudgetRatio) sustained past
    /// a post-load grace period: marginal misses are absorbed by render
    /// scale alone, so Auto never drops a tier over a loading hitch, a
    /// menu, or a few heavy corners. Tier steps are advisory:
    /// the controller only honours them in Auto mode and never steps above
    /// the auto-detected ceiling tier.
    /// </summary>
    public sealed class DynamicResolutionPolicy
    {
        public const float MinAllowedScale = 0.5f;
        public const float MaxAllowedScale = 1.0f;
        public const float ScaleStep = 0.05f;
        // Deadband around the frame budget: inside it, do nothing.
        public const float OverBudgetRatio = 1.08f;
        public const float HeadroomRatio = 0.72f;
        public const float ScaleDownCooldownSeconds = 0.5f;
        public const float ScaleUpCooldownSeconds = 2.0f;
        // Sustained-severe window before a tier step down. Was 4 s at
        // any over-budget level, which could demote Medium -> Low
        // during one heavy stretch; now the miss must also be severe.
        public const float TierStepDownAfterSeconds = 8.0f;
        public const float TierStepUpAfterSeconds = 12.0f;
        // Step-down severity: smoothed frame time must exceed the
        // budget by this factor (~44 FPS at a 60 target, ~22 at 30)
        // while pinned at the scale floor. Between OverBudgetRatio
        // and this, render scale alone handles the miss.
        public const float SevereOverBudgetRatio = 1.35f;
        // No tier-step timers accumulate during this window after a
        // tier apply / scene load (shader compiles, streaming).
        public const float TierStepGraceSeconds = 6.0f;
        private const float EmaAlpha = 0.08f;

        private float cooldownSeconds;
        private float pinnedAtFloorOverBudgetSeconds;
        private float pinnedAtCeilingWithHeadroomSeconds;
        private float tierStepGraceSeconds;

        public DynamicResolutionPolicy(int targetFps, float initialScale, float minScale, float maxScale)
        {
            Configure(targetFps, minScale, maxScale);
            CurrentScale = ClampScale(initialScale);
        }

        public int TargetFps { get; private set; }
        public float MinScale { get; private set; }
        public float MaxScale { get; private set; }
        public float CurrentScale { get; private set; }
        public float SmoothedFrameMs { get; private set; }
        public float FrameBudgetMs => 1000f / TargetFps;

        public void Configure(int targetFps, float minScale, float maxScale)
        {
            if (targetFps != 30 && targetFps != 60)
                throw new ArgumentOutOfRangeException(nameof(targetFps), "FPS target must be 30 or 60.");
            if (minScale < MinAllowedScale || maxScale > MaxAllowedScale || minScale > maxScale)
                throw new ArgumentOutOfRangeException(nameof(minScale), "Invalid dynamic-resolution scale range.");
            TargetFps = targetFps;
            MinScale = minScale;
            MaxScale = maxScale;
            CurrentScale = ClampScale(CurrentScale == 0f ? maxScale : CurrentScale);
            ResetTimers();
        }

        /// <summary>Call after a tier change so stale pressure cannot re-trigger.</summary>
        public void ResetForTier(float initialScale)
        {
            CurrentScale = ClampScale(initialScale);
            SmoothedFrameMs = 0f;
            ResetTimers();
            BeginGracePeriod();
        }

        /// <summary>Scene load / resume: freeze tier-step timers while
        /// shaders compile and content streams in. Render scale keeps
        /// adapting; only whole-tier steps wait.</summary>
        public void BeginGracePeriod()
        {
            tierStepGraceSeconds = TierStepGraceSeconds;
            pinnedAtFloorOverBudgetSeconds = 0f;
            pinnedAtCeilingWithHeadroomSeconds = 0f;
        }

        public DynamicResolutionAction Tick(float frameMs, float deltaSeconds)
        {
            if (frameMs <= 0f || float.IsNaN(frameMs) || deltaSeconds <= 0f)
                return DynamicResolutionAction.None;
            // Clamp hitches (loading, GC) so one spike cannot crater scale.
            var sample = Math.Min(frameMs, FrameBudgetMs * 3f);
            SmoothedFrameMs = SmoothedFrameMs <= 0f
                ? sample
                : SmoothedFrameMs + (sample - SmoothedFrameMs) * EmaAlpha;
            cooldownSeconds = Math.Max(0f, cooldownSeconds - deltaSeconds);

            var overBudget = SmoothedFrameMs > FrameBudgetMs * OverBudgetRatio;
            var headroom = SmoothedFrameMs < FrameBudgetMs * HeadroomRatio;
            var atFloor = CurrentScale <= MinScale + 0.001f;
            var atCeiling = CurrentScale >= MaxScale - 0.001f;

            tierStepGraceSeconds = Math.Max(0f, tierStepGraceSeconds - deltaSeconds);
            var severeOverBudget =
                SmoothedFrameMs > FrameBudgetMs * SevereOverBudgetRatio;
            pinnedAtFloorOverBudgetSeconds =
                severeOverBudget && atFloor && tierStepGraceSeconds <= 0f
                    ? pinnedAtFloorOverBudgetSeconds + deltaSeconds : 0f;
            pinnedAtCeilingWithHeadroomSeconds =
                headroom && atCeiling && tierStepGraceSeconds <= 0f
                    ? pinnedAtCeilingWithHeadroomSeconds + deltaSeconds : 0f;

            if (pinnedAtFloorOverBudgetSeconds >= TierStepDownAfterSeconds)
            {
                ResetTimers();
                return DynamicResolutionAction.StepTierDown;
            }
            if (pinnedAtCeilingWithHeadroomSeconds >= TierStepUpAfterSeconds)
            {
                ResetTimers();
                return DynamicResolutionAction.StepTierUp;
            }
            if (cooldownSeconds > 0f) return DynamicResolutionAction.None;

            if (overBudget && !atFloor)
            {
                CurrentScale = ClampScale(CurrentScale - ScaleStep);
                cooldownSeconds = ScaleDownCooldownSeconds;
                return DynamicResolutionAction.ScaleChanged;
            }
            if (headroom && !atCeiling)
            {
                CurrentScale = ClampScale(CurrentScale + ScaleStep);
                cooldownSeconds = ScaleUpCooldownSeconds;
                return DynamicResolutionAction.ScaleChanged;
            }
            return DynamicResolutionAction.None;
        }

        private float ClampScale(float scale) =>
            Math.Max(MinScale, Math.Min(MaxScale, scale));

        private void ResetTimers()
        {
            cooldownSeconds = 0f;
            pinnedAtFloorOverBudgetSeconds = 0f;
            pinnedAtCeilingWithHeadroomSeconds = 0f;
        }
    }
}
