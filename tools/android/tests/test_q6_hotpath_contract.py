"""Q6-PERF-001 hot-path / instancing / QA-diagnostics / HUD contract.

Source-level guards for the NFS §14 (zero per-frame alloc, instancing,
10-minute matrix) and §12 (minimal HUD, Arabic RTL) gap fixes. These pin
the allocation-avoidance shapes so a refactor cannot silently reintroduce
per-frame strings/arrays/Camera.main searches in the audited paths.
"""
import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
SCRIPTS = REPO_ROOT / "unity_game/Assets/Afareet/Scripts"


def read(rel):
    return (SCRIPTS / rel).read_text(encoding="utf-8")


def method_body(source, signature):
    start = source.index(signature)
    brace = source.index("{", start)
    depth = 0
    for i in range(brace, len(source)):
        if source[i] == "{":
            depth += 1
        elif source[i] == "}":
            depth -= 1
            if depth == 0:
                return source[brace:i + 1]
    raise AssertionError(f"unterminated {signature}")


class Q6HotpathContractTests(unittest.TestCase):
    def test_collector_group_key_allocates_no_string(self):
        src = read("Rendering/AdvancedGraphics/InstancedPropCollector.cs")
        self.assertIn("struct GroupKey", src)
        self.assertNotIn('shape + "|"', src)

    def test_renderer_caches_camera_and_culls_by_bounds(self):
        src = read("Rendering/AdvancedGraphics/InstancedPropRenderer.cs")
        body = method_body(src, "private void LateUpdate()")
        # Camera.main only as the cache-miss re-resolve, never unguarded.
        self.assertIn("cachedCamera == null", body)
        self.assertEqual(body.count("Camera.main"), 1)
        self.assertIn("batch.Bounds[i].extents.magnitude", body)
        self.assertIn("AfareetPerfMarkers.InstancedProps", body)
        self.assertIn("VisibleInstancesLastFrame", src)
        self.assertNotIn("foreach", body)

    def test_perf_markers_cover_instancing_and_baseline(self):
        src = read("Rendering/AfareetPerfMarkers.cs")
        self.assertIn("Afareet.Rendering.InstancedProps", src)
        self.assertIn("Afareet.Quality.PerfBaseline", src)

    def test_baseline_warmup_percentiles_and_self_disable(self):
        src = read("Core/PerformanceBaselineCapture.cs")
        self.assertIn("QaDiagnosticsPolicy.WarmupFramesToSkip", src)
        self.assertIn("QaDiagnosticsPolicy.Summarize(frameMs)", src)
        self.assertIn("timingSamples", src)
        self.assertIn("enabled = false", src)
        self.assertIn("verified=false", src)

    def test_qa_policy_single_sort_memory_and_ten_minute(self):
        src = read("Core/QaDiagnosticsPolicy.cs")
        body = method_body(src, "public static FrameStats Summarize")
        self.assertNotIn("Percentile(frameMsSamples", body)
        self.assertIn("TenMinuteSessionSeconds = 600", src)
        self.assertIn("IsTenMinuteMatrixComplete", src)
        for ceiling in ("650f", "900f", "1100f", "1300f"):
            self.assertIn(ceiling, src)
        # Mirror check against the device-smoke budgets.
        smoke = (REPO_ROOT / "tools/android/analyze_device_smoke.py").read_text(encoding="utf-8")
        for pss in ("650.0", "900.0", "1100.0", "1300.0"):
            self.assertIn(pss, smoke)

    def test_overlay_throttles_text_and_shows_memory_worst(self):
        src = read("Rendering/PerfQaOverlay.cs")
        self.assertIn("nextTextRebuildAt", src)
        self.assertIn("cachedText", src)
        self.assertIn("worstFrameMs", src)
        self.assertIn("GetTotalAllocatedMemoryLong", src)
        self.assertIn("Screen.safeArea", src)

    def test_touch_layout_allocates_no_arrays(self):
        src = read("UI/RaceHudLayoutPolicy.cs")
        body = method_body(src, "public static TouchButtonLayout ComputeTouchButtonLayout")
        self.assertNotIn("new float[", body)
        self.assertNotIn("new[]", body)

    def test_hud_rtl_and_readability_policy(self):
        src = read("UI/RaceHudLayoutPolicy.cs")
        for token in ("IsRtlLanguageCode", "MirrorRectForRtl", "PositionPanelRectFor",
                      "ContrastRatio", "MeetsMinimumContrast", "MinimumHudFontSize",
                      "ReadableFontSize"):
            self.assertIn(token, src)
        presentation = read("UI/RaceUiPresentationPolicy.cs")
        self.assertIn("TransientMessageVisible", presentation)
        self.assertIn("HudDimmedForOverlay", presentation)

    def test_no_pass_or_verification_claims(self):
        for rel in ("Core/PerformanceBaselineCapture.cs", "Rendering/PerfQaOverlay.cs",
                    "Core/QaDiagnosticsPolicy.cs"):
            src = read(rel)
            self.assertNotIn("verified=true", src)
            self.assertIsNone(re.search(r"\bQ6[^\n]*\bPASS\b", src))


if __name__ == "__main__":
    unittest.main()
