using Afareet.Rendering;

namespace Afareet.Vehicle
{
    /// <summary>Bridges MobileRenderQualityController tier contract to
    /// Vehicle VFX/PostFx int tiers (0 Low, 1 Mid, 2 High; Ultra=High).</summary>
    public static class QualityTierBridge
    {
        public static int VfxTier => MobileRenderQualityController.CurrentTier switch
        {
            MobileRenderTier.Low => VehicleVfxBudgetPolicy.TierLow,
            MobileRenderTier.Mid => VehicleVfxBudgetPolicy.TierMid,
            _ => VehicleVfxBudgetPolicy.TierHigh
        };
        public static bool PostEnabledByTier =>
            !MobileRenderQualityController.HasAppliedTier
            || MobileRenderQualityController.CurrentBudget.PostProcessingEnabled;
    }
}
