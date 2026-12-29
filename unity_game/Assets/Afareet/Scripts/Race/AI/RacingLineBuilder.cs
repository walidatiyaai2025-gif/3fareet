using System;
using System.Collections.Generic;

namespace Afareet.Race.AI
{
    /// <summary>One sampled point of a stage centreline with its frame.</summary>
    public readonly struct CenterlineSample
    {
        public AiVec2 Position { get; }
        /// <summary>Unit direction of travel.</summary>
        public AiVec2 Tangent { get; }
        /// <summary>Unit right direction (lateral offsets run along this).</summary>
        public AiVec2 Right { get; }
        /// <summary>Arc length from sample 0 in metres.</summary>
        public float CumulativeMeters { get; }
        /// <summary>Signed curvature in 1/m: positive = right turn,
        /// negative = left turn, 0 = straight.</summary>
        public float SignedCurvature { get; }
        /// <summary>0..1 corner severity, same scale as CornerSpeedPolicy
        /// (turn angle / 110 degrees, clamped).</summary>
        public float Severity01 { get; }

        public CenterlineSample(
            AiVec2 position, AiVec2 tangent, float cumulativeMeters,
            float signedCurvature, float severity01)
        {
            Position = position;
            Tangent = tangent;
            Right = tangent.Right;
            CumulativeMeters = cumulativeMeters;
            SignedCurvature = signedCurvature;
            Severity01 = AiMath.Clamp01(severity01);
        }
    }

    /// <summary>
    /// A baked racing line for one stage: per-sample lateral offset
    /// (outside-inside-outside) and target speed, derived purely from the
    /// centreline the stage builders already produce (TrackRuntime.Waypoints
    /// in race order, waypoint 0 at start/finish). Built once per race;
    /// per-frame lookups are O(1) by index.
    /// </summary>
    public sealed class RacingLineData
    {
        private readonly CenterlineSample[] samples;
        private readonly float[] lateralOffsets;
        private readonly float[] targetSpeedsKph;

        internal RacingLineData(
            CenterlineSample[] samples, float[] lateralOffsets,
            float[] targetSpeedsKph, float totalLengthMeters, float usableHalfWidthMeters)
        {
            this.samples = samples;
            this.lateralOffsets = lateralOffsets;
            this.targetSpeedsKph = targetSpeedsKph;
            TotalLengthMeters = totalLengthMeters;
            UsableHalfWidthMeters = usableHalfWidthMeters;
        }

        public int Count => samples.Length;
        public float TotalLengthMeters { get; }
        /// <summary>Road half width minus car/margin allowance: the largest
        /// |lateral offset| a rival should ever target.</summary>
        public float UsableHalfWidthMeters { get; }

        public CenterlineSample SampleAt(int index) =>
            samples[AiMath.WrapIndex(index, samples.Length)];

        /// <summary>Racing-line lateral offset at a sample (m, + = right).</summary>
        public float OffsetAt(int index) =>
            lateralOffsets[AiMath.WrapIndex(index, lateralOffsets.Length)];

        /// <summary>Corner target speed at a sample in km/h, already
        /// braking-distance aware (see RacingLineBuilder).</summary>
        public float TargetSpeedKphAt(int index) =>
            targetSpeedsKph[AiMath.WrapIndex(index, targetSpeedsKph.Length)];

        /// <summary>World XZ aim point: centreline + right * (line offset
        /// + extra lateral, e.g. an overtake displacement). The total is
        /// clamped to the usable half width: an overtake displacement can
        /// never aim a rival onto the Q1 shoulder or through the
        /// guardrail face (9.5 m on 14 m stages, 11.5 m on Ring Road).</summary>
        public AiVec2 AimPoint(int index, float extraLateralMeters)
        {
            var sample = SampleAt(index);
            var lateral = AiMath.Clamp(
                OffsetAt(index) + AiMath.Sanitize(extraLateralMeters, 0f),
                -UsableHalfWidthMeters, UsableHalfWidthMeters);
            return sample.Position + sample.Right * lateral;
        }

        /// <summary>Sample index nearest to an arc-length distance (wraps).</summary>
        public int IndexAtDistance(float distanceMeters)
        {
            if (TotalLengthMeters <= 0f) return 0;
            var wrapped = distanceMeters % TotalLengthMeters;
            if (wrapped < 0f) wrapped += TotalLengthMeters;
            int lo = 0, hi = samples.Length - 1;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (samples[mid].CumulativeMeters < wrapped) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }
    }

    /// <summary>
    /// Builds a racing line from any stage centreline. The line is the
    /// classic outside-inside-outside shape: offset is pushed AWAY from an
    /// approaching corner (entry), pulled TO the inside at the apex, and
    /// released back outside on exit, then smoothed so the car never
    /// zig-zags between samples. Target speeds come from curvature
    /// (v = sqrt(lateralAccel / |curvature|)) with a backward braking pass,
    /// so a rival lifts/brakes BEFORE a tight corner instead of arriving
    /// too fast — the behaviour RacingLineLookahead approximates with a
    /// fixed 3-waypoint window.
    /// </summary>
    public static class RacingLineBuilder
    {
        /// <summary>Car half width + safety margin kept from each road edge.</summary>
        public const float EdgeMarginMeters = 1.6f;
        // Same-physics planning budgets, shared with the legacy planner
        // (CornerSpeedPolicy) so no AI path assumes extra grip/braking.
        /// <summary>Sustained lateral acceleration budget in m/s^2.</summary>
        public const float LateralAccelMetersPerSecond2 =
            CornerSpeedPolicy.LateralAccelMetersPerSecond2;
        /// <summary>Braking deceleration assumed by the backward pass, m/s^2.</summary>
        public const float BrakingDecelMetersPerSecond2 =
            CornerSpeedPolicy.BrakingDecelMetersPerSecond2;
        public const float MinTargetSpeedKph = CornerSpeedPolicy.MinTargetSpeedKph;
        public const float DefaultMaxTargetSpeedKph = 155f;
        /// <summary>Hard cap on any caller-supplied max target speed.
        /// The player car tops out at 172.8 km/h (48 m/s) before nitro;
        /// a rival line must never plan past it.</summary>
        public const float MaxTargetSpeedCapKph = 165f;
        // Q1 common width standard (docs/qa/Q1_TRACK_SURFACE_AUDIT.md):
        // 14 m asphalt (18 m Ring Road), 2.5 m non-collidable shoulder,
        // guardrail inner face at 9.5 m (11.5 m Ring Road). The racing
        // line lives on asphalt only: usable = halfWidth - edge margin
        // (5.4 m / 7.4 m), so apex/entry/exit offsets keep the whole car
        // at least EdgeMarginMeters inside the asphalt edge and ~4 m
        // from the guardrail face. The shoulder is recovery room, never
        // a planned racing surface.
        public const float Q1AsphaltHalfWidthMeters = 7f;
        public const float Q1WideAsphaltHalfWidthMeters = 9f;
        public const float Q1ShoulderWidthMeters = 2.5f;
        public const float Q1GuardrailInnerFaceMeters =
            Q1AsphaltHalfWidthMeters + Q1ShoulderWidthMeters;
        /// <summary>Widest asphalt half width in the Q1 standard (18 m
        /// Ring Road; NFS brief §2 caps straights at 18 m). Clamping the
        /// input here means a caller passing the guardrail offset
        /// (9.5/11.5 m) by mistake still cannot plan a line on the
        /// shoulder.</summary>
        public const float MaxRoadHalfWidthMeters = Q1WideAsphaltHalfWidthMeters;
        /// <summary>Curvature ceiling (1/m): radius floor 8 m. Q1 relaxed
        /// the hero centreline to a 15 m minimum radius; this floor only
        /// stops a duplicated/degenerate waypoint spiking curvature and
        /// saturating offset+speed at one sample.</summary>
        public const float MaxCurvaturePerMeter = 0.125f;
        /// <summary>Max lateral offset change per metre travelled. At
        /// 25 m/s this is 5 m/s of lateral motion, already above the
        /// brain's 1.6-4.2 m/s lateral rate limit; without it, dense
        /// samples produced >3 m offset jumps between neighbours that
        /// no same-physics car could follow without cutting the corner
        /// or clipping the inside rail.</summary>
        public const float MaxLateralSlopeMetersPerMeter = 0.20f;

        // Offset gains: curvature of a 90-degree corner sampled every
        // ~20 m is roughly 0.04 /m, so an apex gain of 180 saturates the
        // usable width at a hairpin while gentle sweepers use part of it.
        private const float ApexGain = 180f;
        private const float EntryExitGain = 70f;
        // Distance-based curvature windows (metres along the centreline),
        // NOT sample counts: Q1 waypoint spacing varies from the 4 m
        // floor to sparse-straight gaps, and fixed +/-3..6-sample
        // windows made the same corner produce a different line (and
        // apex speed) at every spacing.
        private const float ApexWindowMeters = 18f;
        private const float EntryExitWindowNearMeters = 15f;
        private const float EntryExitWindowFarMeters = 65f;
        /// <summary>Corner-speed bias ceiling: stage bias (max 1.12 in
        /// StageAiProfile) plus personality braking bravery in the brain
        /// must stay inside the shared lateral-accel budget.</summary>
        private const float MaxCornerSpeedBias = 1.15f;

        public static RacingLineData Build(
            IReadOnlyList<AiVec2> centerline,
            float roadHalfWidthMeters,
            float lineUsage01,
            float cornerSpeedBias = 1f,
            float maxTargetSpeedKph = DefaultMaxTargetSpeedKph)
        {
            if (centerline == null) throw new ArgumentNullException(nameof(centerline));
            if (centerline.Count < 4)
                throw new ArgumentException("At least four centreline points are required.", nameof(centerline));
            for (var i = 0; i < centerline.Count; i++)
                if (!centerline[i].IsFinite)
                    throw new ArgumentException($"Centreline point {i} is not finite.", nameof(centerline));

            var count = centerline.Count;
            var halfWidth = AiMath.Clamp(roadHalfWidthMeters, 3f, MaxRoadHalfWidthMeters);
            var usable = Math.Max(0.5f, halfWidth - EdgeMarginMeters);
            var usage = AiMath.Clamp01(lineUsage01);
            var bias = AiMath.Clamp(cornerSpeedBias, 0.7f, MaxCornerSpeedBias);
            var maxSpeed = AiMath.Clamp(
                AiMath.Sanitize(maxTargetSpeedKph, DefaultMaxTargetSpeedKph),
                MinTargetSpeedKph + 1f, MaxTargetSpeedCapKph);

            // --- frames, arc length, curvature ---------------------------
            var samples = new CenterlineSample[count];
            var segmentLengths = new float[count];
            var totalLength = 0f;
            for (var i = 0; i < count; i++)
            {
                var next = centerline[AiMath.WrapIndex(i + 1, count)];
                segmentLengths[i] = Math.Max(0.01f, (next - centerline[i]).Length);
                totalLength += segmentLengths[i];
            }

            var cumulative = 0f;
            for (var i = 0; i < count; i++)
            {
                var current = centerline[i];
                // Direction anchors skip duplicated/near-duplicated
                // waypoints (< 0.5 m away): AiVec2.Normalized maps a
                // zero vector to north, which used to invent a heading
                // (and erase or fabricate a corner) at duplicate
                // samples. Sample count/order never changes, so the
                // 1:1 index contract with TrackRuntime.Waypoints holds.
                var previous = DistinctNeighbour(centerline, i, -1);
                var next = DistinctNeighbour(centerline, i, 1);
                var incoming = (current - previous).Normalized;
                var outgoing = (next - current).Normalized;
                var tangentSum = incoming + outgoing;
                // Near-180-degree hairpin: the sum vanishes and
                // Normalized would silently return north; keep the
                // outgoing direction instead.
                var tangent = tangentSum.Length <= 0.0001f
                    ? outgoing : tangentSum.Normalized;

                var dot = AiMath.Clamp(AiVec2.Dot(incoming, outgoing), -1f, 1f);
                var angle = (float)Math.Acos(dot); // radians, unsigned
                var sign = AiVec2.CrossY(incoming, outgoing) >= 0f ? 1f : -1f;
                var meanSegment = 0.5f * (segmentLengths[AiMath.WrapIndex(i - 1, count)] + segmentLengths[i]);
                var curvature = AiMath.Clamp(
                    sign * angle / Math.Max(1f, meanSegment),
                    -MaxCurvaturePerMeter, MaxCurvaturePerMeter);
                var severity = AiMath.Clamp01(angle / 1.92f); // ~110 degrees

                samples[i] = new CenterlineSample(current, tangent, cumulative, curvature, severity);
                cumulative += segmentLengths[i];
            }

            // --- outside-inside-outside offsets --------------------------
            var offsets = new float[count];
            for (var i = 0; i < count; i++)
            {
                var apex = AverageCurvatureNear(samples, segmentLengths, i, ApexWindowMeters);
                var entry = AverageCurvatureWindow(samples, segmentLengths, i, 1);  // corner ahead
                var exit = AverageCurvatureWindow(samples, segmentLengths, i, -1);  // corner behind
                var raw = apex * ApexGain - (entry + exit) * EntryExitGain;
                offsets[i] = AiMath.Clamp(raw, -usable, usable) * usage;
            }
            offsets = Smooth(offsets, passes: 2);
            LimitLateralSlope(offsets, segmentLengths);
            for (var i = 0; i < count; i++)
                offsets[i] = AiMath.Clamp(offsets[i], -usable, usable);

            // --- target speeds + braking pass ----------------------------
            var speeds = new float[count];
            for (var i = 0; i < count; i++)
            {
                // Centre-weighted curvature: the apex sample carries the
                // corner, neighbours are only partly slowed, so rivals
                // accelerate out of corners instead of crawling a full
                // sample past the apex.
                var curvature = Math.Abs(
                    (samples[AiMath.WrapIndex(i - 1, count)].SignedCurvature +
                     2f * samples[i].SignedCurvature +
                     samples[AiMath.WrapIndex(i + 1, count)].SignedCurvature) * 0.25f);
                float speedKph;
                if (curvature <= 0.0005f)
                {
                    speedKph = maxSpeed;
                }
                else
                {
                    var speedMs = (float)Math.Sqrt(
                        LateralAccelMetersPerSecond2 * bias / curvature);
                    speedKph = AiMath.Clamp(speedMs * 3.6f, MinTargetSpeedKph, maxSpeed);
                }
                speeds[i] = speedKph;
            }

            // Backward pass (twice around the loop): speed at i must allow
            // braking to the speed at i+1 over the segment between them.
            for (var pass = 0; pass < 2; pass++)
            {
                for (var step = count - 1; step >= 0; step--)
                {
                    var i = step;
                    var next = AiMath.WrapIndex(i + 1, count);
                    var nextMs = speeds[next] / 3.6f;
                    var allowedMs = (float)Math.Sqrt(
                        nextMs * nextMs +
                        2f * BrakingDecelMetersPerSecond2 * segmentLengths[i]);
                    var allowedKph = allowedMs * 3.6f;
                    if (speeds[i] > allowedKph) speeds[i] = allowedKph;
                }
            }

            return new RacingLineData(samples, offsets, speeds, totalLength, usable);
        }

        /// <summary>Convenience: build the line a given rival would drive on
        /// a given stage (personality line usage x stage apex usage).</summary>
        public static RacingLineData BuildFor(
            IReadOnlyList<AiVec2> centerline,
            StageAiProfile stage,
            AiPersonalityProfile personality)
        {
            return Build(centerline, stage.RoadHalfWidthMeters,
                personality.LineUsage01 * stage.ApexUsage01,
                stage.CornerSpeedBias);
        }

        /// <summary>Nearest centreline point at least 0.5 m from sample
        /// i in the given direction (wraps; falls back to the immediate
        /// neighbour if the whole loop is degenerate).</summary>
        private static AiVec2 DistinctNeighbour(
            IReadOnlyList<AiVec2> centerline, int i, int direction)
        {
            for (var step = 1; step < centerline.Count; step++)
            {
                var candidate = centerline[
                    AiMath.WrapIndex(i + direction * step, centerline.Count)];
                if ((candidate - centerline[i]).Length >= 0.5f) return candidate;
            }
            return centerline[AiMath.WrapIndex(i + direction, centerline.Count)];
        }

        /// <summary>Mean curvature within +/-windowMeters of sample i
        /// (apex term). Always includes sample i itself.</summary>
        private static float AverageCurvatureNear(
            CenterlineSample[] samples, float[] segmentLengths,
            int i, float windowMeters)
        {
            var sum = samples[i].SignedCurvature;
            var n = 1;
            for (var direction = -1; direction <= 1; direction += 2)
            {
                var distance = 0f;
                var index = i;
                for (var step = 0; step < samples.Length; step++)
                {
                    if (direction > 0)
                    {
                        distance += segmentLengths[index];
                        index = AiMath.WrapIndex(index + 1, samples.Length);
                    }
                    else
                    {
                        index = AiMath.WrapIndex(index - 1, samples.Length);
                        distance += segmentLengths[index];
                    }
                    if (distance > windowMeters) break;
                    sum += samples[index].SignedCurvature;
                    n++;
                }
            }
            return sum / n;
        }

        /// <summary>Mean curvature in the entry/exit window
        /// [EntryExitWindowNearMeters, EntryExitWindowFarMeters] metres
        /// in the given direction. Sparse centreline with no sample in
        /// the window falls back to the nearest sample that way, so the
        /// outside-inside-outside shape survives coarse sampling.</summary>
        private static float AverageCurvatureWindow(
            CenterlineSample[] samples, float[] segmentLengths,
            int i, int direction)
        {
            var sum = 0f;
            var n = 0;
            var distance = 0f;
            var index = i;
            for (var step = 0; step < samples.Length; step++)
            {
                if (direction > 0)
                {
                    distance += segmentLengths[index];
                    index = AiMath.WrapIndex(index + 1, samples.Length);
                }
                else
                {
                    index = AiMath.WrapIndex(index - 1, samples.Length);
                    distance += segmentLengths[index];
                }
                if (distance > EntryExitWindowFarMeters) break;
                if (distance < EntryExitWindowNearMeters) continue;
                sum += samples[index].SignedCurvature;
                n++;
            }
            if (n > 0) return sum / n;
            return samples[AiMath.WrapIndex(i + direction, samples.Length)]
                .SignedCurvature;
        }

        /// <summary>Forward/backward passes capping |offset change|
        /// between neighbours at MaxLateralSlopeMetersPerMeter times
        /// the segment length (see the constant for why).</summary>
        private static void LimitLateralSlope(float[] offsets, float[] segmentLengths)
        {
            var count = offsets.Length;
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < count; i++)
                {
                    var next = AiMath.WrapIndex(i + 1, count);
                    var limit = MaxLateralSlopeMetersPerMeter * segmentLengths[i];
                    offsets[next] = AiMath.Clamp(
                        offsets[next], offsets[i] - limit, offsets[i] + limit);
                }
                for (var i = count - 1; i >= 0; i--)
                {
                    var next = AiMath.WrapIndex(i + 1, count);
                    var limit = MaxLateralSlopeMetersPerMeter * segmentLengths[i];
                    offsets[i] = AiMath.Clamp(
                        offsets[i], offsets[next] - limit, offsets[next] + limit);
                }
            }
        }

        private static float[] Smooth(float[] values, int passes)
        {
            var current = values;
            for (var pass = 0; pass < passes; pass++)
            {
                var next = new float[current.Length];
                for (var i = 0; i < current.Length; i++)
                {
                    var a = current[AiMath.WrapIndex(i - 1, current.Length)];
                    var b = current[i];
                    var c = current[AiMath.WrapIndex(i + 1, current.Length)];
                    next[i] = (a + 2f * b + c) * 0.25f;
                }
                current = next;
            }
            return current;
        }
    }
}
