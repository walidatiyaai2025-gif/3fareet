# Codex Real-Device Handoff — Closure Integration Professional Pass

**Purpose:** everything that can be closed in source has been closed.
This document is the *only* remaining work: execution and evidence that
require a licensed Unity editor and a real Android device. Nothing here
may be relabelled `Built`/`Device Verified`/`VERIFIED` without the exact
evidence chain below (see `AGENTS.md`, `docs/RELEASE_POLICY.md`,
`docs/SMOKE_TEST_CHECKLIST.md`).

## Candidate identity

| Field | Value |
|---|---|
| Repository | `walidatiyaai2025-gif/3fareet` |
| Base | `agent/p1-remediation-convergence` @ `6d448456143ed987a45833158ff3979b6c868dc1` |
| Integration branch | `feature/closure-integration-professional-pass` |
| Integration HEAD SHA | `TBD-parent` (fill with the exact pushed SHA; all evidence binds to it) |
| PR | `TBD-parent` |
| Unity | `6000.5.8f1` (`unity_game/`, Android Build Support + SDK/NDK + OpenJDK) |
| Package | `com.fiftysolutions.afareetunity3d` |
| Target device | HONOR / Adreno 710 class (record exact model + Android version) |
| Artifact status today | neither `Built` nor `Device Verified`; no APK exists for this head |

What is integrated (12 slices + wiring, details in
`docs/PROJECT_STATUS.md` § Closure integration and module locks in
`docs/MODULE_OWNERSHIP.md`): sidewalk/gutter + foreground density, chase
camera, vehicle grounding, race-rules hardening, night lighting hierarchy
+ practical budget + contact shadows, pooled traffic/parked cars, pooled
VFX, HUD/layout/localization, professional audio mix/settings/ducking,
Cairo facade + hero detail **candidate** kit (non-production; does not
close UART-003/004), QA diagnostics/evidence tooling, player profile
wallet/garage/rewards, and Integrator wiring (profile/career persistence,
results settlement, equipped spawn, best-stars replay, pause settings/
garage, countdown/finish/UI-click audio, Player tag).

Source-side validation already done (do not redo as device evidence):
Python contract/unit suites `tools/android/tests` + `tools/blender/tests`,
GUID uniqueness, asmdef JSON validity. EditMode tests were *written* for
every slice but have never executed.

## Step 1 — Unity import + compile (exact SHA)

1. Clean checkout of the integration HEAD; open `unity_game/` in Unity
   `6000.5.8f1`; let import finish.
2. Acceptance: **zero C# compile errors**, no missing-script/missing-meta
   warnings for `Assets/Afareet/**`, no duplicate-GUID dialogs.
3. Shader compile check: select each changed shader and confirm no errors
   in the Inspector/console, then enter Play Mode once and check the
   console for shader/material fallbacks:
   - `Assets/Afareet/Resources/AfareetLit.shader`
   - `Assets/Afareet/Art/TracksEnvironments/CairoStreetKit/Shaders/S_Env_CairoStreetAtlas.shader`
   - Particle material resolution used by `PooledVehicleVfxPass`
     (URP Particles/Unlit if present, else documented fallback; skid
     renderer must not be magenta/disabled).
4. Report: Unity version, exact SHA, full error/warning list (or "zero").

## Step 2 — EditMode + PlayMode tests

Run the full Test Runner suites (EditMode and PlayMode) on the exact SHA.
New/changed coverage to watch specifically:

- World: `CairoSidewalkGutterPolicyTests`
- Camera/vehicle/VFX/audio: `ChaseCameraRigPolicyTests`,
  `VehicleGroundingPresentationPolicyTests`, `VehicleVfxBudgetPolicyTests`,
  `AudioMixPolicyTests`
- Race: `OneLapRaceStateTests`, `OrderedCheckpointValidatorTests`,
  `RaceRankingTests`
- Rendering/traffic/UI/QA: `CairoNightLightingPolicyTests`,
  `CairoTrafficPolicyTests`, `RaceHudLayoutPolicyTests`,
  `QaDiagnosticsPolicyTests`
- Progression/career: `PlayerProfileStateTests`,
  `CareerProgressionTests` (incl. replay-improvement delta),
  `CareerSaveCodecTests`, `PlayerProfileStorePolicyTests`

Acceptance: all green, or every failure triaged as pre-existing vs new
with the failing test name + message. Do not delete/skip tests to go green.

## Step 3 — Play Mode smoke (editor, before device)

Drive one full race (countdown → finish → results → restart) and confirm
in the console, with no exceptions:

- `AFAREET_PROFILE_ACTIVE equipped=… node=…` at boot
- `AFAREET_U3D_ROAD002_SIDEWALK_GUTTER_ACTIVE …`,
  `AFAREET_U3D_LGT002_NIGHT_LIGHTING_ACTIVE …`,
  `AFAREET_U3D_VFX_ACTIVE …` (all `verified=false` by design)
- `AFAREET_RACE_SETTLED node=… position=… stars=… coins=+…` at results,
  exactly once per finish; wallet/stars shown on results + pause panels
- Pause: sliders move master/music/SFX audibly, mute silences all,
  vehicle button cycles owned vehicles, resume works; settings persist
  across Play sessions (PlayerPrefs `afareet.audio.*`,
  `afareet.profile.v1`, `afareet.career.v1`)
- Countdown beeps + GO, finish jingle (win/lose), UI clicks, music ducks
  on impact/nitro and recovers; pause/background silences music+engine+SFX
  together with no stuck/doubled music

## Step 4 — Screenshot gates (editor or device, same candidate)

Capture and judge each; attach the images to the report:

1. **Lighting hierarchy:** bright practicals > moon key > dark ambient;
   street/shop/headlight practicals visibly light surfaces; no flat wash;
   contact shadows ground all 4 cars; hero/rival accent lights present
   without blowing out the frame.
2. **Sidewalk/traffic placement:** gutter channel recessed below road
   edge, curb top above sidewalk, tactile band visible; parked cars fully
   on the sidewalk slab (no floating outer wheels, no planter/bollard
   intersections); ambient traffic in outer lanes, correct ground height
   on the crown, head/taillight emissives readable.
3. **HUD/RTL:** position/time/speed/spirit panels + pause button
   non-overlapping at 16:9 and a taller aspect; safe-area respected;
   Arabic locale renders pause/results/settings labels (check shaping/
   RTL order and slider direction); touch controls clear of panels.
4. **VFX density:** drift smoke + skid marks readable but not opaque;
   nitro burst/trail; impact sparks/dust; low-tier/reduced-motion
   reduction visible; no magenta particles, no skid z-fighting with the
   contact shadow.
5. **Vehicle/camera:** wheels steer/spin, body roll/pitch/heave without
   sliding-sprite feel; chase camera close/low, FOV widens with
   speed/nitro, obstruction pull-in recovers smoothly.

## Step 5 — Android build + real-device smoke

Build via `Afareet.Editor.AfareetBuild.BuildAndroid` (fail-closed
production path; use the experimental path only if the production gate
blocks for a documented reason, and say so). Record APK SHA-256.

Then the QA evidence chain from `docs/qa/QA_RUNTIME_DIAGNOSTICS.md`
(enable diagnostics in a development build or via PlayerPrefs
`afareet.qa_diagnostics=1`):

```powershell
adb install -r <candidate.apk>
adb shell monkey -p com.fiftysolutions.afareetunity3d -c android.intent.category.LAUNCHER 1
# Drive a full race >= 90 s (heartbeats, screenshots, perf report).
adb shell run-as com.fiftysolutions.afareetunity3d cat files/afareet-qa-markers.jsonl > afareet-qa-markers.jsonl
adb shell run-as com.fiftysolutions.afareetunity3d cat files/uper006-performance-baseline.json > uper006-performance-baseline.json
adb exec-out run-as com.fiftysolutions.afareetunity3d cat files/qa-screenshots/qa-030s.png > qa-030s.png
python tools/android/qa_evidence_check.py `
  --markers afareet-qa-markers.jsonl `
  --runtime-report uper006-performance-baseline.json `
  --candidate-manifest local-candidate-manifest.json `
  --expected-sha <exact-40-char-git-sha> `
  --tier mid `
  --output qa-evidence-verdict.json
python tools/android/collect_uper006_performance.py `
  --apk <candidate.apk> --candidate-manifest local-candidate-manifest.json
```

Device acceptance (HONOR/Adreno-710 class):

- Full race completable by touch: countdown, checkpoints in order, lap,
  position, finish, results, restart; pause/resume; recovery/reset.
- Heartbeat `playerPos` is a real position (Player tag wiring), not
  `none`; `errorCount`/`exceptionCount` are 0 for the run.
- Performance within tier budget (`QaDiagnosticsPolicy` /
  `analyze_device_smoke.TIER_BUDGETS`: low p95 33.3/p99 40 ms,
  mid 16.7/22, high 16.7/20); evidence checker exit 0
  (`EVIDENCE_COMPLETE_NOT_VERIFIED` — still not Device Verified).
- Audio listening pass on device speakers + headphones: idle/rev, gear
  shifts, top speed, reverse, drift intensity, nitro, scrape, light vs
  heavy impact, duck recovery, no clipping with 4 cars, rival culling.
- Profile persistence on device: finish a race, kill + relaunch, wallet/
  stars/equipped vehicle/settings retained; replay a low-star node and
  confirm total stars increase by the delta only.

## Tuning knobs (change only with before/after evidence)

| Area | File / constants |
|---|---|
| Camera | `Scripts/Vehicle/ChaseCameraConfig.cs` + `Resources/Config/ChaseCameraConfig.asset` (offset 2.9/−6.2, FOV 62→70, nitro ceiling 74), `CameraObstructionPass.MinimumDistance` |
| Vehicle feel | `Scripts/Vehicle/ArcadeCarConfig.cs` + asset (grounding presentation fields, `wheelRadiusMeters` 0.36) |
| Lighting | `Scripts/Rendering/CairoNightLightingPolicy.cs` (hierarchy colours, budgets 6/10/14 enabled, 2/4/6 pixel, cull 55/80/110 m, contact-shadow alpha/scale) |
| Sidewalk | `Scripts/World/CairoSidewalkGutterPass.cs` policy profile (gutter 0.07, sidewalk 0.34, curb top 0.43, prop cadence/offsets) |
| Traffic | `Scripts/Traffic/CairoTrafficPolicy.cs` (`LaneLateral` 4.7, `ParkedLateral` 9.32, ground offsets −0.15/+0.04, pool 8, parked 12, cruise 7.5–12.5, tiers 75/130 m) |
| VFX | `Scripts/Vehicle/VehicleVfxBudgetPolicy.cs` (particle caps by tier, skid quads, smoke gate ≥25 kph), `PooledVehicleVfxPass` segment cadence ~0.55 m |
| HUD | `Scripts/UI/RaceHudLayoutPolicy.cs` (1280×720 reference, panel rects, text scale) |
| Audio | `Scripts/Vehicle/AudioMixPolicy.cs` (gear/RPM model, layer gains, duck envelope), `AudioSettings` defaults 0.9/0.85/1.0, `CairoMusicLifecycle.BaseMusicGain` 0.34 |
| Economy | `Scripts/CareerRuntime/PlayerProfileStore.cs` (`StarsForPosition`, `RaceCoinsForPosition` 300/200/120/60, `RaceSpiritForPosition` 5/3/2/1), career rewards in `Scripts/Progression/CareerContent.cs` |
| QA budgets | `Scripts/Core/QaDiagnosticsPolicy.cs` tier frame budgets |

## What to report back

1. Exact SHA + branch/PR, Unity version, device model/Android/GPU.
2. Compile result (errors/warnings verbatim), EditMode/PlayMode totals
   with any failures named.
3. Screenshot set for the five gates + a short race video if possible.
4. APK SHA-256, build path used (production vs experimental + why),
   `qa-evidence-verdict.json`, heartbeat/perf summary vs tier budget.
5. Audio + persistence + settlement observations from Steps 3/5.
6. Every tuning change made, with before/after evidence; every defect
   found, filed against its Task ID.
7. Explicit statement of what remains blocked among the 11 fixed P1
   blockers (UART-003/004 production art, UART-005/006/007, URAC-011,
   UVEH-012, URAC-012, UPER-006/009/010). Do not update
   `docs/releases/LAST_VERIFIED_APK.md` or claim Device Verified without
   the full smoke checklist + owner approval.
# Experimental APK automation

GitHub Actions uses the repository-level secrets named `UNITY_LICENSE`, `UNITY_EMAIL`, and `UNITY_PASSWORD`. No secret values belong in this document, source code, or logs.

The experimental APK workflow runs automatically when `unity_game/**` changes are pushed to `feature/closure-integration-professional-pass`, and when PR #273 is opened, updated, or reopened. It remains available through **Actions → Unity Experimental APK → Run workflow**. The APK is experimental only; production build gates are unchanged.

After a successful run, open the run summary and use the **Download** link in the “Experimental APK” section. The summary also shows the APK SHA-256 and byte size. Artifacts are retained for 14 days.
