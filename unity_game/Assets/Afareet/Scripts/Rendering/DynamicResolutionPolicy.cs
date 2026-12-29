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
    /// beating the budget for a sustained window. Tier steps are advisory:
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
        public const float TierStepDownAfterSeconds = 4.0f;
        public const float TierStepUpAfterSeconds = 12.0f;
        // NFS §14: no frame >50 ms in race AFTER warm-up. Frames inside
        // the warm-up window (scene build, shader compile) never count
        // as hitches and never step a tier.
        public const float WarmupSeconds = 2.5f;
        public const float HitchFrameMs = 50f;
        public const int HitchTierStepConsecutive = 3;
        public const int HitchScaleDropSteps = 2;
        private const float EmaAlpha = 0.08f;

        private float elapsedSeconds;
        private float cooldownSeconds;
        private float pinnedAtFloorOverBudgetSeconds;
        private float pinnedAtCeilingWithHeadroomSeconds;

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
        public bool IsWarmedUp => elapsedSeconds >= WarmupSeconds;
        /// <summary>>50 ms frames after warm-up, since last tier reset.</summary>
        public int HitchFrameCount { get; private set; }
        public int ConsecutiveHitchFrames { get; private set; }
        public float WorstFrameMs { get; private set; }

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
            elapsedSeconds = 0f;
            HitchFrameCount = 0;
            ConsecutiveHitchFrames = 0;
            WorstFrameMs = 0f;
            ResetTimers();
        }

        public DynamicResolutionAction Tick(float frameMs, float deltaSeconds)
        {
            if (frameMs <= 0f || float.IsNaN(frameMs) || deltaSeconds <= 0f)
                return DynamicResolutionAction.None;
            elapsedSeconds += deltaSeconds;
            if (frameMs > WorstFrameMs) WorstFrameMs = frameMs;
            // >50 ms guard: one hitch drops scale fast (bypassing the
            // EMA, which would hide it); a sustained run steps the tier.
            if (IsWarmedUp && frameMs > HitchFrameMs)
            {
                HitchFrameCount++;
                ConsecutiveHitchFrames++;
                if (ConsecutiveHitchFrames >= HitchTierStepConsecutive)
                {
                    ConsecutiveHitchFrames = 0;
                    ResetTimers();
                    return DynamicResolutionAction.StepTierDown;
                }
                if (CurrentScale > MinScale + 0.001f)
                {
                    CurrentScale = ClampScale(CurrentScale - ScaleStep * HitchScaleDropSteps);
                    cooldownSeconds = ScaleDownCooldownSeconds;
                    return DynamicResolutionAction.ScaleChanged;
                }
                return DynamicResolutionAction.None;
            }
            ConsecutiveHitchFrames = 0;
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

            pinnedAtFloorOverBudgetSeconds = IsWarmedUp && overBudget && atFloor
                ? pinnedAtFloorOverBudgetSeconds + deltaSeconds : 0f;
            pinnedAtCeilingWithHeadroomSeconds = IsWarmedUp && headroom && atCeiling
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
