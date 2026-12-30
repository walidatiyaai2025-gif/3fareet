using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Core
{
    public enum AfareetLogChannel
    {
        Core,
        Vehicle,
        Race,
        UI,
        Art,
        Audio,
        Performance,
        Release
    }

    public static class AfareetLog
    {
        // PlayerPrefs opt-ins that re-enable on-screen QA surfaces. Kept as
        // literals: QaRuntimeDiagnostics (same assembly) and the perf
        // overlay (Afareet.Rendering) own these keys.
        public const string QaDiagnosticsOptInKey = "afareet.qa_diagnostics";
        public const string QaPerfOverlayOptInKey = "afareet.qa_perf_overlay";

        private static readonly HashSet<string> ReportedOnce = new();

        /// <summary>
        /// The red text bottom-left in playtest video is Unity's
        /// development-build console: every LogError/exception is rendered
        /// on screen in a Development player. Normal and trial play must
        /// never show it; errors still go to logcat / QA markers. Only an
        /// explicit QA opt-in (or the Editor) may show the console.
        /// </summary>
        public static bool DeveloperConsoleVisible(bool isEditor, bool qaOptedIn) =>
            isEditor || qaOptedIn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SuppressDeveloperConsoleUnlessQa()
        {
            var qaOptedIn = false;
            try
            {
                qaOptedIn =
                    PlayerPrefs.GetInt(QaDiagnosticsOptInKey, 0) == 1 ||
                    PlayerPrefs.GetInt(QaPerfOverlayOptInKey, 0) == 1;
            }
            catch { /* logging setup must never block boot */ }
            Debug.developerConsoleVisible =
                DeveloperConsoleVisible(Application.isEditor, qaOptedIn);
        }

        /// <summary>Log an error once per key per session. Repeated
        /// identical failures (e.g. one missing authored resource hit by
        /// every track segment) must not spam the log/console; the first
        /// report keeps the full message for diagnosis.</summary>
        public static void ErrorOnce(string key, AfareetLogChannel channel, string message)
        {
            if (!string.IsNullOrEmpty(key) && !ReportedOnce.Add(key))
                return;
            Error(channel, message);
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Info(AfareetLogChannel channel, string message)
        {
            Debug.Log(Format(channel, "INFO", message));
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        public static void Warning(AfareetLogChannel channel, string message)
        {
            Debug.LogWarning(Format(channel, "WARN", message));
        }

        public static void Error(AfareetLogChannel channel, string message)
        {
            // Breadcrumb first: if this error is followed by a crash, the
            // local report shows what led up to it (opt-in sharing only,
            // see CrashReporter).
            CrashReporter.AddBreadcrumb(channel.ToString(), message);
            Debug.LogError(Format(channel, "ERROR", message));
        }

        private static string Format(AfareetLogChannel channel, string level, string message)
        {
            return $"[3FAREET][{channel}][{level}] {message}";
        }
    }
}
