using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>One breadcrumb: a coarse, non-personal event marker
    /// (screen shown, race started/finished, save recovered...).</summary>
    public readonly struct CrashBreadcrumb
    {
        public string Category { get; }
        public string Message { get; }
        /// <summary>Seconds since app start (Time.realtimeSinceStartup
        /// at capture, or a caller-supplied clock in tests).</summary>
        public float AtSeconds { get; }

        public CrashBreadcrumb(string category, string message,
            float atSeconds)
        {
            Category = category ?? string.Empty;
            Message = message ?? string.Empty;
            AtSeconds = atSeconds;
        }
    }

    /// <summary>Fixed-size FIFO ring; oldest entries drop first.
    /// Pure and EditMode-tested.</summary>
    public sealed class CrashRingBuffer<T>
    {
        private readonly T[] items;
        private int head;   // next write slot
        private int count;

        public CrashRingBuffer(int capacity)
        {
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            items = new T[capacity];
        }

        public int Capacity => items.Length;
        public int Count => count;

        public void Add(T item)
        {
            items[head] = item;
            head = (head + 1) % items.Length;
            if (count < items.Length)
                count++;
        }

        /// <summary>Snapshot oldest-first.</summary>
        public List<T> Snapshot()
        {
            var result = new List<T>(count);
            var start = (head - count + items.Length) % items.Length;
            for (var i = 0; i < count; i++)
                result.Add(items[(start + i) % items.Length]);
            return result;
        }

        public void Clear()
        {
            Array.Clear(items, 0, items.Length);
            head = 0;
            count = 0;
        }
    }

    /// <summary>
    /// Local crash/error capture with opt-in sharing.
    ///
    /// What it does:
    /// - Hooks Application.logMessageReceivedThreaded and keeps a ring of
    ///   the last <see cref="MaxLogLines"/> log lines plus a ring of the
    ///   last <see cref="MaxBreadcrumbs"/> breadcrumbs.
    /// - On an exception/assert (and on demand via
    ///   <see cref="CaptureReport"/>), writes one JSON report file under
    ///   persistentDataPath/crash_reports/. At most
    ///   <see cref="MaxStoredReports"/> files are kept.
    /// - Reports contain ONLY: app/Unity version, platform, device model,
    ///   OS, graphics device, timestamps, breadcrumbs, and the log tail.
    ///   No player name, no save contents, no PlayerPrefs values, no
    ///   identifiers.
    ///
    /// What it deliberately does NOT do:
    /// - No network upload exists in this build. Sharing is gated behind
    ///   an explicit player opt-in (<see cref="SharingOptedIn"/>, default
    ///   OFF) and a future uploader must check <see cref="CanShare"/>
    ///   before sending anything, then call <see cref="MarkShared"/>.
    ///   Until an endpoint + privacy text ship, reports stay on device
    ///   where QA can pull them over adb.
    /// Capture itself must never crash the game: every entry point is
    /// exception-guarded.
    /// </summary>
    public static class CrashReporter
    {
        public const string SharingOptInKey = "afareet.crash_sharing";
        public const int MaxBreadcrumbs = 50;
        public const int MaxLogLines = 200;
        public const int MaxStoredReports = 10;
        public const string ReportFolderName = "crash_reports";

        private static readonly CrashRingBuffer<CrashBreadcrumb> Breadcrumbs =
            new CrashRingBuffer<CrashBreadcrumb>(MaxBreadcrumbs);
        private static readonly CrashRingBuffer<string> LogTail =
            new CrashRingBuffer<string>(MaxLogLines);
        private static bool installed;
        private static bool capturing; // reentrancy guard for our own logs

        /// <summary>Explicit player consent to share reports. Default OFF;
        /// only a settings toggle the player taps may turn this on.</summary>
        public static bool SharingOptedIn
        {
            get
            {
                try { return PlayerPrefs.GetInt(SharingOptInKey, 0) == 1; }
                catch { return false; }
            }
            set
            {
                try
                {
                    PlayerPrefs.SetInt(SharingOptInKey, value ? 1 : 0);
                    PlayerPrefs.Save();
                }
                catch { /* consent storage must never block the game */ }
            }
        }

        /// <summary>Gate every future uploader must pass. There is no
        /// uploader yet, so today this only documents the contract.</summary>
        public static bool CanShare => SharingOptedIn;

        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (installed)
                return;
            installed = true;
            try
            {
                Application.logMessageReceivedThreaded += OnLogMessage;
                AddBreadcrumb("app", "boot");
            }
            catch { /* capture is best-effort */ }
        }

        public static void AddBreadcrumb(string category, string message)
        {
            try
            {
                Breadcrumbs.Add(new CrashBreadcrumb(category, message,
                    Time.realtimeSinceStartup));
            }
            catch { /* never throw into gameplay */ }
        }

        public static List<CrashBreadcrumb> BreadcrumbSnapshot() =>
            Breadcrumbs.Snapshot();

        public static List<string> LogTailSnapshot() => LogTail.Snapshot();

        private static void OnLogMessage(string condition, string stackTrace,
            LogType type)
        {
            try
            {
                LogTail.Add($"[{type}] {condition}");
                if ((type == LogType.Exception || type == LogType.Assert) &&
                    !capturing)
                {
                    CaptureReport(type.ToString(), condition, stackTrace);
                }
            }
            catch { /* the logger must not recurse into itself */ }
        }

        /// <summary>
        /// Builds the report JSON (pure given its inputs, EditMode-tested).
        /// Field set is an allow-list; adding a field is a privacy change
        /// and must update the store data-safety notes in the same commit.
        /// </summary>
        public static string BuildReportJson(string kind, string condition,
            string stackTrace, string appVersion, string unityVersion,
            string platform, string deviceModel, string operatingSystem,
            string graphicsDevice, string capturedUtcIso,
            IReadOnlyList<CrashBreadcrumb> breadcrumbs,
            IReadOnlyList<string> logTail)
        {
            var b = new StringBuilder(2048);
            b.Append("{\"schema\":1");
            Field(b, "kind", kind);
            Field(b, "condition", condition);
            Field(b, "stackTrace", stackTrace);
            Field(b, "appVersion", appVersion);
            Field(b, "unityVersion", unityVersion);
            Field(b, "platform", platform);
            Field(b, "deviceModel", deviceModel);
            Field(b, "operatingSystem", operatingSystem);
            Field(b, "graphicsDevice", graphicsDevice);
            Field(b, "capturedUtc", capturedUtcIso);
            b.Append(",\"breadcrumbs\":[");
            if (breadcrumbs != null)
            {
                for (var i = 0; i < breadcrumbs.Count; i++)
                {
                    if (i > 0) b.Append(',');
                    b.Append('{');
                    b.Append("\"at\":").Append(breadcrumbs[i].AtSeconds
                        .ToString("F1",
                            System.Globalization.CultureInfo.InvariantCulture));
                    Field(b, "category", breadcrumbs[i].Category);
                    Field(b, "message", breadcrumbs[i].Message);
                    b.Append('}');
                }
            }
            b.Append("],\"logTail\":[");
            if (logTail != null)
            {
                for (var i = 0; i < logTail.Count; i++)
                {
                    if (i > 0) b.Append(',');
                    AppendJsonString(b, logTail[i]);
                }
            }
            b.Append("]}");
            return b.ToString();
        }

        /// <summary>Writes a report file locally; returns its path or
        /// null. Never uploads, regardless of opt-in.</summary>
        public static string CaptureReport(string kind, string condition,
            string stackTrace)
        {
            if (capturing)
                return null;
            capturing = true;
            try
            {
                var json = BuildReportJson(kind, condition, stackTrace,
                    Application.version, Application.unityVersion,
                    Application.platform.ToString(), SystemInfo.deviceModel,
                    SystemInfo.operatingSystem, SystemInfo.graphicsDeviceName,
                    DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    Breadcrumbs.Snapshot(), LogTail.Snapshot());
                var folder = ReportFolder();
                Directory.CreateDirectory(folder);
                var name = "crash_" +
                    DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + ".json";
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, json);
                PruneOldReports(folder);
                return path;
            }
            catch
            {
                return null;
            }
            finally
            {
                capturing = false;
            }
        }

        public static string ReportFolder() =>
            Path.Combine(Application.persistentDataPath, ReportFolderName);

        /// <summary>Stored report paths, oldest first. Empty when none.</summary>
        public static string[] PendingReports()
        {
            try
            {
                var folder = ReportFolder();
                if (!Directory.Exists(folder))
                    return Array.Empty<string>();
                var files = Directory.GetFiles(folder, "crash_*.json");
                Array.Sort(files, StringComparer.Ordinal);
                return files;
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>Deletes a report after a consented share (or when the
        /// player declines). No-op for paths outside the report folder.</summary>
        public static void MarkShared(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path))
                    return;
                var folder = Path.GetFullPath(ReportFolder());
                var full = Path.GetFullPath(path);
                if (full.StartsWith(folder, StringComparison.Ordinal) &&
                    File.Exists(full))
                    File.Delete(full);
            }
            catch { /* best-effort cleanup */ }
        }

        private static void PruneOldReports(string folder)
        {
            var files = Directory.GetFiles(folder, "crash_*.json");
            if (files.Length <= MaxStoredReports)
                return;
            Array.Sort(files, StringComparer.Ordinal);
            for (var i = 0; i < files.Length - MaxStoredReports; i++)
            {
                try { File.Delete(files[i]); }
                catch { /* keep pruning the rest */ }
            }
        }

        private static void Field(StringBuilder b, string name, string value)
        {
            b.Append(",\"").Append(name).Append("\":");
            AppendJsonString(b, value ?? string.Empty);
        }

        private static void AppendJsonString(StringBuilder b, string value)
        {
            b.Append('"');
            foreach (var c in value ?? string.Empty)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            b.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }
    }
}
