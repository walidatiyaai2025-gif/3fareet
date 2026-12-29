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
        /// + extra lateral, e.g. an overtake displacement).</summary>
        public AiVec2 AimPoint(int index, float extraLateralMeters)
        {
            var sample = SampleAt(index);
            return sample.Position + sample.Right * (OffsetAt(index) + extraLateralMeters);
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
        /// <summary>Sustained lateral acceleration budget in m/s^2.</summary>
        public const float LateralAccelMetersPerSecond2 = 11f;
        /// <summary>Braking deceleration assumed by the backward pass, m/s^2.</summary>
        public const float BrakingDecelMetersPerSecond2 = 7.5f;
        public const float MinTargetSpeedKph = 32f;
        public const float DefaultMaxTargetSpeedKph = 155f;

        // Offset gains: curvature of a 90-degree corner sampled every
        // ~20 m is roughly 0.04 /m, so an apex gain of 180 saturates the
        // usable width at a hairpin while gentle sweepers use part of it.
        private const float ApexGain = 180f;
        private const float EntryExitGain = 70f;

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
            var halfWidth = AiMath.Clamp(roadHalfWidthMeters, 3f, 14f);
            var usable = Math.Max(0.5f, halfWidth - EdgeMarginMeters);
            var usage = AiMath.Clamp01(lineUsage01);
            var bias = AiMath.Clamp(cornerSpeedBias, 0.7f, 1.3f);
            var maxSpeed = Math.Max(MinTargetSpeedKph + 1f,
                AiMath.Sanitize(maxTargetSpeedKph, DefaultMaxTargetSpeedKph));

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
                var previous = centerline[AiMath.WrapIndex(i - 1, count)];
                var current = centerline[i];
                var next = centerline[AiMath.WrapIndex(i + 1, count)];
                var incoming = (current - previous).Normalized;
                var outgoing = (next - current).Normalized;
                var tangent = (incoming + outgoing).Normalized;
                if (tangent.Length <= 0.0001f) tangent = outgoing;

                var dot = AiMath.Clamp(AiVec2.Dot(incoming, outgoing), -1f, 1f);
                var angle = (float)Math.Acos(dot); // radians, unsigned
                var sign = AiVec2.CrossY(incoming, outgoing) >= 0f ? 1f : -1f;
                var meanSegment = 0.5f * (segmentLengths[AiMath.WrapIndex(i - 1, count)] + segmentLengths[i]);
                var curvature = sign * angle / Math.Max(1f, meanSegment);
                var severity = AiMath.Clamp01(angle / 1.92f); // ~110 degrees

                samples[i] = new CenterlineSample(current, tangent, cumulative, curvature, severity);
                cumulative += segmentLengths[i];
            }

            // --- outside-inside-outside offsets --------------------------
            var offsets = new float[count];
            for (var i = 0; i < count; i++)
            {
                var apex = AverageCurvature(samples, i - 1, i + 1);
                var entry = AverageCurvature(samples, i + 3, i + 6); // corner ahead
                var exit = AverageCurvature(samples, i - 6, i - 3);  // corner behind
                var raw = apex * ApexGain - (entry + exit) * EntryExitGain;
                offsets[i] = AiMath.Clamp(raw, -usable, usable) * usage;
            }
            offsets = Smooth(offsets, passes: 2);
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

        private static float AverageCurvature(CenterlineSample[] samples, int from, int to)
        {
            var sum = 0f;
            var n = 0;
            for (var i = from; i <= to; i++)
            {
                sum += samples[AiMath.WrapIndex(i, samples.Length)].SignedCurvature;
                n++;
            }
            return n == 0 ? 0f : sum / n;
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
