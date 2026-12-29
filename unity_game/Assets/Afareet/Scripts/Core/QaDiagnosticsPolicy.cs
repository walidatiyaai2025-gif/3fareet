using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Afareet.Core
{
    /// <summary>
    /// Pure QA/performance evidence policy (U3D-QA-001/002, UPER-001/003).
    /// No UnityEngine dependency: percentile math, tier budgets, marker
    /// formatting and exact-SHA validation are unit-testable in EditMode and
    /// mirrored by tools/android/qa_evidence_check.py. Budgets mirror
    /// tools/android/analyze_device_smoke.py TIER_BUDGETS; keep both in sync
    /// (the python contract test asserts the numbers match).
    /// </summary>
    public static class QaDiagnosticsPolicy
    {
        public const int RuntimeReportSchemaVersion = 1;
        public const string RuntimeReportEvidenceId = "UPER-006";
        public const string RuntimeReportFileName = "uper006-performance-baseline.json";
        public const string MarkersFileName = "afareet-qa-markers.jsonl";
        public const int MinimumReportSamples = 300;
        public const int WarmupFramesToSkip = 120;
        public const int MaxRetainedFrameSamples = 36000; // 10 min @ 60 FPS (§14 matrix)
        public const float HitchFrameMs = 50f;
        public const float SevereHitchFrameMs = 100f;
        /// <summary>NFS §14/§15: thermal/memory verdicts need a full
        /// 10-minute session; a 300-sample baseline can never claim it.</summary>
        public const int TenMinuteSessionSeconds = 600;

        public static readonly string[] RequiredMarkerEvents =
        {
            "session_start",
            "heartbeat",
            "perf_report_written",
            "session_summary",
        };

        /// <summary>Frame-time budget for a quality tier ("low"/"mid"/"high"/"ultra").</summary>
        public static bool TryGetTierBudget(string tier, out float p95BudgetMs, out float p99BudgetMs)
        {
            switch ((tier ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "low":
                    p95BudgetMs = 33.3f;
                    p99BudgetMs = 40f;
                    return true;
                case "mid":
                case "medium":
                    p95BudgetMs = 16.7f;
                    p99BudgetMs = 22f;
                    return true;
                case "high":
                    p95BudgetMs = 16.7f;
                    p99BudgetMs = 20f;
                    return true;
                case "ultra":
                    p95BudgetMs = 16.7f;
                    p99BudgetMs = 18f;
                    return true;
                default:
                    p95BudgetMs = 0f;
                    p99BudgetMs = 0f;
                    return false;
            }
        }

        public static float Percentile(IReadOnlyList<float> samples, float percentile)
        {
            if (samples == null || samples.Count == 0) return 0f;
            if (percentile <= 0f) percentile = 0f;
            if (percentile >= 100f) percentile = 100f;

            // Invalid samples (NaN/Inf/negative) are excluded, matching
            // Summarize: previously they sorted into the percentile ranks
            // while being excluded from Samples/avg, skewing p95/p99.
            var sorted = SortedValid(samples, out var valid);
            if (valid == 0) return 0f;
            if (valid < sorted.Length) Array.Resize(ref sorted, valid);

            // Nearest-rank: deterministic and matches the python mirror.
            var rank = (int)Math.Ceiling(percentile / 100.0 * sorted.Length);
            var index = Math.Min(sorted.Length - 1, Math.Max(0, rank - 1));
            return sorted[index];
        }

        public static FrameStats Summarize(IReadOnlyList<float> frameMsSamples)
        {
            var stats = new FrameStats();
            if (frameMsSamples == null || frameMsSamples.Count == 0) return stats;

            double total = 0;
            var worst = 0f;
            var hitches = 0;
            var severe = 0;
            for (var i = 0; i < frameMsSamples.Count; i++)
            {
                var value = frameMsSamples[i];
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f) continue;
                total += value;
                if (value > worst) worst = value;
                if (value > HitchFrameMs) hitches++;
                if (value > SevereHitchFrameMs) severe++;
                stats.Samples++;
            }

            if (stats.Samples == 0) return stats;
            stats.AvgFrameMs = (float)(total / stats.Samples);
            stats.AvgFps = stats.AvgFrameMs > 0f ? 1000f / stats.AvgFrameMs : 0f;
            // One sorted copy for all three percentiles (was three
            // allocations + three sorts per heartbeat/report).
            var sorted = SortedValid(frameMsSamples, out var valid);
            stats.P50FrameMs = NearestRank(sorted, valid, 50f);
            stats.P95FrameMs = NearestRank(sorted, valid, 95f);
            stats.P99FrameMs = NearestRank(sorted, valid, 99f);
            stats.WorstFrameMs = worst;
            stats.HitchCount = hitches;
            stats.SevereHitchCount = severe;
            return stats;
        }

        /// <summary>
        /// Budget verdict for a tier. Returns "within_budget",
        /// "over_budget", or "unknown_tier". Never a verification claim:
        /// device acceptance stays with the physical-device pass.
        /// </summary>
        public static string BudgetVerdict(string tier, FrameStats stats)
        {
            if (!TryGetTierBudget(tier, out var p95Budget, out var p99Budget)) return "unknown_tier";
            if (stats == null || stats.Samples < MinimumReportSamples) return "insufficient_samples";
            return stats.P95FrameMs <= p95Budget && stats.P99FrameMs <= p99Budget
                ? "within_budget"
                : "over_budget";
        }

        private static bool IsValidSample(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;

        private static float[] SortedValid(IReadOnlyList<float> samples, out int valid)
        {
            var sorted = new float[samples.Count];
            valid = 0;
            for (var i = 0; i < samples.Count; i++)
                if (IsValidSample(samples[i])) sorted[valid++] = samples[i];
            Array.Sort(sorted, 0, valid);
            return sorted;
        }

        private static float NearestRank(float[] sorted, int count, float percentile)
        {
            if (count == 0) return 0f;
            percentile = Math.Max(0f, Math.Min(100f, percentile));
            var rank = (int)Math.Ceiling(percentile / 100.0 * count);
            return sorted[Math.Min(count - 1, Math.Max(0, rank - 1))];
        }

        /// <summary>Steady-state PSS ceiling per tier (MiB), mirroring
        /// analyze_device_smoke.py TIER_BUDGETS steadyPssMiB.</summary>
        public static bool TryGetTierMemoryCeilingMiB(string tier, out float ceilingMiB)
        {
            switch ((tier ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "low": ceilingMiB = 650f; return true;
                case "mid":
                case "medium": ceilingMiB = 900f; return true;
                case "high": ceilingMiB = 1100f; return true;
                case "ultra": ceilingMiB = 1300f; return true;
                default: ceilingMiB = 0f; return false;
            }
        }

        public static string MemoryVerdict(string tier, float steadyPssMiB)
        {
            if (!TryGetTierMemoryCeilingMiB(tier, out var ceiling)) return "unknown_tier";
            if (float.IsNaN(steadyPssMiB) || float.IsInfinity(steadyPssMiB) || steadyPssMiB <= 0f)
                return "insufficient_samples";
            return steadyPssMiB <= ceiling ? "within_budget" : "over_budget";
        }

        /// <summary>True only when the capture actually spans the §14
        /// 10-minute matrix window with enough retained samples.</summary>
        public static bool IsTenMinuteMatrixComplete(double elapsedSeconds, int retainedSamples) =>
            !double.IsNaN(elapsedSeconds) && !double.IsInfinity(elapsedSeconds) &&
            elapsedSeconds >= TenMinuteSessionSeconds &&
            retainedSamples >= MinimumReportSamples;

        public static bool IsExactGitSha(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 40) return false;
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                var hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        public static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new StringBuilder(value.Length + 8);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else builder.Append(c);
                        break;
                }
            }
            return builder.ToString();
        }

        public static string FormatNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "0";
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>One JSONL marker line; field order is stable for diffing.</summary>
        public static string FormatMarker(
            string eventName,
            double elapsedSeconds,
            string utcIso,
            IReadOnlyList<KeyValuePair<string, string>> fields)
        {
            var builder = new StringBuilder(192);
            builder.Append("{\"schema\":1,\"event\":\"").Append(EscapeJson(eventName)).Append('"');
            builder.Append(",\"t\":").Append(FormatNumber(elapsedSeconds));
            builder.Append(",\"utc\":\"").Append(EscapeJson(utcIso)).Append('"');
            if (fields != null)
            {
                foreach (var field in fields)
                {
                    builder.Append(",\"").Append(EscapeJson(field.Key)).Append("\":\"")
                        .Append(EscapeJson(field.Value)).Append('"');
                }
            }
            builder.Append('}');
            return builder.ToString();
        }

        public sealed class FrameStats
        {
            public int Samples;
            public float AvgFps;
            public float AvgFrameMs;
            public float P50FrameMs;
            public float P95FrameMs;
            public float P99FrameMs;
            public float WorstFrameMs;
            public int HitchCount;
            public int SevereHitchCount;
        }
    }
}
