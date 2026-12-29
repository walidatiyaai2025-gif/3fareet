using System;
using Afareet.Rendering;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Bridges MobileRenderQualityController tier contract to Vehicle
    /// VFX/PostFx. VfxTier is the legacy int tier (0 Low, 1 Mid, 2 High;
    /// Ultra maps to High there because VehicleVfxBudgetPolicy/PostFxPolicy
    /// only define three budgets) — Ultra still differs via the budget
    /// passthroughs below (post resolution, particles, traffic, textures,
    /// reflections), which consumers should prefer over the int tier.
    /// Pre-apply defaults mirror the Mid profile so early spawns are safe.
    /// </summary>
    public static class QualityTierBridge
    {
        private static bool Applied => MobileRenderQualityController.HasAppliedTier;
        private static QualityTierBudget Budget => MobileRenderQualityController.CurrentBudget;

        public static int VfxTier => MobileRenderQualityController.CurrentTier switch
        {
            MobileRenderTier.Low => VehicleVfxBudgetPolicy.TierLow,
            MobileRenderTier.Mid => VehicleVfxBudgetPolicy.TierMid,
            _ => VehicleVfxBudgetPolicy.TierHigh
        };

        public static bool IsUltra =>
            Applied && MobileRenderQualityController.CurrentTier == MobileRenderTier.Ultra;

        public static bool PostEnabledByTier => !Applied || Budget.PostProcessingEnabled;
        public static float PostResolutionScale => Applied ? Budget.PostResolutionScale : 0.5f;
        public static float ParticleBudgetScale => Applied ? Budget.ParticleBudgetScale : 0.6f;
        /// <summary>Global particle ceiling for the tier (shared, not per system).</summary>
        public static int GlobalMaxParticles => Applied ? Budget.MaxParticles : 2000;
        public static float TrafficDensityScale => Applied ? Budget.TrafficDensityScale : 0.7f;
        public static int MaxTrafficVehicles => Applied ? Budget.MaxTrafficVehicles : 14;
        public static int TextureMipmapLimit => Applied ? Budget.TextureMipmapLimit : 0;
        public static bool RealtimeReflections => Applied && Budget.RealtimeReflectionProbes;

        /// <summary>Scale an authored count by the tier budget, capped.
        /// Pure so EditMode tests can pin the arithmetic.</summary>
        public static int ScaledCount(int authoredCount, float scale, int cap)
        {
            if (authoredCount <= 0) return 0;
            var clamped = Math.Max(0f, Math.Min(1f, scale));
            var scaled = (int)Math.Ceiling(authoredCount * clamped);
            return cap > 0 ? Math.Min(scaled, cap) : scaled;
        }

        /// <summary>Authored traffic total -> tier traffic count.</summary>
        public static int TrafficCount(int authoredVehicles) =>
            ScaledCount(authoredVehicles, TrafficDensityScale, MaxTrafficVehicles);

        /// <summary>Authored per-system particle max -> tier-scaled max.
        /// The global ceiling is shared: callers must not each claim it.</summary>
        public static int ParticleCount(int authoredMaxParticles) =>
            ScaledCount(authoredMaxParticles, ParticleBudgetScale, 0);
    }
}
