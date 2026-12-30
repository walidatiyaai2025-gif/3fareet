using System;

namespace Afareet.Rendering.GradePerf
{
    public enum GuardrailAction
    {
        Hold = 0,
        /// <summary>Shed one ladder step (least-visible cost first).</summary>
        DegradeStep = 1,
        /// <summary>Restore one ladder step (sustained headroom only).</summary>
        RecoverStep = 2,
        /// <summary>Ladder exhausted and still over budget: hand over to
        /// DynamicResolutionPolicy floor / tier step-down.</summary>
        EscalateToTierStep = 3,
    }

    /// <summary>
    /// FPS guardrail ladder that complements DynamicResolutionPolicy.
    /// Dynamic resolution alone protects frame rate by shrinking the
    /// whole image (soft/washed look); this ladder sheds the least
    /// visible costs first and only escalates to resolution floor /
    /// tier step when feature shedding was not enough:
    ///   step 1: grain + chromatic aberration off (invisible in motion)
    ///   step 2: bloom blur iterations -1 (slightly tighter glow)
    ///   step 3: reflections half-rate, then scale -0.15
    ///   step 4: volumetric cones and rain halved
    ///   step 5: underglow/headlight cones trimmed to hero + nearest
    ///   step 6: escalate (dynamic-res floor, then tier step-down)
    /// Recovery walks the ladder back up one step at a time and needs
    /// much longer sustained headroom than degradation, so the image
    /// does not pump. Pure and stateless: the controller owns the
    /// current step + timers and feeds windowed p95 frame time.
    /// Targets are the player's 30/60 choice; budgets are 33.3/16.7 ms.
    /// </summary>
    public static class FpsGuardrailPolicy
    {
        public const int MaxStep = 6;
        /// <summary>p95 over budget by this ratio = degrade.</summary>
        public const float DegradeRatio = 1.15f;
        /// <summary>p95 over budget by this ratio = degrade immediately,
        /// no sustained-window wait (thermal cliff / wrong tier).</summary>
        public const float SevereRatio = 1.50f;
        /// <summary>p95 under budget by this ratio = headroom.</summary>
        public const float RecoverRatio = 0.70f;
        public const float DegradeAfterSeconds = 3.0f;
        public const float RecoverAfterSeconds = 10.0f;
        /// <summary>Never change steps more often than this.</summary>
        public const float MinStepIntervalSeconds = 2.0f;

        public static float FrameBudgetMs(int targetFps)
        {
            if (targetFps != 30 && targetFps != 60)
                throw new ArgumentOutOfRangeException(
                    nameof(targetFps), "FPS target must be 30 or 60.");
            return 1000f / targetFps;
        }

        /// <param name="p95FrameMs">Windowed p95 frame time (not mean:
        /// mean hides the hitches players feel).</param>
        /// <param name="currentStep">0..MaxStep ladder position.</param>
        /// <param name="secondsOverBudget">How long p95 has stayed over
        /// the degrade threshold (controller-tracked, reset on change).</param>
        /// <param name="secondsWithHeadroom">How long p95 has stayed
        /// under the recover threshold.</param>
        /// <param name="secondsSinceLastStep">Cooldown since last change.</param>
        public static GuardrailAction Evaluate(
            float p95FrameMs, int targetFps, int currentStep,
            float secondsOverBudget, float secondsWithHeadroom,
            float secondsSinceLastStep)
        {
            var budget = FrameBudgetMs(targetFps);
            if (!(p95FrameMs > 0f) || float.IsNaN(p95FrameMs))
                return GuardrailAction.Hold;
            var step = Math.Max(0, Math.Min(MaxStep, currentStep));
            var ratio = p95FrameMs / budget;

            if (ratio > DegradeRatio)
            {
                var sustained = secondsOverBudget >= DegradeAfterSeconds;
                var severe = ratio > SevereRatio;
                if (!sustained && !severe) return GuardrailAction.Hold;
                if (secondsSinceLastStep < MinStepIntervalSeconds && !severe)
                    return GuardrailAction.Hold;
                return step >= MaxStep
                    ? GuardrailAction.EscalateToTierStep
                    : GuardrailAction.DegradeStep;
            }

            if (ratio < RecoverRatio && step > 0 &&
                secondsWithHeadroom >= RecoverAfterSeconds &&
                secondsSinceLastStep >= MinStepIntervalSeconds)
                return GuardrailAction.RecoverStep;

            return GuardrailAction.Hold;
        }

        /// <summary>
        /// Budget with ladder steps applied. Grade composite, exposure
        /// and LUT are never shed — the night identity survives every
        /// step; only cost around it is trimmed.
        /// </summary>
        public static PerfBudget ApplyStep(PerfBudget budget, int step)
        {
            step = Math.Max(0, Math.Min(MaxStep, step));
            if (step == 0) return budget;

            var bloomIterations = budget.BloomBlurIterations;
            var reflectionScale = budget.ReflectionResolutionScale;
            var reflectionEveryN = budget.ReflectionUpdateEveryNFrames;
            var cones = budget.MaxVolumetricCones;
            var rain = budget.RainMaxParticles;
            var rainDensity = budget.RainDensityScale;
            var underglowCars = budget.UnderglowCars;
            var headlightCars = budget.HeadlightConeCars;

            if (step >= 2 && budget.Bloom)
                bloomIterations = Math.Max(0, bloomIterations - 1);
            if (step >= 3 && budget.PlanarReflections)
            {
                reflectionEveryN = Math.Max(2, reflectionEveryN);
                reflectionScale = Math.Max(0.20f, reflectionScale - 0.15f);
            }
            if (step >= 4)
            {
                cones /= 2;
                rain /= 2;
                rainDensity *= 0.5f;
            }
            if (step >= 5)
            {
                underglowCars = Math.Min(underglowCars, 2);
                headlightCars = Math.Min(headlightCars, 2);
            }

            return new PerfBudget(
                budget.Tier, budget.DefaultTargetFps,
                budget.MinRenderScale, budget.MaxRenderScale,
                budget.PlanarReflections, reflectionScale,
                budget.ReflectionMaxWidth, budget.ReflectionMaxHeight,
                reflectionEveryN,
                budget.Bloom, budget.BloomDivisor, bloomIterations,
                budget.BloomBlurStepScale,
                budget.Volumetrics && cones > 0, cones,
                budget.MaxInstancesPerBatch, budget.InstanceCullMeters,
                rain, rainDensity,
                underglowCars, budget.UnderglowMode,
                headlightCars, budget.CompositeGradeAlwaysOn);
        }

        /// <summary>Step 1 sheds grain/CA; the owner asks this instead of
        /// hard-coding the ladder.</summary>
        public static bool GrainAndCaShed(int step) => step >= 1;

        /// <summary>Effective grain under ladder + tier + user settings.</summary>
        public static float EffectiveGrain(GradeFoldIn foldIn, int step) =>
            GrainAndCaShed(step) ? 0f : foldIn.Grain;

        public static bool EffectiveChromaticAberration(GradeFoldIn foldIn, int step) =>
            !GrainAndCaShed(step) && foldIn.ChromaticAberration;
    }
}
