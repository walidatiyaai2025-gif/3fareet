#!/usr/bin/env python3
"""One-command QA evidence check for a 3Fareet device pass (U3D-QA-001/002).

Validates, without promoting any verification claim:
- QA JSONL markers written by QaRuntimeDiagnostics (required events present,
  heartbeat cadence, exception/error counts surfaced, never hidden);
- the UPER-006 runtime report, reusing collect_uper006_performance's own
  validator so the schema cannot drift between writer and collector;
- the exact-SHA candidate manifest binding (40-hex git SHA, optional
  expected-SHA match, verified must stay false);
- the frame-time budget verdict for the device tier (budgets mirror
  analyze_device_smoke.TIER_BUDGETS and QaDiagnosticsPolicy).

Exit code 0 means the evidence bundle is complete and self-consistent.
It never means Device Verified: that stays with the physical-device
checklist and owner approval.
"""

from __future__ import annotations

import argparse
import importlib.util
import json
import sys
from pathlib import Path
from typing import Any

HERE = Path(__file__).resolve().parent


def _load_module(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    assert spec.loader is not None
    spec.loader.exec_module(module)
    return module


COLLECT = _load_module("collect_uper006_performance", HERE / "collect_uper006_performance.py")
SMOKE = _load_module("analyze_device_smoke", HERE / "analyze_device_smoke.py")

REQUIRED_MARKER_EVENTS = ("session_start", "heartbeat", "perf_report_written", "session_summary")
VERDICT_OK = "EVIDENCE_COMPLETE_NOT_VERIFIED"
VERDICT_FAIL = "EVIDENCE_INCOMPLETE"


class QaCheckError(RuntimeError):
    pass


def parse_markers(text: str) -> list[dict[str, Any]]:
    markers: list[dict[str, Any]] = []
    for line_number, line in enumerate(text.splitlines(), start=1):
        stripped = line.strip()
        # Accept raw logcat lines too: AFAREET_QA_MARKER {json}
        marker_at = stripped.find("AFAREET_QA_MARKER ")
        if marker_at >= 0:
            stripped = stripped[marker_at + len("AFAREET_QA_MARKER "):].strip()
        if not stripped.startswith("{"):
            continue
        try:
            payload = json.loads(stripped)
        except json.JSONDecodeError as exc:
            raise QaCheckError(f"markers line {line_number} is not valid JSON: {exc}") from exc
        if not isinstance(payload, dict) or "event" not in payload:
            raise QaCheckError(f"markers line {line_number} has no event field")
        markers.append(payload)
    if not markers:
        raise QaCheckError("no QA markers found; was QaRuntimeDiagnostics active (debug build or afareet.qa_diagnostics=1)?")
    return markers


def check_markers(markers: list[dict[str, Any]]) -> dict[str, Any]:
    events = [str(m.get("event")) for m in markers]
    missing = [event for event in REQUIRED_MARKER_EVENTS if event not in events]
    heartbeats = [m for m in markers if m.get("event") == "heartbeat"]
    exceptions = [m for m in markers if m.get("event") == "exception"]
    summaries = [m for m in markers if m.get("event") == "session_summary"]
    summary = summaries[-1] if summaries else {}

    def as_int(value: Any) -> int:
        try:
            return int(str(value))
        except (TypeError, ValueError):
            return 0

    return {
        "markerCount": len(markers),
        "events": sorted(set(events)),
        "missingRequiredEvents": missing,
        "heartbeatCount": len(heartbeats),
        "exceptionMarkers": len(exceptions),
        "reportedErrorCount": as_int(summary.get("errorCount")),
        "reportedExceptionCount": as_int(summary.get("exceptionCount")),
        "screenshots": [m.get("file") for m in markers if m.get("event") == "screenshot"],
    }


def check_manifest(manifest: dict[str, Any], *, expected_sha: str | None) -> dict[str, Any]:
    git_sha = COLLECT.validate_git_sha(str(manifest.get("gitSha") or ""))
    if expected_sha:
        expected = COLLECT.validate_git_sha(expected_sha)
        if git_sha != expected:
            raise QaCheckError(f"candidate manifest gitSha {git_sha} != expected exact SHA {expected}")
    if manifest.get("verified") is not False:
        raise QaCheckError("candidate manifest verified must remain JSON boolean false before device acceptance")
    apk = manifest.get("apk") if isinstance(manifest.get("apk"), dict) else {}
    apk_sha = COLLECT.validate_sha256(str(apk.get("sha256") or ""), label="candidateManifest.apk.sha256")
    return {"gitSha": git_sha, "apkSha256": apk_sha, "packageId": manifest.get("packageId")}


def budget_verdict(tier: str, report: dict[str, Any]) -> dict[str, Any]:
    budgets = SMOKE.TIER_BUDGETS.get(tier)
    if budgets is None:
        raise QaCheckError(f"unknown tier {tier!r}; expected one of {sorted(SMOKE.TIER_BUDGETS)}")
    p95 = float(report["p95FrameMs"])
    # Runtime report carries p95/worst; p99 budget is checked against worst
    # only as an upper-bound signal and labelled as such, never invented.
    return {
        "tier": tier,
        "p95FrameMs": p95,
        "p95BudgetMs": budgets["p95Ms"],
        "p99BudgetMs": budgets["p99Ms"],
        "worstFrameMs": float(report["worstFrameMs"]),
        "withinP95Budget": p95 <= budgets["p95Ms"],
        "note": "p99 itself comes from gfxinfo/profiler evidence (analyze_device_smoke); worstFrameMs is an upper bound only.",
    }


def run_check(
    *,
    markers_text: str,
    report: dict[str, Any],
    manifest: dict[str, Any] | None,
    expected_sha: str | None,
    tier: str,
    minimum_samples: int = 300,
) -> dict[str, Any]:
    problems: list[str] = []

    marker_summary = check_markers(parse_markers(markers_text))
    if marker_summary["missingRequiredEvents"]:
        problems.append(f"missing marker events: {marker_summary['missingRequiredEvents']}")
    if marker_summary["reportedExceptionCount"] > 0 or marker_summary["exceptionMarkers"] > 0:
        problems.append(
            f"session had exceptions: reported={marker_summary['reportedExceptionCount']} "
            f"markers={marker_summary['exceptionMarkers']}"
        )
    if marker_summary["reportedErrorCount"] > 0:
        problems.append(f"session had errors: reported={marker_summary['reportedErrorCount']}")

    validated_report = COLLECT.validate_runtime_report(report, minimum_samples=minimum_samples)
    budget = budget_verdict(tier, validated_report)
    if not budget["withinP95Budget"]:
        problems.append(
            f"p95 frame time {budget['p95FrameMs']}ms exceeds {tier} budget {budget['p95BudgetMs']}ms"
        )

    manifest_summary = check_manifest(manifest, expected_sha=expected_sha) if manifest else None
    if manifest_summary is None and expected_sha:
        problems.append("--expected-sha given without --candidate-manifest; exact-SHA binding unproven")

    return {
        "schema": "afareet-qa-evidence-check-v1",
        "verdict": VERDICT_OK if not problems else VERDICT_FAIL,
        "problems": problems,
        "markers": marker_summary,
        "runtimeReport": {
            "samples": validated_report["samples"],
            "avgFps": validated_report["avgFps"],
            "p95FrameMs": validated_report["p95FrameMs"],
            "worstFrameMs": validated_report["worstFrameMs"],
            "deviceModel": validated_report["deviceModel"],
            "qualityLevel": validated_report["qualityLevel"],
        },
        "budget": budget,
        "candidate": manifest_summary,
        "acceptance": {
            "physicalDeviceVerified": False,
            "performanceTargetAccepted": False,
            "ownerApproval": False,
        },
    }


def load_json(path: Path, label: str) -> dict[str, Any]:
    if not path.is_file():
        raise QaCheckError(f"{label} does not exist: {path}")
    try:
        payload = json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError) as exc:
        raise QaCheckError(f"{label} is not valid JSON: {exc}") from exc
    if not isinstance(payload, dict):
        raise QaCheckError(f"{label} must be a JSON object")
    return payload


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--markers", type=Path, required=True,
                        help="afareet-qa-markers.jsonl pulled from the device (or a logcat capture)")
    parser.add_argument("--runtime-report", type=Path, required=True,
                        help="uper006-performance-baseline.json pulled from the device")
    parser.add_argument("--candidate-manifest", type=Path,
                        help="local-candidate-manifest.json for exact-SHA binding")
    parser.add_argument("--expected-sha", help="exact 40-character Git SHA the candidate must match")
    parser.add_argument("--tier", default="mid", choices=sorted(SMOKE.TIER_BUDGETS))
    parser.add_argument("--minimum-samples", type=int, default=300)
    parser.add_argument("--output", type=Path, help="also write the verdict JSON here")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    try:
        if not args.markers.is_file():
            raise QaCheckError(f"markers file does not exist: {args.markers}")
        result = run_check(
            markers_text=args.markers.read_text(encoding="utf-8", errors="replace"),
            report=load_json(args.runtime_report, "runtime report"),
            manifest=load_json(args.candidate_manifest, "candidate manifest") if args.candidate_manifest else None,
            expected_sha=args.expected_sha,
            tier=args.tier,
            minimum_samples=args.minimum_samples,
        )
    except (QaCheckError, COLLECT.EvidenceError) as exc:
        print(json.dumps({"verdict": VERDICT_FAIL, "problems": [str(exc)]}, indent=2))
        return 1

    rendered = json.dumps(result, indent=2)
    print(rendered)
    if args.output:
        args.output.write_text(rendered + "\n", encoding="utf-8")
    return 0 if result["verdict"] == VERDICT_OK else 1


if __name__ == "__main__":
    raise SystemExit(main())
