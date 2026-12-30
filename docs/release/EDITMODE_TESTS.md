# 3Fareet — EditMode Tests: how to run

The suite has never had a single documented entry point; this is it.
Tests are Unity Test Framework EditMode tests under
`unity_game/Assets/Afareet/Tests/EditMode/`, split into per-module
assemblies so a module's tests only reference that module.

## Run it

Windows (Walid/Codex machine):

```powershell
powershell -File tools\release\run_editmode_tests.ps1
powershell -File tools\release\run_editmode_tests.ps1 -Filter SaveGuard
powershell -File tools\release\run_editmode_tests.ps1 -List   # no Unity needed
```

Linux/macOS:

```bash
tools/release/run_editmode_tests.sh
tools/release/run_editmode_tests.sh --filter LocalizationParity
tools/release/run_editmode_tests.sh --list
```

- Unity is found via `UNITY_PATH`, else Unity Hub installs, preferring
  the pinned editor in `unity_game/ProjectSettings/ProjectVersion.txt`
  (currently 6000.5.8f1). A different editor version may reimport or
  upgrade the project — avoid it.
- The run is headless (`-batchmode -nographics -runTests
  -testPlatform EditMode`). Results XML and the full Unity log land in
  `artifacts/editmode/` (gitignored); the script prints totals and
  every failure, and exits 0 only if all tests passed (2 = no editor).
- Close the Unity Editor GUI first: batchmode cannot open a project
  that is already open (it fails with a project-lock error in the log).
- First run imports the project and is slow; later runs are faster.
  Audio WAVs must exist (the build gate checks player builds; tests
  like SoundBankTests may read them) —
  `python3 tools/release/ensure_audio.py --check` proves they are the
  deterministic set.

## Inventory (from source, no Unity)

Regenerate anytime: `python3 tools/release/list_editmode_tests.py`
(`--full` for every test name, `--markdown` for this table).

| Assembly | Files | Test methods |
|---|---|---|
| Afareet.CareerRuntimeEditModeTests | 4 | 35 |
| Afareet.EditModeTests | 28 | 252 |
| Afareet.NileCornicheEditModeTests | 4 | 36 |
| Afareet.ProgressionEditModeTests | 8 | 62 |
| Afareet.QaEditModeTests | 2 | 12 |
| Afareet.RaceEditModeTests | 23 | 153 |
| Afareet.RenderingEditModeTests | 6 | 52 |
| Afareet.TrafficEditModeTests | 3 | 17 |
| Afareet.UiFlowEditModeTests | 6 | 58 |
| Afareet.WorldEditModeTests | 3 | 21 |
| **Total** | **87** | **698** |

Note: `[TestCase]` rows are counted once per method in this inventory
(the runner executes each row); the executed count will be higher.

New in the release-systems slice: `SaveGuardTests` (13,
CareerRuntime), `CrashReporterTests` (5, Qa),
`LocalizationParityTests` (5, UI).

## Reading failures

- No results XML at all → compile error; the script tails the log.
  Fix compilation before interpreting anything else.
- Failures in modules you did not touch → pre-existing; record them
  against this inventory instead of deleting or skipping tests.
- A test that only fails headless (no graphics device) belongs in
  PlayMode or needs a policy-level seam — flag it, don't force it.

## CI

The license-free checks (audio byte-identity, localization audit,
this inventory) run in `.github/workflows/release-systems-check.yml`.
Running EditMode in CI needs the Unity license secrets already used by
`unity-ci.yml`; the game-ci test-runner snippet is documented at the
bottom of that workflow file and deliberately not wired into the
licensed workflows yet — enabling it is a one-block change once a
local run is green.
