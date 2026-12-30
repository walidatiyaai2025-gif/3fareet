# QA runtime diagnostics — one-command device evidence (U3D-QA-001/002, UPER-001/003)

`QaRuntimeDiagnostics` (Scripts/Core) self-installs in editor/development
builds — or with PlayerPrefs `afareet.qa_diagnostics=1` — and records, with
no gameplay/visual changes:

- `afareet-qa-markers.jsonl` in `Application.persistentDataPath`: JSONL
  `session_start`, 5 s `heartbeat` (scene, avg FPS, p95/worst frame ms,
  hitches, error/exception counts, camera/player position, quality level),
  `exception`, `perf_report_written`, `screenshot`, `session_summary`.
  Every marker is also logged as `AFAREET_QA_MARKER {json}` for logcat.
- `uper006-performance-baseline.json`: the exact UPER-006 runtime report
  `tools/android/collect_uper006_performance.py` validates. Previously no
  runtime code wrote this file, so the collector could never succeed.
  Written after 120 warmup frames once 300 samples exist, refreshed every
  10 s and on pause/quit, so evidence survives the app being killed.
- `qa-screenshots/qa-010s.png`, `qa-030s.png`, `qa-060s.png` for the visual
  gate.

Frame budgets per tier live in `QaDiagnosticsPolicy` and mirror
`analyze_device_smoke.TIER_BUDGETS` (low p95 33.3/p99 40 ms, mid 16.7/22,
high 16.7/20); a contract test fails if they drift.

## Codex device pass (exact commands)

```powershell
# 1. Install the exact candidate APK and launch it; drive a full race (>= 90 s
#    so heartbeats, screenshots and the perf report all exist).
adb install -r <candidate.apk>
adb shell monkey -p com.fiftysolutions.afareetunity3d -c android.intent.category.LAUNCHER 1

# 2. Pull the evidence the runtime recorded.
adb shell run-as com.fiftysolutions.afareetunity3d cat files/afareet-qa-markers.jsonl > afareet-qa-markers.jsonl
adb shell run-as com.fiftysolutions.afareetunity3d cat files/uper006-performance-baseline.json > uper006-performance-baseline.json
adb exec-out run-as com.fiftysolutions.afareetunity3d cat files/qa-screenshots/qa-030s.png > qa-030s.png

# 3. One-command completeness + budget + exact-SHA check.
python tools/android/qa_evidence_check.py `
  --markers afareet-qa-markers.jsonl `
  --runtime-report uper006-performance-baseline.json `
  --candidate-manifest local-candidate-manifest.json `
  --expected-sha <exact-40-char-git-sha> `
  --tier mid `
  --output qa-evidence-verdict.json

# 4. Existing exact-candidate provenance collection (unchanged).
python tools/android/collect_uper006_performance.py `
  --apk <candidate.apk> --candidate-manifest local-candidate-manifest.json
```

Exit code 0 from step 3 means the evidence bundle is complete and
self-consistent (`EVIDENCE_COMPLETE_NOT_VERIFIED`). It never promotes
Device Verified: that still requires the physical-device checklist in
`docs/SMOKE_TEST_CHECKLIST.md` and owner approval.
