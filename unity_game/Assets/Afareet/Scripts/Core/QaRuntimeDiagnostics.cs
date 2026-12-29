using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace Afareet.Core
{
    /// <summary>
    /// Self-installing QA evidence recorder (U3D-QA-001/002, UPER-001/003).
    ///
    /// Why this exists: tools/android/collect_uper006_performance.py pulls
    /// files/uper006-performance-baseline.json from the device, but no runtime
    /// code ever wrote that file, and PerformanceBaselineCapture only logged
    /// a 300-frame average (startup frames included, no p95/p99/worst).
    /// This pass closes that gap additively, without touching gameplay,
    /// visuals, bootstrap, ProjectSettings or Packages:
    ///
    /// - JSONL markers (session_start / heartbeat / exception /
    ///   perf_report_written / screenshot / session_summary) in
    ///   Application.persistentDataPath/afareet-qa-markers.jsonl, mirrored as
    ///   AFAREET_QA_* log lines for logcat scraping.
    /// - The exact UPER-006 runtime report the collector validates, written
    ///   after warmup and refreshed periodically so evidence survives a kill.
    /// - Exception/error capture (counted, capped) so a device pass cannot
    ///   silently pass with a broken session.
    /// - Bounded timed screenshots for the visual gate.
    ///
    /// Active in editor/development builds, or when PlayerPrefs
    /// "afareet.qa_diagnostics" == 1. All IO is best-effort: diagnostics must
    /// never crash or hitch the game (heartbeats are throttled, buffers are
    /// capped, writes happen at most every few seconds).
    /// </summary>
    public sealed class QaRuntimeDiagnostics : MonoBehaviour
    {
        public const string OptInPlayerPrefsKey = "afareet.qa_diagnostics";

        private const float HeartbeatIntervalSeconds = 5f;
        private const float ReportRefreshIntervalSeconds = 10f;
        private const int MaxExceptionMarkers = 50;
        private static readonly float[] ScreenshotAtSeconds = { 10f, 30f, 60f };

        // Ring buffer: O(1) per frame (List.RemoveAt(0) shifted 7200
        // floats every frame once full). Order is irrelevant to
        // Summarize; unwritten slots are 0 and filtered as invalid.
        private readonly float[] frameMs = new float[QaDiagnosticsPolicy.MaxRetainedFrameSamples];
        private int frameMsCount;
        private int frameMsHead;
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private double cpuMsTotal;
        private double gpuMsTotal;
        private int validTimingSamples;
        private long peakReservedBytes;
        private int framesSeen;
        private int errorCount;
        private int exceptionCount;
        private int exceptionMarkersWritten;
        private float startedAt;
        private float nextHeartbeatAt;
        private float nextReportAt;
        private int nextScreenshotIndex;
        private bool reportWritten;
        private string markersPath;
        private string reportPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var optedIn = false;
            try { optedIn = PlayerPrefs.GetInt(OptInPlayerPrefsKey, 0) == 1; }
            catch { /* diagnostics never block boot */ }

            if (!Debug.isDebugBuild && !Application.isEditor && !optedIn) return;
            if (FindFirstObjectByType<QaRuntimeDiagnostics>() != null) return;

            var host = new GameObject("AFAREET QA DIAGNOSTICS");
            DontDestroyOnLoad(host);
            host.AddComponent<QaRuntimeDiagnostics>();
        }

        private void Awake()
        {
            startedAt = Time.realtimeSinceStartup;
            nextHeartbeatAt = startedAt + HeartbeatIntervalSeconds;
            nextReportAt = startedAt + ReportRefreshIntervalSeconds;
            try
            {
                markersPath = Path.Combine(Application.persistentDataPath, QaDiagnosticsPolicy.MarkersFileName);
                reportPath = Path.Combine(Application.persistentDataPath, QaDiagnosticsPolicy.RuntimeReportFileName);
                File.WriteAllText(markersPath, string.Empty);
            }
            catch { markersPath = null; reportPath = null; }

            Application.logMessageReceived += OnLogMessage;
            WriteMarker("session_start", new[]
            {
                Field("deviceModel", SystemInfo.deviceModel),
                Field("graphicsDeviceName", SystemInfo.graphicsDeviceName),
                Field("operatingSystem", SystemInfo.operatingSystem),
                Field("unityVersion", Application.unityVersion),
                Field("appVersion", Application.version),
                Field("platform", Application.platform.ToString()),
                Field("qualityLevel", QualityLevelName()),
                Field("screen", Screen.width + "x" + Screen.height),
                Field("scene", SceneManager.GetActiveScene().name),
                Field("verified", "false"),
            });
            Debug.Log("AFAREET_QA_DIAGNOSTICS_ACTIVE markers=" + QaDiagnosticsPolicy.MarkersFileName +
                      " report=" + QaDiagnosticsPolicy.RuntimeReportFileName + " verified=false");
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLogMessage;
        }

        private void Update()
        {
            framesSeen++;
            if (framesSeen > QaDiagnosticsPolicy.WarmupFramesToSkip)
            {
                var ms = Time.unscaledDeltaTime * 1000f;
                if (ms > 0f && ms < 1000f)
                {
                    frameMs[frameMsHead] = ms;
                    frameMsHead = (frameMsHead + 1) % frameMs.Length;
                    if (frameMsCount < frameMs.Length) frameMsCount++;
                }

                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 &&
                    timing[0].cpuFrameTime > 0)
                {
                    cpuMsTotal += timing[0].cpuFrameTime;
                    gpuMsTotal += timing[0].gpuFrameTime;
                    validTimingSamples++;
                }

                peakReservedBytes = Math.Max(peakReservedBytes, Profiler.GetTotalReservedMemoryLong());
            }

            var now = Time.realtimeSinceStartup;
            if (now >= nextHeartbeatAt)
            {
                nextHeartbeatAt = now + HeartbeatIntervalSeconds;
                WriteHeartbeat();
            }

            if (now >= nextReportAt)
            {
                nextReportAt = now + ReportRefreshIntervalSeconds;
                if (frameMsCount >= QaDiagnosticsPolicy.MinimumReportSamples)
                    WriteRuntimeReport();
            }

            if (nextScreenshotIndex < ScreenshotAtSeconds.Length &&
                now - startedAt >= ScreenshotAtSeconds[nextScreenshotIndex])
            {
                CaptureScreenshot(ScreenshotAtSeconds[nextScreenshotIndex]);
                nextScreenshotIndex++;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            if (frameMsCount >= QaDiagnosticsPolicy.MinimumReportSamples) WriteRuntimeReport();
            WriteSummary("pause");
        }

        private void OnApplicationQuit()
        {
            if (frameMsCount >= QaDiagnosticsPolicy.MinimumReportSamples) WriteRuntimeReport();
            WriteSummary("quit");
        }

        private void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) exceptionCount++;
            else if (type == LogType.Error || type == LogType.Assert) errorCount++;
            else return;

            if (exceptionMarkersWritten >= MaxExceptionMarkers) return;
            exceptionMarkersWritten++;
            WriteMarker("exception", new[]
            {
                Field("logType", type.ToString()),
                Field("message", Truncate(condition, 300)),
                Field("scene", SceneManager.GetActiveScene().name),
            });
        }

        private void WriteHeartbeat()
        {
            var stats = QaDiagnosticsPolicy.Summarize(frameMs);
            var camera = Camera.main;
            var player = GameObject.FindGameObjectWithTag("Player");
            WriteMarker("heartbeat", new[]
            {
                Field("scene", SceneManager.GetActiveScene().name),
                Field("samples", stats.Samples.ToString(CultureInfo.InvariantCulture)),
                Field("avgFps", QaDiagnosticsPolicy.FormatNumber(stats.AvgFps)),
                Field("p95FrameMs", QaDiagnosticsPolicy.FormatNumber(stats.P95FrameMs)),
                Field("worstFrameMs", QaDiagnosticsPolicy.FormatNumber(stats.WorstFrameMs)),
                Field("hitchCount", stats.HitchCount.ToString(CultureInfo.InvariantCulture)),
                Field("errorCount", errorCount.ToString(CultureInfo.InvariantCulture)),
                Field("exceptionCount", exceptionCount.ToString(CultureInfo.InvariantCulture)),
                Field("cameraPos", camera != null ? FormatVector(camera.transform.position) : "none"),
                Field("playerPos", player != null ? FormatVector(player.transform.position) : "none"),
                Field("qualityLevel", QualityLevelName()),
            });
        }

        private void WriteSummary(string reason)
        {
            var stats = QaDiagnosticsPolicy.Summarize(frameMs);
            WriteMarker("session_summary", new[]
            {
                Field("reason", reason),
                Field("samples", stats.Samples.ToString(CultureInfo.InvariantCulture)),
                Field("avgFps", QaDiagnosticsPolicy.FormatNumber(stats.AvgFps)),
                Field("p95FrameMs", QaDiagnosticsPolicy.FormatNumber(stats.P95FrameMs)),
                Field("p99FrameMs", QaDiagnosticsPolicy.FormatNumber(stats.P99FrameMs)),
                Field("worstFrameMs", QaDiagnosticsPolicy.FormatNumber(stats.WorstFrameMs)),
                Field("errorCount", errorCount.ToString(CultureInfo.InvariantCulture)),
                Field("exceptionCount", exceptionCount.ToString(CultureInfo.InvariantCulture)),
                Field("reportWritten", reportWritten ? "true" : "false"),
                Field("verified", "false"),
            });
        }

        /// <summary>
        /// Writes the exact schema collect_uper006_performance.py validates
        /// (validate_runtime_report). Field names are contract-tested against
        /// the collector by tools/android/tests/test_qa_evidence_check.py.
        /// </summary>
        private void WriteRuntimeReport()
        {
            if (reportPath == null) return;
            var stats = QaDiagnosticsPolicy.Summarize(frameMs);
            var avgCpu = validTimingSamples > 0 ? cpuMsTotal / validTimingSamples : 0;
            var avgGpu = validTimingSamples > 0 ? gpuMsTotal / validTimingSamples : 0;
            var json = new StringBuilder(512);
            json.Append('{');
            AppendNumber(json, "schemaVersion", QaDiagnosticsPolicy.RuntimeReportSchemaVersion, true);
            AppendText(json, "evidenceId", QaDiagnosticsPolicy.RuntimeReportEvidenceId);
            AppendNumber(json, "samples", stats.Samples);
            AppendNumber(json, "validFrameTimingSamples", Math.Min(validTimingSamples, stats.Samples));
            AppendNumber(json, "avgFps", stats.AvgFps);
            AppendNumber(json, "avgFrameMs", stats.AvgFrameMs);
            AppendNumber(json, "p95FrameMs", stats.P95FrameMs);
            AppendNumber(json, "worstFrameMs", stats.WorstFrameMs);
            AppendNumber(json, "avgCpuMs", avgCpu);
            AppendNumber(json, "avgGpuMs", avgGpu);
            AppendNumber(json, "peakReservedMb", peakReservedBytes / (1024.0 * 1024.0));
            AppendText(json, "capturedUtc", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            AppendText(json, "deviceModel", SystemInfo.deviceModel);
            AppendText(json, "graphicsDeviceName", SystemInfo.graphicsDeviceName);
            AppendText(json, "operatingSystem", SystemInfo.operatingSystem);
            AppendText(json, "processorType", SystemInfo.processorType);
            AppendText(json, "platform", Application.platform.ToString());
            AppendText(json, "unityVersion", Application.unityVersion);
            AppendText(json, "appVersion", Application.version);
            AppendText(json, "qualityLevel", QualityLevelName());
            AppendNumber(json, "graphicsMemoryMb", SystemInfo.graphicsMemorySize);
            AppendNumber(json, "systemMemoryMb", SystemInfo.systemMemorySize);
            AppendNumber(json, "processorCount", SystemInfo.processorCount);
            AppendNumber(json, "screenWidth", Screen.width);
            AppendNumber(json, "screenHeight", Screen.height);
            json.Append('}');

            try
            {
                File.WriteAllText(reportPath, json.ToString());
                if (!reportWritten)
                {
                    reportWritten = true;
                    WriteMarker("perf_report_written", new[]
                    {
                        Field("samples", stats.Samples.ToString(CultureInfo.InvariantCulture)),
                        Field("avgFps", QaDiagnosticsPolicy.FormatNumber(stats.AvgFps)),
                        Field("p95FrameMs", QaDiagnosticsPolicy.FormatNumber(stats.P95FrameMs)),
                    });
                    Debug.Log("AFAREET_QA_PERF_REPORT_WRITTEN samples=" + stats.Samples +
                              " avgFps=" + QaDiagnosticsPolicy.FormatNumber(stats.AvgFps) +
                              " p95FrameMs=" + QaDiagnosticsPolicy.FormatNumber(stats.P95FrameMs) +
                              " verified=false");
                }
            }
            catch { /* evidence IO must never crash the session */ }
        }

        private void CaptureScreenshot(float atSeconds)
        {
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "qa-screenshots");
                Directory.CreateDirectory(directory);
                var fileName = "qa-" + ((int)atSeconds).ToString("000", CultureInfo.InvariantCulture) + "s.png";
                ScreenCapture.CaptureScreenshot(Path.Combine(directory, fileName));
                WriteMarker("screenshot", new[] { Field("file", "qa-screenshots/" + fileName) });
            }
            catch { /* best effort */ }
        }

        private void WriteMarker(string eventName, KeyValuePair<string, string>[] fields)
        {
            var line = QaDiagnosticsPolicy.FormatMarker(
                eventName,
                Time.realtimeSinceStartup - startedAt,
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                fields);
            Debug.Log("AFAREET_QA_MARKER " + line);
            if (markersPath == null) return;
            try { File.AppendAllText(markersPath, line + "\n"); }
            catch { /* best effort */ }
        }

        private static KeyValuePair<string, string> Field(string key, string value)
            => new KeyValuePair<string, string>(key, value ?? string.Empty);

        private static string FormatVector(Vector3 value)
            => QaDiagnosticsPolicy.FormatNumber(value.x) + "," +
               QaDiagnosticsPolicy.FormatNumber(value.y) + "," +
               QaDiagnosticsPolicy.FormatNumber(value.z);

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var singleLine = value.Replace('\n', ' ').Replace('\r', ' ');
            return singleLine.Length <= maxLength ? singleLine : singleLine.Substring(0, maxLength);
        }

        private static string QualityLevelName()
        {
            try
            {
                var names = QualitySettings.names;
                var index = QualitySettings.GetQualityLevel();
                return names != null && index >= 0 && index < names.Length ? names[index] : "unknown";
            }
            catch { return "unknown"; }
        }

        private static void AppendText(StringBuilder json, string key, string value)
        {
            json.Append(",\"").Append(key).Append("\":\"")
                .Append(QaDiagnosticsPolicy.EscapeJson(value ?? string.Empty)).Append('"');
        }

        private static void AppendNumber(StringBuilder json, string key, double value, bool first = false)
        {
            if (!first) json.Append(',');
            json.Append('"').Append(key).Append("\":").Append(QaDiagnosticsPolicy.FormatNumber(value));
        }
    }
}
