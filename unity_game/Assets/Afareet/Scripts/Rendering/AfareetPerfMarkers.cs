using Unity.Profiling;

namespace Afareet.Rendering
{
    /// <summary>
    /// Named Profiler markers for the quality system. Zero-cost when no
    /// profiler is attached; visible in Unity Profiler / Android GPU
    /// Inspector captures on device. Other systems should add their own
    /// markers under the "Afareet." prefix, not reuse these.
    /// </summary>
    public static class AfareetPerfMarkers
    {
        public static readonly ProfilerMarker QualityApply = new("Afareet.Quality.Apply");
        public static readonly ProfilerMarker QualityTick = new("Afareet.Quality.DrsTick");
        public static readonly ProfilerMarker QualityTierStep = new("Afareet.Quality.TierStep");
        public static readonly ProfilerMarker QaOverlay = new("Afareet.Quality.QaOverlay");
        public static readonly ProfilerMarker InstancedProps = new("Afareet.Rendering.InstancedProps");
        public static readonly ProfilerMarker PerfBaseline = new("Afareet.Quality.PerfBaseline");
    }
}
