using System;

namespace Afareet.Race.AI
{
    /// <summary>What the rival is trying to do this tick. Priority order in
    /// AiDecisionPolicy: AvoidTraffic &gt; Overtake/Follow &gt; Block &gt; Cruise.
    /// Recover is produced by AiRecoveryPolicy and overrides everything.</summary>
    public enum AiManoeuvre
    {
        Cruise = 0,
        Follow = 1,
        OvertakeLeft = 2,
        OvertakeRight = 3,
        Block = 4,
        AvoidTraffic = 5,
        Recover = 6
    }

    /// <summary>
    /// Snapshot of what a rival can "see", in track-relative terms so the
    /// policy stays pure. Gaps are metres along the road to the nearest
    /// relevant car; use float.PositiveInfinity when there is none.
    /// Laterals are metres right of centreline. Clearances are 0..1
    /// (1 = fully clear side).
    /// </summary>
    public readonly struct AiPerception
    {
        public float OwnSpeedKph { get; }
        public float OwnLateralMeters { get; }
        /// <summary>Racing-line lateral the rival would cruise on.</summary>
        public float LineLateralMeters { get; }
        public float UsableHalfWidthMeters { get; }
        public float RivalAheadGapMeters { get; }
        public float RivalAheadLateralMeters { get; }
        public float RivalAheadSpeedKph { get; }
        public float TrafficAheadGapMeters { get; }
        public float TrafficAheadLateralMeters { get; }
        public float TrafficAheadSpeedKph { get; }
        public float RivalBehindGapMeters { get; }
        public float RivalBehindLateralMeters { get; }
        public float LeftClearance01 { get; }
        public float RightClearance01 { get; }
        public float CornerSeverity01 { get; }

        public AiPerception(
            float ownSpeedKph, float ownLateralMeters, float lineLateralMeters,
            float usableHalfWidthMeters,
            float rivalAheadGapMeters, float rivalAheadLateralMeters, float rivalAheadSpeedKph,
            float trafficAheadGapMeters, float trafficAheadLateralMeters, float trafficAheadSpeedKph,
            float rivalBehindGapMeters, float rivalBehindLateralMeters,
            float leftClearance01, float rightClearance01, float cornerSeverity01)
        {
            OwnSpeedKph = Math.Max(0f, AiMath.Sanitize(ownSpeedKph, 0f));
            OwnLateralMeters = AiMath.Sanitize(ownLateralMeters, 0f);
            LineLateralMeters = AiMath.Sanitize(lineLateralMeters, 0f);
            // Cap at the widest Q1 usable width (18 m Ring Road asphalt
            // half 9 m minus the 1.6 m edge margin): a perception built
            // from the guardrail offset (9.5/11.5 m) must not plan
            // manoeuvres on the shoulder.
            UsableHalfWidthMeters = AiMath.Clamp(
                usableHalfWidthMeters, 0.5f, AiDecisionPolicy.MaxUsableHalfWidthMeters);
            RivalAheadGapMeters = SanitizeGap(rivalAheadGapMeters);
            RivalAheadLateralMeters = AiMath.Sanitize(rivalAheadLateralMeters, 0f);
            RivalAheadSpeedKph = Math.Max(0f, AiMath.Sanitize(rivalAheadSpeedKph, 0f));
            TrafficAheadGapMeters = SanitizeGap(trafficAheadGapMeters);
            TrafficAheadLateralMeters = AiMath.Sanitize(trafficAheadLateralMeters, 0f);
            TrafficAheadSpeedKph = Math.Max(0f, AiMath.Sanitize(trafficAheadSpeedKph, 0f));
            RivalBehindGapMeters = SanitizeGap(rivalBehindGapMeters);
            RivalBehindLateralMeters = AiMath.Sanitize(rivalBehindLateralMeters, 0f);
            LeftClearance01 = AiMath.Clamp01(leftClearance01);
            RightClearance01 = AiMath.Clamp01(rightClearance01);
            CornerSeverity01 = AiMath.Clamp01(cornerSeverity01);
        }

        private static float SanitizeGap(float gap) =>
            float.IsNaN(gap) || gap < 0f ? float.PositiveInfinity : gap;

        /// <summary>Empty-road perception cruising on the line.</summary>
        public static AiPerception ClearRoad(
            float ownSpeedKph, float ownLateralMeters, float lineLateralMeters,
            float usableHalfWidthMeters, float cornerSeverity01 = 0f) =>
            new AiPerception(ownSpeedKph, ownLateralMeters, lineLateralMeters,
                usableHalfWidthMeters,
                float.PositiveInfinity, 0f, 0f,
                float.PositiveInfinity, 0f, 0f,
                float.PositiveInfinity, 0f,
                1f, 1f, cornerSeverity01);
    }

    public readonly struct AiDecision
    {
        public AiManoeuvre Manoeuvre { get; }
        /// <summary>Lateral target in metres right of centreline.</summary>
        public float TargetLateralMeters { get; }
        /// <summary>Multiplier on throttle demand (1 = no restriction).</summary>
        public float ThrottleScale01 { get; }
        /// <summary>Additional brake demand 0..1 from this decision.</summary>
        public float Brake01 { get; }
        public bool NitroAllowed { get; }
        /// <summary>0..1 how committed the move is; the brain uses it to
        /// rate-limit lateral motion (a committed overtake moves faster).</summary>
        public float Commitment01 { get; }

        public AiDecision(
            AiManoeuvre manoeuvre, float targetLateralMeters,
            float throttleScale01, float brake01, bool nitroAllowed,
            float commitment01)
        {
            Manoeuvre = manoeuvre;
            TargetLateralMeters = AiMath.Sanitize(targetLateralMeters, 0f);
            ThrottleScale01 = AiMath.Clamp01(throttleScale01);
            Brake01 = AiMath.Clamp01(brake01);
            NitroAllowed = nitroAllowed;
            Commitment01 = AiMath.Clamp01(commitment01);
        }
    }

    /// <summary>
    /// Overtaking / blocking / traffic-avoidance decisions. Pure and
    /// stateless: hysteresis (not swerving back and forth, one defensive
    /// move) lives in AiDriverBrain, which rate-limits the lateral target
    /// and enforces a block cooldown.
    /// </summary>
    public static class AiDecisionPolicy
    {
        /// <summary>Lateral room a rival wants beside another car, metres.</summary>
        public const float PassClearanceMeters = 2.6f;
        /// <summary>Minimum side clearance to attempt a pass on that side.</summary>
        public const float MinPassClearance01 = 0.45f;
        /// <summary>Widest usable half width on any Q1 stage: Ring Road
        /// 9 m asphalt half minus RacingLineBuilder.EdgeMarginMeters.
        /// 14 m stages give 5.4 m; the 2.5 m shoulder and the guardrail
        /// face (9.5/11.5 m) are never manoeuvre targets.</summary>
        public const float MaxUsableHalfWidthMeters =
            RacingLineBuilder.Q1WideAsphaltHalfWidthMeters -
            RacingLineBuilder.EdgeMarginMeters;
        /// <summary>Largest lateral displacement a single defensive
        /// block may demand from the rival's current lateral. Covering
        /// the attacker is one car-width move, not a full-road swerve
        /// (the brain additionally caps block duration/cooldown).</summary>
        public const float MaxBlockDisplacementMeters = 3f;
        /// <summary>Attacker closer than this is already alongside:
        /// blocking then is contact, not defence.</summary>
        public const float MinBlockGapMeters = 3f;
        /// <summary>Nitro during an overtake needs this much clear gap
        /// to the car being passed (no nitro into a rear bumper).</summary>
        public const float MinOvertakeNitroGapMeters = 6f;
        /// <summary>Nitro (cruise/block/overtake) only below this corner
        /// severity; the brain adds energy/gap/traffic gates on top.</summary>
        public const float MaxNitroCornerSeverity01 = 0.2f;

        public static AiDecision Decide(
            AiPerception perception,
            AiPersonalityProfile personality,
            AiDifficultyProfile difficulty)
        {
            var usable = perception.UsableHalfWidthMeters;
            // No capturing local functions in Decide/ChoosePassSide:
            // they allocate a closure per call, and Decide runs per
            // rival per FixedUpdate (zero-alloc race loop, brief §14).

            // ---- 1. Traffic avoidance (safety first) --------------------
            // Reaction distance grows with closing speed and caution, so a
            // careful rival lifts early for a slow street car while an
            // aggressive one threads past later.
            var trafficClosingKph = perception.OwnSpeedKph - perception.TrafficAheadSpeedKph;
            var trafficReactMeters =
                10f + Math.Max(0f, trafficClosingKph) * 0.45f *
                AiMath.Lerp(0.8f, 1.35f, difficulty.TrafficCaution01);
            if (perception.TrafficAheadGapMeters < trafficReactMeters)
            {
                var side = ChoosePassSide(
                    perception, perception.TrafficAheadLateralMeters, personality);
                var urgency = AiMath.Clamp01(
                    1f - perception.TrafficAheadGapMeters / Math.Max(1f, trafficReactMeters));
                if (side == 0f)
                {
                    // Boxed in: hold our own lateral (never steer
                    // toward the traffic car's lateral), brake to
                    // traffic speed.
                    return new AiDecision(AiManoeuvre.AvoidTraffic,
                        ClampLateral(usable, perception.OwnLateralMeters),
                        throttleScale01: AiMath.Lerp(0.55f, 0.1f, urgency),
                        brake01: urgency > 0.55f ? (urgency - 0.55f) * 1.6f : 0f,
                        nitroAllowed: false, commitment01: 0.4f);
                }

                return new AiDecision(AiManoeuvre.AvoidTraffic,
                    ClampLateral(usable, perception.TrafficAheadLateralMeters + side * PassClearanceMeters),
                    throttleScale01: AiMath.Lerp(1f, 0.72f, urgency),
                    brake01: urgency > 0.8f ? 0.25f : 0f,
                    nitroAllowed: false,
                    commitment01: AiMath.Lerp(0.5f, 1f, urgency));
            }

            // ---- 2. Overtake or follow the rival ahead ------------------
            var closingKph = perception.OwnSpeedKph - perception.RivalAheadSpeedKph;
            var engageMeters = AiMath.Lerp(13f, 30f, personality.Aggression01) *
                               AiMath.Lerp(0.85f, 1.1f, difficulty.DecisionQuality01);
            var cornerBlocksPass =
                perception.CornerSeverity01 > AiMath.Lerp(0.45f, 0.75f, personality.Aggression01);
            if (perception.RivalAheadGapMeters < engageMeters && closingKph > -2f)
            {
                if (!cornerBlocksPass)
                {
                    var side = ChoosePassSide(
                        perception, perception.RivalAheadLateralMeters, personality);
                    if (side != 0f)
                    {
                        return new AiDecision(
                            side < 0f ? AiManoeuvre.OvertakeLeft : AiManoeuvre.OvertakeRight,
                            ClampLateral(usable, perception.RivalAheadLateralMeters + side * PassClearanceMeters),
                            throttleScale01: 1f, brake01: 0f,
                            nitroAllowed: perception.CornerSeverity01 < MaxNitroCornerSeverity01 &&
                                          perception.RivalAheadGapMeters > MinOvertakeNitroGapMeters,
                            commitment01: AiMath.Lerp(0.55f, 1f, personality.Aggression01));
                    }
                }

                // No clean pass (corner or both sides shut): follow at a
                // personality-sized gap, offset slightly to look for a gap.
                // Patient rivals sit back; aggressive ones fill the mirrors.
                var followGap = AiMath.Lerp(4.5f, 10f, personality.OvertakePatience01);
                var tooClose = perception.RivalAheadGapMeters < followGap;
                var peekSide = personality.PreferredSide;
                return new AiDecision(AiManoeuvre.Follow,
                    ClampLateral(usable, perception.RivalAheadLateralMeters + peekSide * 1.4f),
                    throttleScale01: tooClose ? 0.62f : 0.92f,
                    brake01: perception.RivalAheadGapMeters < followGap * 0.55f ? 0.35f : 0f,
                    nitroAllowed: false, commitment01: 0.35f);
            }

            // ---- 3. Block a rival closing from behind -------------------
            // Only on straights, only for personalities that defend, and
            // never by swerving across the whole road: the target is the
            // attacker's lateral, capped to a single covering move. The
            // brain adds duration/cooldown so this cannot become weaving.
            var blockEngageMeters = AiMath.Lerp(6f, 15f, personality.Blocking01);
            if (personality.Blocking01 >= 0.5f &&
                perception.RivalBehindGapMeters >= MinBlockGapMeters &&
                perception.RivalBehindGapMeters < blockEngageMeters &&
                perception.CornerSeverity01 < 0.45f &&
                perception.TrafficAheadGapMeters > 25f)
            {
                // One covering move, capped displacement from where we
                // are now -- never a swerve across the whole 14 m road.
                var cover = ClampLateral(usable, AiMath.Clamp(
                    perception.RivalBehindLateralMeters,
                    perception.OwnLateralMeters - MaxBlockDisplacementMeters,
                    perception.OwnLateralMeters + MaxBlockDisplacementMeters));
                // Already covering that line: nothing to do, just cruise.
                if (Math.Abs(cover - perception.OwnLateralMeters) > 0.8f)
                {
                    return new AiDecision(AiManoeuvre.Block, cover,
                        throttleScale01: 1f, brake01: 0f,
                        nitroAllowed: perception.CornerSeverity01 < MaxNitroCornerSeverity01,
                        commitment01: AiMath.Lerp(0.4f, 0.8f, personality.Blocking01));
                }
            }

            // ---- 4. Cruise the racing line -------------------------------
            return new AiDecision(AiManoeuvre.Cruise,
                ClampLateral(usable, perception.LineLateralMeters),
                throttleScale01: 1f, brake01: 0f,
                nitroAllowed: perception.CornerSeverity01 < MaxNitroCornerSeverity01,
                commitment01: 0.3f);
        }

        /// <summary>
        /// Picks a passing side around a car at obstacleLateral: preferred
        /// side first when it has clearance and road room, otherwise the
        /// other side, otherwise 0 (no pass). Road room is checked against
        /// the usable half width so a rival never plans a pass through a wall.
        /// </summary>
        private static float ChoosePassSide(
            AiPerception perception, float obstacleLateral,
            AiPersonalityProfile personality)
        {
            var preferred = personality.PreferredSide;
            if (SideWorks(perception, obstacleLateral, preferred)) return preferred;
            if (SideWorks(perception, obstacleLateral, -preferred)) return -preferred;
            return 0f;
        }

        private static bool SideWorks(
            AiPerception perception, float obstacleLateral, float side)
        {
            var clearance = side < 0f
                ? perception.LeftClearance01
                : perception.RightClearance01;
            if (clearance < MinPassClearance01) return false;
            var target = obstacleLateral + side * PassClearanceMeters;
            return Math.Abs(target) <= perception.UsableHalfWidthMeters + 0.01f;
        }

        private static float ClampLateral(float usable, float lateral) =>
            AiMath.Clamp(lateral, -usable, usable);
    }
}
