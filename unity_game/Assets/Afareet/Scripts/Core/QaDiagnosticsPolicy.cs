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
        public const int MaxRetainedFrameSamples = 7200;
        public const float HitchFrameMs = 50f;
        public const float SevereHitchFrameMs = 100f;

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

            var sorted = new float[samples.Count];
            for (var i = 0; i < samples.Count; i++) sorted[i] = samples[i];
            Array.Sort(sorted);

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
            stats.P50FrameMs = Percentile(frameMsSamples, 50f);
            stats.P95FrameMs = Percentile(frameMsSamples, 95f);
            stats.P99FrameMs = Percentile(frameMsSamples, 99f);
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
