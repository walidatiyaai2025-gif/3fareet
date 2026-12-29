# عفاريت الأسفلت — Project Status Dashboard

**Document:** AFA-STATUS-001  
**Last updated:** 2026-12-29 (Asia/Kuwait)
**Overall status:** 🟡 **UNITY 3D SOURCE/CONTRACT CONVERGENCE ADVANCED — FINAL PRODUCTION ART + LICENSED UNITY + DEVICE/OWNER/RELEASE GATES BLOCKED**

> هذه هي الصفحة الأولى للفريق. أي PR يغيّر Task/Milestone/Blocker/Build/Asset يجب أن يحدّثها في نفس PR.
>
> **Operational authority:** Issue #90. Fixed U-P1 register: `IN REVIEW 54 | READY 0 | TODO 0 | BLOCKED 11 = 65`.
> `IN REVIEW` أو CI static/source success لا تعني `VERIFIED`.

## Executive snapshot

| Area | Status | Current reality |
|---|---|---|
| Product client | 🟢 Locked | Unity `6000.5.8f1` داخل `unity_game/`; Flutter/Flame legacy/reference only |
| Active convergence | 🟡 Draft | `agent/p1-remediation-convergence`; reconciliation source head `ad1532fe58df696c6a8e998bfbb2c4e5c2e78c5a`; PR #144 remains blocked from integration |
| Main integration | 🟡 Draft | PR #112 remains blocked from `main` while any P1 blocker remains |
| Source/contract CI | 🟢 Green | Android QA, Windows native candidate verifiers, P1 Production Art gate and observed post-P1 source/contracts are green on the current convergence line |
| Hosted Unity execution | 🔴 Credential blocked | Unity Production/Experimental static contracts pass, but license preflight has no configured Unity license/email/password/serial; Unity EditMode/PlayMode and hosted Android/Windows builds are skipped behind that gate |
| Licensed exact-SHA candidate | 🔴 Not executed on current head | The licensed-Windows workflow contract can pass on PR events while the actual exact-SHA Unity candidate job remains skipped until explicit supported execution |
| Core race/gameplay | 🟡 Source-complete / runtime-unverified | Race lifecycle, career/session, power-ups, input/recovery, AI and runtime hot-path hardening are integrated on convergence; final exact-candidate Unity/device proof still required |
| Hero production car | 🔴 BLOCKED | No acceptable externally-authored UART-003 production source has been promoted; generated/refinement candidates are explicitly non-production |
| Rival production cars | 🔴 BLOCKED | UART-004 requires acceptable external production package plus licensed prefab/runtime/owner proof |
| Cairo/world/landmarks/dressing | 🟡 Implemented / unverified | UART-005/006/007 source/runtime replacement paths and URAC-011 authored 24-control/72-segment layout exist; exact-candidate Player/device/owner proof is still blocked |
| Physical-device acceptance | 🔴 BLOCKED | UVEH-012, URAC-012 and UPER-006 require a new exact-candidate Android device evidence chain |
| Visual Gate | 🔴 BLOCKED | UPER-009 requires candidate-bound owner/Art Director acceptance |
| Publication | 🔴 BLOCKED | UPER-010 is the final explicit manual publication approval after all preceding gates |
| Last Verified Unity APK | 🔴 None | `releases/LAST_VERIFIED_APK.md` remains unchanged: no Unity APK has completed required real-device verification + manual publication preflight |
| Backend | 🔵 Deferred/Locked | Unity → HTTPS API → Laravel → MySQL; no direct DB |
| Closure integration pass | 🟡 Integrated locally / unverified | 12 professional-pass slices + wiring on `feature/closure-integration-professional-pass` (see below); NOT Unity/device/APK-verified, no Built/Verified claim |

## Current milestone — U-P1 Unity 3D Vertical Slice

**Gate target:** سباق 3D واحد كامل على Android به سيارة لاعب، 3 AI، Cairo premium look، Drift/Nitro، HUD/Touch، Audio، performance/device evidence، ثم owner/release approval على **نفس exact candidate**.

### Current engineering reality

The original prototype/blockout state is no longer an accurate description of the convergence branch. Subsequent focused work has materially closed source-level/runtime architecture, race flow, career persistence, player/AI power-ups, mobile input/recovery, authored Cairo layout/world paths, performance hot paths and fail-closed candidate/evidence tooling.

What remains is not a generic programming backlog. The fixed release boundary is now dominated by production-art intake and real execution/evidence:

1. acceptable external Hero and Rival production art;
2. licensed Unity staging/import on a clean exact convergence SHA;
3. licensed EditMode/PlayMode + exact Android ARM64 candidate build;
4. real Player proof of Hero/Rivals/Cairo/landmarks/dressing/layout;
5. physical-device driving/lap/performance evidence from 0/16;
6. owner/Art Director Visual Gate;
7. explicit final manual publication approval.

## Closure integration professional pass — 2026-12-29

Twelve parallel slices were integrated locally on
`feature/closure-integration-professional-pass` over the canonical base
`agent/p1-remediation-convergence` @ `6d448456143ed987a45833158ff3979b6c868dc1`
(123 slice files, zero textual conflicts), plus Integrator wiring:

- World/road: gutter/sidewalk vertical separation + foreground density
  (U3D-ROAD-002/U3D-WLD-002); night lighting hierarchy, practical-light
  budget and contact shadows (U3D-LGT-001/002/003); pooled ambient traffic
  and parked scale cues (U3D-TRF-001/002).
- Vehicle/gameplay: chase-camera rig/FOV/obstruction (U3D-CAM-001/002);
  wheel steer/spin + body grounding presentation (U3D-VEH-001/002); pooled
  tire smoke/skid/nitro/impact VFX with budget policy (U3D-VFX-001/002/003);
  checkpoint/lap/ranking hardening (URAC-002/003/004).
- UI/audio/systems: HUD de-duplication, layout and localization
  (U3D-UI-001/002); professional audio mix, persisted settings, ducking and
  pause truth (UAUD-001/002/003); player profile wallet/garage equip and
  idempotent career/race rewards (POST-P1 systems).
- Assets/QA: deterministic Cairo facade + hero detail **candidate** kit
  (U3D-ASSET-001, explicitly non-production, does not satisfy UART-003/004);
  runtime QA diagnostics + UPER-006 report writer + evidence checker
  (U3D-QA-001/002).
- Integrator wiring: profile/career PlayerPrefs load/save, race-results
  settlement (stars, first-clear + race rewards, unlock auto-equip),
  equipped vehicle into race spawn, per-node best-stars replay fix
  (save-compatible), pause-panel audio sliders/mute/garage equip/wallet,
  countdown/finish/UI-click audio call sites, Player tag for QA heartbeat,
  parked-car/planter/lighting-budget cross-slice fixes.

**Truth boundary:** this pass is source-integrated and Python/static
contract-tested only. It has **not** been compiled in Unity, has **not**
run EditMode/PlayMode tests, and has **not** been built or run on a real
device. Artifact status is therefore neither `Built` nor `Device Verified`,
and none of the 11 fixed P1 blockers above is closed by this pass. The only
remaining work is the real-device execution chain in
[`work/CODEX-REAL-DEVICE-HANDOFF.md`](work/CODEX-REAL-DEVICE-HANDOFF.md).

## Gate Q1 track surface — 2026-12-29 (Q1-TRACK-001)

Owner quality-first directive: gates Q1-Q6 in order, no modes/extra
features before each gate passes with owner-judged real-device video.
This run implemented **Q1 only** on
`feature/Q1-TRACK-001-track-surface-quality` (base
`feature/closure-integration-professional-pass` @ `c9fb217`): 14 m
drivable (Ring Road 18 m), 2.5 m non-collidable shoulder, guardrail inner
face 9.5 m (Ring Road 11.5 m), zero collidable props in the corridor,
exact-face colliders, authored-layout corner radius 5.78 -> 15.00 m.
Evidence: `docs/qa/Q1_TRACK_SURFACE_AUDIT.md` +
`tools/android/tests/test_q1_track_surface_contract.py` (17/17; targeted
Q1 Python contracts 87/87; full discovery failures are pre-existing on
base). **Truth boundary:** no Unity 6000.5.8f1 compile, no EditMode run,
no APK built, no device video yet — Q1 is **not passed**, artifact status
is neither `Built` nor `Device Verified`, Last Verified pointer unchanged,
Q2-Q6 code later started in parallel under explicit owner override
(see below); Q1 acceptance still requires the owner device video.

## Gates Q2-Q6 code (parallel, owner override) — 2026-12-29

Owner explicitly overrode gate sequencing **for code only**: Q2-Q6 code
was implemented in parallel before the Q1 device video, on
`feature/Q2-Q6-quality-parallel` stacked on the Q1 branch (20
programmers, disjoint ownership; Q2 handling/AI, Q3 camera, Q4
graphics, Q5 audio/haptics, Q6 performance). Evidence:
`docs/qa/Q2_Q6_QUALITY_AUDIT.md` + 133 new Python contract tests.
**Truth boundary:** gate acceptance is unchanged — Q1->Q6 PASS in
order only by owner-judged real-device video. No Unity compile,
EditMode run, APK, or device session yet; artifact status is neither
`Built` nor `Device Verified`, Last Verified pointer unchanged, and
modes/features (§6/§8/§9/§17) remain forbidden until all gates PASS.

## Fixed P1 blockers — 11

| ID | Blocker | Closure evidence required |
|---|---|---|
| UART-003 | Hero production model | Acceptable external production source + licensed binding/render proof |
| UART-004 | Rival production package | Acceptable external package + licensed prefab/runtime/owner proof |
| UART-005 | Cairo street kit runtime acceptance | Licensed runtime/device/owner proof |
| UART-006 | Cairo landmarks runtime acceptance | Licensed landmark runtime/device/owner proof |
| UART-007 | Track dressing runtime acceptance | Licensed dressing runtime/device/owner proof |
| URAC-011 | Authored Cairo vertical-slice layout acceptance | Exact-candidate runtime/device/owner proof |
| UVEH-012 | Driving feel | Physical-device human acceptance on exact candidate |
| URAC-012 | Race lifecycle | Physical-device lap/results/restart verification |
| UPER-006 | Android performance | Exact-candidate smoke/profiler/performance matrix |
| UPER-009 | Visual Gate | Owner/Art Director approval of exact candidate evidence |
| UPER-010 | Publication | Final manual release-owner approval after all gates |

## CI / build truth

### Current convergence line

Source/static validation is healthy. On the current convergence head at reconciliation:

- Android QA Tools: success.
- Windows Native Candidate Verifiers: success.
- P1 Production Art Gate: success.
- Post-P1 career/power-up/vehicle/source contracts observed for the head: success.
- Unity Production CI static contract: success.
- Unity Experimental APK static contract: success.

### What is **not** proven

Hosted Unity license preflight currently fails because the repository Actions environment has no configured Unity credential set. Therefore hosted Unity tests and player builds behind that preflight are skipped. A green static workflow contract is not a licensed Unity run.

Historical experimental APKs and locally licensed checkpoints remain useful engineering evidence only. They cannot be reused as the first `Last Verified Unity APK`, because they are not the final exact candidate and did not complete the required physical-device/manual publication chain.

## Production-art truth

- Generated/procedural/refinement Hero assets are allowed only in their explicit non-production lanes.
- They cannot satisfy UART-003 or UPER-009 by relabelling.
- No acceptable production Hero source has been promoted on the current convergence line.
- UART-004 also remains blocked on acceptable external production source/package plus licensed binding/runtime/owner proof.
- Cairo street/landmark/dressing/layout remediation is implemented but remains unverified until the same production candidate proves it in Player/device evidence.

## Release truth

**Status:** 🔴 **NO UNITY DEVICE-VERIFIED RELEASE APK YET**

Authoritative pointer: [`releases/LAST_VERIFIED_APK.md`](releases/LAST_VERIFIED_APK.md).

Do not:

- rename an experimental/candidate APK to “Verified”;
- reuse evidence from a rejected or different SHA/APK;
- treat source/static CI as runtime proof;
- publish/tag/update Last Verified while any of the 11 blockers remains.

## Team entry points

- [Operational U-P1 ledger — Issue #90](https://github.com/walidatiyaai2025-gif/3fareet/issues/90)
- [Current convergence — PR #144](https://github.com/walidatiyaai2025-gif/3fareet/pull/144)
- [Main-target integration — PR #112](https://github.com/walidatiyaai2025-gif/3fareet/pull/112)
- [New contributor onboarding](ONBOARDING.md)
- [Team workflow and DoD](TEAM_WORKFLOW.md)
- [Module ownership and locks](MODULE_OWNERSHIP.md)
- [Active Unity task register](tasks/06-UNITY-3D-MIGRATION.md)
- [Release policy](RELEASE_POLICY.md)
- [Last Verified Unity APK](releases/LAST_VERIFIED_APK.md)

## Historical Flutter evidence

Flutter engineering remains historical/reference evidence only. It is not Unity product completion and must not be used to satisfy Unity P1 runtime/release gates.

## Source of truth hierarchy

1. **Issue #90** — live operational fixed-65 ledger and blocker state.
2. **`docs/releases/LAST_VERIFIED_APK.md`** — sole Verified Unity APK pointer.
3. **PR #144 / active convergence branch** — current implementation line.
4. **This dashboard + `tasks/06-UNITY-3D-MIGRATION.md`** — repository-facing status mirrors and must be kept reconciled.
5. Task-specific PR/evidence artifacts — implementation/evidence detail.

---

**Owner:** Team Lead / Project Manager  
**Update rule:** تحديث الحالة جزء من Definition of Done لنفس الـPR. No false completion claims.
