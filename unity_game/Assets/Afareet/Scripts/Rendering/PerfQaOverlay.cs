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
                var budget = MobileRenderQualityController.CurrentBudget;
                var fps = smoothedFrameMs > 0f ? 1000f / smoothedFrameMs : 0f;
                var text =
                    $"FPS {fps:0}  {smoothedFrameMs:0.0} ms  tier {budget.Tier}  " +
                    $"scale {MobileRenderQualityController.CurrentRenderScale:0.00}\n" +
                    $"draws {Counter(drawCalls)}  tris {Counter(triangles)}  " +
                    $"target {budget.TargetFps} FPS";
                var rect = new Rect(16f, 16f, 900f, 90f);
                GUI.Box(rect, GUIContent.none);
                GUI.Label(rect, text, style);
            }
        }

        private static string Counter(ProfilerRecorder recorder) =>
            recorder.Valid && recorder.LastValue > 0 ? recorder.LastValue.ToString() : "n/a";
    }
}
