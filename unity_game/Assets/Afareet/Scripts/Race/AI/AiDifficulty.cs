namespace Afareet.Race.AI
{
    /// <summary>
    /// Player-facing difficulty tiers. A tier scales decision quality,
    /// reaction, mistake rate and rubber-band strength; it does NOT lift a
    /// rival past the RivalPacePolicy hard ceiling (0.97), so even Elite
    /// rivals stay beatable by a clean full-throttle player lap.
    /// </summary>
    public enum AiDifficultyTier
    {
        Rookie = 0,
        Club = 1,
        Pro = 2,
        Elite = 3
    }

    public readonly struct AiDifficultyProfile
    {
        public AiDifficultyTier Tier { get; }
        /// <summary>Additive pace offset applied before the hard clamp.</summary>
        public float PaceOffset { get; }
        /// <summary>Multiplier on personality reaction time (lower = sharper).</summary>
        public float ReactionScale { get; }
        /// <summary>Multiplier on mistake rate (higher = sloppier).</summary>
        public float MistakeRateScale { get; }
        /// <summary>0..1 strength of the subtle rubber band (see AiRubberBandPolicy).</summary>
        public float RubberBandStrength01 { get; }
        /// <summary>0..1 quality of overtake/block choices (gap acceptance).</summary>
        public float DecisionQuality01 { get; }
        /// <summary>0..1 caution around ambient traffic (earlier lift/brake).</summary>
        public float TrafficCaution01 { get; }

        public AiDifficultyProfile(
            AiDifficultyTier tier, float paceOffset, float reactionScale,
            float mistakeRateScale, float rubberBandStrength01,
            float decisionQuality01, float trafficCaution01)
        {
            Tier = tier;
            PaceOffset = AiMath.Clamp(paceOffset, -0.12f, 0.08f);
            ReactionScale = AiMath.Clamp(reactionScale, 0.4f, 2f);
            MistakeRateScale = AiMath.Clamp(mistakeRateScale, 0.05f, 3f);
            RubberBandStrength01 = AiMath.Clamp01(rubberBandStrength01);
            DecisionQuality01 = AiMath.Clamp01(decisionQuality01);
            TrafficCaution01 = AiMath.Clamp01(trafficCaution01);
        }
    }

    public static class AiDifficulty
    {
        public static AiDifficultyProfile For(AiDifficultyTier tier)
        {
            switch (tier)
            {
                case AiDifficultyTier.Rookie:
                    return new AiDifficultyProfile(tier,
                        paceOffset: -0.060f, reactionScale: 1.45f, mistakeRateScale: 1.70f,
                        rubberBandStrength01: 0.90f, decisionQuality01: 0.35f,
                        trafficCaution01: 0.85f);
                case AiDifficultyTier.Pro:
                    return new AiDifficultyProfile(tier,
                        paceOffset: 0.015f, reactionScale: 0.85f, mistakeRateScale: 0.75f,
                        rubberBandStrength01: 0.45f, decisionQuality01: 0.80f,
                        trafficCaution01: 0.45f);
                case AiDifficultyTier.Elite:
                    return new AiDifficultyProfile(tier,
                        paceOffset: 0.040f, reactionScale: 0.65f, mistakeRateScale: 0.45f,
                        rubberBandStrength01: 0.25f, decisionQuality01: 0.95f,
                        trafficCaution01: 0.30f);
                case AiDifficultyTier.Club:
                default:
                    return new AiDifficultyProfile(AiDifficultyTier.Club,
                        paceOffset: -0.020f, reactionScale: 1.10f, mistakeRateScale: 1.15f,
                        rubberBandStrength01: 0.70f, decisionQuality01: 0.60f,
                        trafficCaution01: 0.65f);
            }
        }

        /// <summary>
        /// Default tier for a stage's 1..5 difficulty pips (StageRegistry),
        /// used when the player has not picked a tier explicitly. Stage pace
        /// scaling (RivalPaceScale) still applies on top of this.
        /// </summary>
        public static AiDifficultyTier FromStageDifficulty(int stageDifficulty)
        {
            if (stageDifficulty <= 1) return AiDifficultyTier.Rookie;
            if (stageDifficulty == 2) return AiDifficultyTier.Club;
            if (stageDifficulty == 3) return AiDifficultyTier.Pro;
            return AiDifficultyTier.Elite;
        }
    }
}
