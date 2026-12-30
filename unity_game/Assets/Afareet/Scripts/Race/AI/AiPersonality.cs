namespace Afareet.Race.AI
{
    /// <summary>
    /// Original rival archetypes for 3Fareet. A personality never changes a
    /// rival's hard pace ceiling (that stays with RivalPacePolicy); it
    /// changes HOW the rival gets there: line usage, braking bravery,
    /// overtaking patience, blocking, mistake flavour and launch reaction.
    /// </summary>
    public enum AiArchetype
    {
        /// <summary>Textbook lines, patient overtakes, rarely blocks, few mistakes.</summary>
        Clean = 0,
        /// <summary>Close following, early commitment, defends hard, more mistakes.</summary>
        Aggressive = 1,
        /// <summary>Inconsistent line and braking, frequent small mistakes.</summary>
        Erratic = 2,
        /// <summary>Protects position, covers the inside, cautious in traffic.</summary>
        Defensive = 3,
        /// <summary>Brakes latest, uses the most road, drifts happily.</summary>
        LateBraker = 4
    }

    /// <summary>Immutable personality numbers, all 0..1 unless noted.</summary>
    public readonly struct AiPersonalityProfile
    {
        public AiArchetype Archetype { get; }
        /// <summary>How hard the rival commits to gaps and close following.</summary>
        public float Aggression01 { get; }
        /// <summary>Repeatability of line/braking; low = more/larger mistakes.</summary>
        public float Consistency01 { get; }
        /// <summary>Fraction of the usable road width used by the racing line.</summary>
        public float LineUsage01 { get; }
        /// <summary>How late the rival is willing to brake for a corner.</summary>
        public float BrakingBravery01 { get; }
        /// <summary>Willingness to cover a rival approaching from behind.</summary>
        public float Blocking01 { get; }
        /// <summary>How long the rival will sit behind a slower car before forcing a move.</summary>
        public float OvertakePatience01 { get; }
        /// <summary>Multiplier on the base mistake rate (1 = average).</summary>
        public float MistakeRateScale { get; }
        /// <summary>Base launch/decision reaction time in seconds.</summary>
        public float ReactionSeconds { get; }
        /// <summary>Willingness to drift a fast corner instead of gripping.</summary>
        public float DriftAffinity01 { get; }
        /// <summary>Preferred overtaking side: -1 left, +1 right.</summary>
        public float PreferredSide { get; }

        public AiPersonalityProfile(
            AiArchetype archetype, float aggression01, float consistency01,
            float lineUsage01, float brakingBravery01, float blocking01,
            float overtakePatience01, float mistakeRateScale,
            float reactionSeconds, float driftAffinity01, float preferredSide)
        {
            Archetype = archetype;
            Aggression01 = AiMath.Clamp01(aggression01);
            Consistency01 = AiMath.Clamp01(consistency01);
            LineUsage01 = AiMath.Clamp01(lineUsage01);
            BrakingBravery01 = AiMath.Clamp01(brakingBravery01);
            Blocking01 = AiMath.Clamp01(blocking01);
            OvertakePatience01 = AiMath.Clamp01(overtakePatience01);
            MistakeRateScale = AiMath.Clamp(mistakeRateScale, 0.1f, 3f);
            ReactionSeconds = AiMath.Clamp(reactionSeconds, 0.05f, 1f);
            DriftAffinity01 = AiMath.Clamp01(driftAffinity01);
            PreferredSide = preferredSide < 0f ? -1f : 1f;
        }

        internal AiPersonalityProfile WithJitter(int seed, int saltBase)
        {
            float Jitter(int salt, float amount) =>
                (AiMath.Hash01(seed, saltBase + salt) - 0.5f) * 2f * amount;

            return new AiPersonalityProfile(
                Archetype,
                Aggression01 + Jitter(1, 0.06f),
                Consistency01 + Jitter(2, 0.05f),
                LineUsage01 + Jitter(3, 0.05f),
                BrakingBravery01 + Jitter(4, 0.06f),
                Blocking01 + Jitter(5, 0.06f),
                OvertakePatience01 + Jitter(6, 0.06f),
                MistakeRateScale * (1f + Jitter(7, 0.15f)),
                ReactionSeconds + Jitter(8, 0.04f),
                DriftAffinity01 + Jitter(9, 0.06f),
                AiMath.Hash01(seed, saltBase + 10) < 0.5f ? -1f : 1f);
        }
    }

    public static class AiPersonality
    {
        /// <summary>Canonical numbers for an archetype (no per-rival jitter).</summary>
        public static AiPersonalityProfile For(AiArchetype archetype)
        {
            switch (archetype)
            {
                case AiArchetype.Aggressive:
                    return new AiPersonalityProfile(archetype,
                        aggression01: 0.92f, consistency01: 0.55f, lineUsage01: 0.88f,
                        brakingBravery01: 0.85f, blocking01: 0.85f, overtakePatience01: 0.25f,
                        mistakeRateScale: 1.35f, reactionSeconds: 0.20f,
                        driftAffinity01: 0.65f, preferredSide: 1f);
                case AiArchetype.Erratic:
                    return new AiPersonalityProfile(archetype,
                        aggression01: 0.65f, consistency01: 0.25f, lineUsage01: 0.95f,
                        brakingBravery01: 0.60f, blocking01: 0.40f, overtakePatience01: 0.35f,
                        mistakeRateScale: 2.0f, reactionSeconds: 0.34f,
                        driftAffinity01: 0.80f, preferredSide: -1f);
                case AiArchetype.Defensive:
                    return new AiPersonalityProfile(archetype,
                        aggression01: 0.45f, consistency01: 0.80f, lineUsage01: 0.70f,
                        brakingBravery01: 0.45f, blocking01: 0.95f, overtakePatience01: 0.70f,
                        mistakeRateScale: 0.70f, reactionSeconds: 0.28f,
                        driftAffinity01: 0.30f, preferredSide: -1f);
                case AiArchetype.LateBraker:
                    return new AiPersonalityProfile(archetype,
                        aggression01: 0.75f, consistency01: 0.65f, lineUsage01: 1.0f,
                        brakingBravery01: 0.98f, blocking01: 0.55f, overtakePatience01: 0.45f,
                        mistakeRateScale: 1.10f, reactionSeconds: 0.22f,
                        driftAffinity01: 0.90f, preferredSide: 1f);
                case AiArchetype.Clean:
                default:
                    return new AiPersonalityProfile(AiArchetype.Clean,
                        aggression01: 0.50f, consistency01: 0.92f, lineUsage01: 0.82f,
                        brakingBravery01: 0.55f, blocking01: 0.35f, overtakePatience01: 0.85f,
                        mistakeRateScale: 0.45f, reactionSeconds: 0.26f,
                        driftAffinity01: 0.40f, preferredSide: 1f);
            }
        }

        /// <summary>
        /// Deterministic mixed field: rival slots cycle through archetypes
        /// (slot 0 Clean, 1 Aggressive, 2 Erratic, 3 Defensive,
        /// 4 LateBraker, then repeat) with small seeded jitter so two
        /// rivals of the same archetype are not clones. The same
        /// (slot, seed) always yields the same driver.
        /// </summary>
        public static AiPersonalityProfile ForRivalSlot(int rivalIndex, int seed)
        {
            var slot = rivalIndex < 0 ? 0 : rivalIndex;
            var archetype = (AiArchetype)(slot % 5);
            return For(archetype).WithJitter(seed, 1000 + slot * 97);
        }
    }
}
