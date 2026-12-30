namespace Afareet.Rendering.GradePerf
{
    /// <summary>What the single-owner guard must do on a camera.</summary>
    public readonly struct PostOwnershipDecision
    {
        public PostOwnershipDecision(
            bool disableLegacyAdvanced, int duplicateOwnersToDisable,
            bool ownerMissing)
        {
            DisableLegacyAdvanced = disableLegacyAdvanced;
            DuplicateOwnersToDisable = duplicateOwnersToDisable;
            OwnerMissing = ownerMissing;
        }

        /// <summary>AdvancedPostFxPass instances found: disable all.
        /// Its bloom/ACES/LUT already fold into the owner; running it
        /// stacks a second grade + bloom (double exposure/saturation).</summary>
        public bool DisableLegacyAdvanced { get; }
        /// <summary>Extra AfareetPostFxPass instances beyond the first:
        /// each would re-grade the previous one's output.</summary>
        public int DuplicateOwnersToDisable { get; }
        /// <summary>No owner on the camera. The guard does NOT install
        /// one (AfareetPostFxPass's own Installer owns installation);
        /// it only reports, so menu/overlay cameras stay untouched.</summary>
        public bool OwnerMissing { get; }

        public bool IsClean =>
            !DisableLegacyAdvanced && DuplicateOwnersToDisable == 0 && !OwnerMissing;
    }

    /// <summary>
    /// Single-owner post policy. At base 66989c2 the owner is
    /// AfareetPostFxPass (Vehicle assembly): it self-installs on
    /// MainCamera, disables a legacy AdvancedPostFxPass on its own
    /// camera in Awake, and AdvancedGraphicsBootstrap disables the
    /// legacy pass on Camera.main. Gaps this closes: duplicates of the
    /// owner itself (installer race / scene-authored copy + installed
    /// copy both grading), legacy pass on a non-main racing camera,
    /// and no auditable decision/log when stacking is prevented.
    /// Detection is by component type name because Afareet.Rendering
    /// must not reference the Vehicle assembly (Vehicle references
    /// Rendering). Pure decision; GradePerfPostGuard applies it.
    /// </summary>
    public static class PostOwnershipPolicy
    {
        public const string OwnerTypeName = "AfareetPostFxPass";
        public const string LegacyTypeName = "AdvancedPostFxPass";

        public static PostOwnershipDecision Decide(
            int ownerCount, int legacyCount)
        {
            if (ownerCount < 0) ownerCount = 0;
            if (legacyCount < 0) legacyCount = 0;
            return new PostOwnershipDecision(
                disableLegacyAdvanced: legacyCount > 0,
                duplicateOwnersToDisable: ownerCount > 1 ? ownerCount - 1 : 0,
                ownerMissing: ownerCount == 0);
        }

        /// <summary>
        /// Fold-in precedence, highest first, for merge review: exactly
        /// one row may write grade uniforms. Weather deltas are relative
        /// multipliers on the fold-in values, not a second grade.
        /// </summary>
        public static readonly string[] GradePrecedence =
        {
            "1. NightGradePolicy.FoldInFor (absolute uniforms, this slice)",
            "2. PostFxPolicy weather modifiers (relative exposure/sat/bloom deltas only)",
            "3. Speed-line/flash/nitro transients (additive, owner-local)",
            "NEVER: PostFxPolicy.GradeForStage + AdvancedGraphicsPolicy.GradeForStage stacked",
            "NEVER: AdvancedPostFxPass OnRenderImage alongside the owner",
        };
    }
}
