using Unity.Profiling;
using UnityEngine;

namespace Afareet.Rendering
{
    /// <summary>
    /// Opt-in QA perf overlay (settings toggle / PlayerPrefs
    /// afareet.qa_perf_overlay=1). Off by default and zero-cost when off:
    /// recorders only start while visible. Draw calls / triangles come from
    /// ProfilerRecorder counters, so they work in player builds (unlike
    /// editor-only UnityStats); if a counter is unavailable on a device the
    /// overlay shows n/a instead of inventing numbers.
    /// </summary>
    public sealed class PerfQaOverlay : MonoBehaviour
    {
        private ProfilerRecorder drawCalls;
        private ProfilerRecorder triangles;
        private float smoothedFrameMs;
        private float worstFrameMs;
        private float nextTextRebuildAt;
        private string cachedText = string.Empty;
        private GUIStyle style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => RefreshVisibility();

        public static void RefreshVisibility()
        {
            var existing = FindFirstObjectByType<PerfQaOverlay>();
            if (QualitySettingsService.QaOverlayEnabled)
            {
                if (existing != null) return;
                var host = new GameObject("AFAREET QA PERF OVERLAY");
                DontDestroyOnLoad(host);
                host.AddComponent<PerfQaOverlay>();
            }
            else if (existing != null)
            {
                Destroy(existing.gameObject);
            }
        }

        private void OnEnable()
        {
            drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        }

        private void OnDisable()
        {
            drawCalls.Dispose();
            triangles.Dispose();
        }

        private void Update()
        {
            var ms = Time.unscaledDeltaTime * 1000f;
            smoothedFrameMs = smoothedFrameMs <= 0f ? ms : smoothedFrameMs + (ms - smoothedFrameMs) * 0.05f;
            if (ms > worstFrameMs) worstFrameMs = ms;
        }

        private void OnGUI()
        {
            using (AfareetPerfMarkers.QaOverlay.Auto())
            {
                style ??= new GUIStyle(GUI.skin.label)
                {
                    fontSize = 28,
                    normal = { textColor = Color.white }
                };
                // OnGUI runs several times per frame (layout/repaint/input);
                // rebuilding interpolated text there allocated every call.
                // Rebuild at 4 Hz and reuse the cached string.
                if (Time.unscaledTime >= nextTextRebuildAt)
                {
                    nextTextRebuildAt = Time.unscaledTime + 0.25f;
                    var budget = MobileRenderQualityController.CurrentBudget;
                    var fps = smoothedFrameMs > 0f ? 1000f / smoothedFrameMs : 0f;
                    var allocatedMb = UnityEngine.Profiling.Profiler
                        .GetTotalAllocatedMemoryLong() / (1024f * 1024f);
                    var reservedMb = UnityEngine.Profiling.Profiler
                        .GetTotalReservedMemoryLong() / (1024f * 1024f);
                    cachedText =
                        $"FPS {fps:0}  {smoothedFrameMs:0.0} ms  worst {worstFrameMs:0.0} ms  tier {budget.Tier}  " +
                        $"scale {MobileRenderQualityController.CurrentRenderScale:0.00}\n" +
                        $"draws {Counter(drawCalls)}  tris {Counter(triangles)}  " +
                        $"target {budget.TargetFps} FPS  mem {allocatedMb:0}/{reservedMb:0} MB";
                    worstFrameMs = 0f;
                }
                // Stay inside the safe area / narrow screens instead of a
                // fixed 900px box running off foldable/split-screen widths.
                var safe = Screen.safeArea;
                var width = Mathf.Max(240f, Mathf.Min(900f, safe.width - 32f));
                var rect = new Rect(safe.xMin + 16f, Screen.height - safe.yMax + 16f, width, 90f);
                GUI.Box(rect, GUIContent.none);
                GUI.Label(rect, cachedText, style);
            }
        }

        private static string Counter(ProfilerRecorder recorder) =>
            recorder.Valid && recorder.LastValue > 0 ? recorder.LastValue.ToString() : "n/a";
    }
}
