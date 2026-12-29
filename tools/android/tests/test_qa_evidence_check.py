import importlib.util
import json
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
MODULE_PATH = REPO_ROOT / "tools/android/qa_evidence_check.py"
SPEC = importlib.util.spec_from_file_location("qa_evidence_check", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(MODULE)

CORE_DIR = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Core"


def markers_text(*, exceptions=0, errors=0, omit=()):
    lines = [
        {"schema": 1, "event": "session_start", "t": 0, "deviceModel": "TEST"},
        {"schema": 1, "event": "heartbeat", "t": 5, "avgFps": "59.5"},
        {"schema": 1, "event": "perf_report_written", "t": 10, "samples": "600"},
        {"schema": 1, "event": "screenshot", "t": 10, "file": "qa-screenshots/qa-010s.png"},
    ]
    for _ in range(exceptions):
        lines.append({"schema": 1, "event": "exception", "t": 12, "message": "boom"})
    lines.append({
        "schema": 1, "event": "session_summary", "t": 65,
        "errorCount": str(errors), "exceptionCount": str(exceptions),
        "reportWritten": "true", "verified": "false",
    })
    return "\n".join(json.dumps(line) for line in lines if line["event"] not in omit) + "\n"


def runtime_report(**overrides):
    report = {
        "schemaVersion": 1,
        "evidenceId": "UPER-006",
        "samples": 3600,
        "validFrameTimingSamples": 3500,
        "avgFps": 59.5,
        "avgFrameMs": 16.8,
        "p95FrameMs": 16.5,
        "worstFrameMs": 24.1,
        "avgCpuMs": 7.0,
        "avgGpuMs": 8.0,
        "peakReservedMb": 700.0,
        "capturedUtc": "2026-12-29T05:00:00Z",
        "deviceModel": "TEST PHONE",
        "graphicsDeviceName": "TEST GPU",
        "operatingSystem": "Android 15",
        "processorType": "TEST CPU",
        "platform": "Android",
        "unityVersion": "6000.5.8f1",
        "appVersion": "1.0",
        "qualityLevel": "Mobile",
        "graphicsMemoryMb": 2048,
        "systemMemoryMb": 8192,
        "processorCount": 8,
        "screenWidth": 2400,
        "screenHeight": 1080,
    }
    report.update(overrides)
    return report


def manifest(sha="a" * 40):
    return {
        "schemaVersion": 1,
        "candidateType": "local-windows-licensed-unity",
        "gitSha": sha,
        "unityVersion": "6000.5.8f1",
        "packageId": "com.fiftysolutions.afareetunity3d",
        "verified": False,
        "apk": {"fileName": "afareet.apk", "sizeBytes": 123, "sha256": "b" * 64},
    }


class QaEvidenceCheckTests(unittest.TestCase):
    def test_complete_evidence_passes_without_claiming_verification(self):
        result = MODULE.run_check(
            markers_text=markers_text(),
            report=runtime_report(),
            manifest=manifest(),
            expected_sha="a" * 40,
            tier="mid",
        )
        self.assertEqual(result["verdict"], "EVIDENCE_COMPLETE_NOT_VERIFIED")
        self.assertEqual(result["problems"], [])
        self.assertFalse(result["acceptance"]["physicalDeviceVerified"])
        self.assertEqual(result["markers"]["screenshots"], ["qa-screenshots/qa-010s.png"])

    def test_exceptions_fail_the_check(self):
        result = MODULE.run_check(
            markers_text=markers_text(exceptions=2),
            report=runtime_report(),
            manifest=None,
            expected_sha=None,
            tier="mid",
        )
        self.assertEqual(result["verdict"], "EVIDENCE_INCOMPLETE")
        self.assertTrue(any("exceptions" in p for p in result["problems"]))

    def test_missing_required_marker_fails(self):
        result = MODULE.run_check(
            markers_text=markers_text(omit=("perf_report_written",)),
            report=runtime_report(),
            manifest=None,
            expected_sha=None,
            tier="mid",
        )
        self.assertEqual(result["verdict"], "EVIDENCE_INCOMPLETE")

    def test_over_budget_p95_fails_for_tier_but_passes_on_low(self):
        report = runtime_report(p95FrameMs=25.0, worstFrameMs=30.0)
        mid = MODULE.run_check(markers_text=markers_text(), report=report,
                               manifest=None, expected_sha=None, tier="mid")
        low = MODULE.run_check(markers_text=markers_text(), report=report,
                               manifest=None, expected_sha=None, tier="low")
        self.assertEqual(mid["verdict"], "EVIDENCE_INCOMPLETE")
        self.assertEqual(low["verdict"], "EVIDENCE_COMPLETE_NOT_VERIFIED")

    def test_exact_sha_mismatch_and_verified_true_are_rejected(self):
        with self.assertRaises(Exception):
            MODULE.run_check(markers_text=markers_text(), report=runtime_report(),
                             manifest=manifest(), expected_sha="c" * 40, tier="mid")
        bad = manifest()
        bad["verified"] = True
        with self.assertRaises(Exception):
            MODULE.run_check(markers_text=markers_text(), report=runtime_report(),
                             manifest=bad, expected_sha=None, tier="mid")

    def test_logcat_prefixed_markers_parse(self):
        text = "\n".join(
            f"12-29 08:00:00.000  1234  1234 I Unity   : AFAREET_QA_MARKER {line}"
            for line in markers_text().splitlines()
        )
        parsed = MODULE.parse_markers(text)
        self.assertEqual(parsed[0]["event"], "session_start")

    def test_runtime_writer_emits_every_field_the_collector_requires(self):
        """Contract: QaRuntimeDiagnostics must write the exact UPER-006 schema
        collect_uper006_performance.validate_runtime_report demands."""
        writer = (CORE_DIR / "QaRuntimeDiagnostics.cs").read_text(encoding="utf-8")
        policy = (CORE_DIR / "QaDiagnosticsPolicy.cs").read_text(encoding="utf-8")
        for field in (
            "schemaVersion", "evidenceId", "samples", "validFrameTimingSamples",
            "avgFps", "avgFrameMs", "p95FrameMs", "worstFrameMs", "avgCpuMs",
            "avgGpuMs", "peakReservedMb", "capturedUtc", "deviceModel",
            "graphicsDeviceName", "operatingSystem", "processorType", "platform",
            "unityVersion", "appVersion", "qualityLevel", "graphicsMemoryMb",
            "systemMemoryMb", "processorCount", "screenWidth", "screenHeight",
        ):
            self.assertIn(f'"{field}"', writer, f"writer missing collector field {field}")
        self.assertIn("uper006-performance-baseline.json", policy)
        self.assertIn("afareet-qa-markers.jsonl", policy)
        for event in MODULE.REQUIRED_MARKER_EVENTS:
            self.assertIn(f'"{event}"', writer + policy, f"marker event {event} not emitted")

    def test_csharp_budgets_match_python_tier_budgets(self):
        policy = (CORE_DIR / "QaDiagnosticsPolicy.cs").read_text(encoding="utf-8")
        for tier, budgets in MODULE.SMOKE.TIER_BUDGETS.items():
            self.assertIn(f"{budgets['p95Ms']}f".replace(".0f", "f"), policy, tier)
            self.assertIn(f"{budgets['p99Ms']}f".replace(".0f", "f"), policy, tier)


if __name__ == "__main__":
    unittest.main()
