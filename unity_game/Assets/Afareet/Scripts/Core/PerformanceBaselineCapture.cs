using Afareet.Rendering;
using UnityEngine;
using UnityEngine.Profiling;

namespace Afareet.Core
{
    /// <summary>
    /// Short debug-build baseline (300 post-warmup frames). This is NOT
    /// the NFS §14 10-minute thermal/memory matrix — QaRuntimeDiagnostics
    /// + QaDiagnosticsPolicy.IsTenMinuteMatrixComplete own that verdict.
    /// Zero per-frame allocation: samples land in a preallocated buffer,
    /// percentiles are computed once at report time, and the component
    /// disables itself afterwards instead of ticking Update forever.
    /// </summary>
    public sealed class PerformanceBaselineCapture : MonoBehaviour
    {
        private const int TargetSamples = 300;
        private readonly float[] frameMs = new float[TargetSamples];
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private int warmupFrames;
        private int samples;
        private int timingSamples;
        private double cpuMs;
        private double gpuMs;
        private float frameSeconds;
        private long peakReservedBytes;
        private long peakAllocatedBytes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Debug.isDebugBuild && !Application.isEditor) return;
            if (FindFirstObjectByType<PerformanceBaselineCapture>() != null) return;
            var host = new GameObject("AFAREET PERFORMANCE BASELINE");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<PerformanceBaselineCapture>();
        }

        private void Update()
        {
            // Startup/shader-compile frames must not poison the baseline.
            if (warmupFrames < QaDiagnosticsPolicy.WarmupFramesToSkip)
            {
                warmupFrames++;
                return;
            }
            if (samples >= TargetSamples) return;

            using (AfareetPerfMarkers.PerfBaseline.Auto())
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 &&
                    timing[0].cpuFrameTime > 0)
                {
                    cpuMs += timing[0].cpuFrameTime;
                    gpuMs += timing[0].gpuFrameTime;
                    timingSamples++;
                }

                frameSeconds += Time.unscaledDeltaTime;
                frameMs[samples] = Time.unscaledDeltaTime * 1000f;
                peakReservedBytes = System.Math.Max(peakReservedBytes,
                    Profiler.GetTotalReservedMemoryLong());
                peakAllocatedBytes = System.Math.Max(peakAllocatedBytes,
                    Profiler.GetTotalAllocatedMemoryLong());
                samples++;
            }

            if (samples == TargetSamples)
            {
                Report();
                enabled = false;
            }
        }

        private void Report()
        {
            var stats = QaDiagnosticsPolicy.Summarize(frameMs);
            var fps = frameSeconds <= 0f ? 0f : samples / frameSeconds;
            // Divide by timings actually captured, not frames: missing
            // GPU timings previously understated avg CPU/GPU ms.
            var avgCpu = timingSamples > 0 ? cpuMs / timingSamples : 0.0;
            var avgGpu = timingSamples > 0 ? gpuMs / timingSamples : 0.0;
            var peakReservedMb = peakReservedBytes / (1024f * 1024f);
            var peakAllocatedMb = peakAllocatedBytes / (1024f * 1024f);
            Debug.Log($"[UPER-002] samples={samples} timingSamples={timingSamples} " +
                $"avgFps={fps:0.0} p50Ms={stats.P50FrameMs:0.00} p95Ms={stats.P95FrameMs:0.00} " +
                $"p99Ms={stats.P99FrameMs:0.00} worstMs={stats.WorstFrameMs:0.00} " +
                $"hitches50Ms={stats.HitchCount} avgCpuMs={avgCpu:0.00} avgGpuMs={avgGpu:0.00} " +
                $"peakAllocatedMb={peakAllocatedMb:0.0} peakReservedMb={peakReservedMb:0.0} " +
                $"device={SystemInfo.deviceModel} gpu={SystemInfo.graphicsDeviceName} verified=false");
        }
    }
}
