# Module Ownership & Active Locks

**Owner:** Team Lead  
**قاعدة:** Role ownership للمراجعة، وActive Lock للحجز المؤقت فقط.

## Ownership map

| Module | Paths | Primary reviewer | Backup reviewer |
|---|---|---|---|
| Unity core/bootstrap | `unity_game/Assets/Afareet/Scripts/Core/` | Unity Tech Lead | Gameplay Lead |
| Vehicle physics | `unity_game/Assets/Afareet/Scripts/Vehicle/` | Gameplay Lead | Unity Tech Lead |
| Race & AI | `unity_game/Assets/Afareet/Scripts/Race/` | Gameplay Lead | AI Engineer |
| World/Track | `unity_game/Assets/Afareet/Scripts/World/`, `Assets/Scenes/` | Level Lead | Unity Tech Lead |
| Unity UI | `unity_game/Assets/Afareet/Scripts/UI/` | UI/UX Lead | Unity Tech Lead |
| Unity editor/build | `unity_game/Assets/Afareet/Editor/`, `ProjectSettings/`, `Packages/` | Unity Tech Lead | QA/Release Lead |
| 3D assets | `unity_game/Assets/Afareet/Art/`, `docs/assets/` | Art Director | Technical Artist |
| Branding | `assets/branding/`, `unity_game/Assets/Afareet/Branding/` | Art Director | UI/UX Lead |
| Flutter legacy | `lib/`, `test/`, root `assets/`, `tool/` | Flutter Maintainer | Unity Tech Lead |
| Project governance | `docs/`, `.github/` | Team Lead | Product Owner |
| Backend | future `backend/`, API contracts | Backend Lead | Unity Tech Lead |

## Active work board

Closure integration professional pass (2026-12-29, branch
`feature/closure-integration-professional-pass`, base
`agent/p1-remediation-convergence` @ `6d448456143ed987a45833158ff3979b6c868dc1`).
Twelve parallel slices were integrated locally by the Integrator; rows stay
until the PR merges, then are removed per the lock procedure. No slice is
Unity/device/APK-verified yet (see `docs/work/CODEX-REAL-DEVICE-HANDOFF.md`).

| Task ID | Owner | Paths | Status |
|---|---|---|---|
| U3D-ROAD-002 / U3D-WLD-002 | Muse Worker A | `Scripts/World/CairoSidewalkGutterPass.cs`, `Tests/EditMode/World/`, `tools/android/tests/test_cairo_sidewalk_gutter_contract.py` | IN REVIEW |
| U3D-CAM-001/002 | Muse Worker B | `Scripts/Vehicle/ChaseCamera*.cs`, `CameraObstructionPass.cs`, `CameraPresentationPulse.cs`, `CameraImpactAccessibilityPass.cs`, `Resources/Config/ChaseCameraConfig.asset` | IN REVIEW |
| U3D-VEH-001/002 | Muse Worker C | `Scripts/Vehicle/VehicleGroundingPresentation*.cs`, `CarFactory.cs`, `ArcadeCarConfig.cs` + asset, `ArcadeCarController.cs` (reset hooks) | IN REVIEW |
| URAC-002/003/004 | Muse Worker D | `Scripts/Race/OneLapRaceState.cs`, `RaceRanking.cs`, race EditMode tests | IN REVIEW |
| U3D-LGT-001/002/003 | Muse Worker E | `Scripts/Rendering/CairoNightLighting*.cs`, lit/atlas shaders, rendering tests | IN REVIEW |
| U3D-TRF-001/002 | Muse Worker F | `Scripts/Traffic/`, `Tests/EditMode/Traffic/`, traffic contract test | IN REVIEW |
| U3D-VFX-001/002/003 | Muse Worker G | `Scripts/Vehicle/PooledVehicleVfxPass.cs`, `VehicleVfxBudgetPolicy.cs`, VFX tests | IN REVIEW |
| U3D-UI-001/002 | Muse Worker H | `Scripts/UI/ProductionRaceHud.cs`, `ProductionRaceFlowOverlay.cs`, `PrototypeHud.cs`, `RaceHudLayoutPolicy.cs`, `RuntimeLocalization.cs` | IN REVIEW |
| UAUD-001/002/003 | Muse Worker I | `Scripts/Vehicle/Audio*.cs`, `VehicleEngineAudioPresentation.cs`, `VehicleDrivingSfxPresentation.cs`, `Scripts/Core/CairoMusicLifecycle.cs` | IN REVIEW |
| U3D-ASSET-001 (candidate only) | Muse Worker J | `docs/assets/*_candidate/`, `docs/assets/ASSET_KIT_CANDIDATE.md`, `tools/blender/*asset_kit*` | IN REVIEW |
| U3D-QA-001/002 | Muse Worker K | `Scripts/Core/Qa*.cs`, `Tests/EditMode/Qa/`, `tools/android/qa_evidence_check.py`, `docs/qa/QA_RUNTIME_DIAGNOSTICS.md` | IN REVIEW |
| POST-P1 profile/garage | Muse Worker L | `Scripts/Progression/PlayerProfile*.cs`, progression tests, profile contract test | IN REVIEW |
| Closure integration wiring | Muse Integrator | `Scripts/CareerRuntime/PlayerProfileStore.cs`, `Scripts/Core/AfareetBootstrap.cs`, `Scripts/Progression/CareerProgression.cs`, `CareerSaveCodec.cs`, asmdefs (Core/UI), `docs/work/CODEX-REAL-DEVICE-HANDOFF.md`, `docs/PROJECT_STATUS.md`, this file | IN REVIEW |
| Q1-TRACK-001 | Muse Q1 Coordinator + programmers | Q1-only: `Scripts/World/` track/dressing/stage surface files, `Scripts/Race/TrackBoundary*.cs`, Q1 EditMode/Python contract tests, `docs/qa/Q1_TRACK_SURFACE_AUDIT.md`, `docs/PROJECT_STATUS.md`, this file | IN REVIEW |
| Q2-HANDLING-001 | Muse Q2 programmers (9) | `Scripts/Vehicle/Handling/`, vehicle input/surface/collision/assists policies, `Scripts/Race/AI/` racing-line files, Q2 EditMode/Python tests | IN REVIEW |
| Q3-CAMERA-001 | Muse Q3 programmers (2) | `Scripts/Vehicle/ChaseCamera*.cs`, `Camera*Pass.cs`, camera config/asset, Q3 tests | IN REVIEW |
| Q4-GRAPHICS-001 | Muse Q4 programmers (4) | `Scripts/Rendering/`, PBR/materials, post/VFX passes + shader, Q4 tests | IN REVIEW |
| Q5-AUDIO-001 | Muse Q5 programmers (3) | `Scripts/Vehicle/*Audio*.cs`, `Sound*.cs`, `Haptics*.cs`, `Scripts/Core/*Music*`/`RaceAudioDirector.cs`, Q5 tests | IN REVIEW |
| Q6-PERF-001 | Muse Q6 programmers (2) | `Scripts/Rendering/*Quality*`/`DeviceTier*`/`DynamicResolution*`, instancing, QA diagnostics, HUD policy, Q6 tests | IN REVIEW |
| Q2-Q6 integration | Muse Coordinator | `Scripts/Vehicle/ArcadeCarController.cs`, `Scripts/Core/AfareetBootstrap.cs`, `QaRuntimeDiagnostics.cs`, config assets, `docs/qa/Q2_Q6_QUALITY_AUDIT.md`, `docs/PROJECT_STATUS.md`, this file | IN REVIEW |

Paths are under `unity_game/Assets/Afareet/` unless shown otherwise.
Shared-file coordination: `CarFactory.cs` (C + Integrator equipped/tag/light
edits), `ProductionRaceFlowOverlay.cs` (H + Integrator settings/garage),
`CairoMusicLifecycle.cs` (I + Integrator UI-click consumption) were edited
sequentially by the Integrator after slice completion, not concurrently.

### Reconciled legacy locks

The previous active-board rows dated `2026-08-13` (`agent/unity-3d-prototype` / PR #49) were reviewed by the Team Lead during DOC-P1-STATUS reconciliation and are **retired as active locks**. Their historical work is already represented by the later Unity convergence line and fixed U-P1 operational ledger; retaining them as live locks would falsely block current ownership decisions.

DOC-P1-STATUS / #269 was merged through PR #270 on 2026-08-29 and its temporary documentation lock is released.

Current convergence coordination lives in Issue #90 and PR #144. A convergence branch is not a blanket lock on every `unity_game/` path: any new source change still requires its own Task ID, human Owner and scoped Module Lock before modification.

## Lock procedure

1. أضف صفًا قبل تعديل الملفات.
2. لا تستخدم `TBD` كـOwner لمهمة `IN PROGRESS`.
3. إذا احتجت Path محجوزًا، اتفق مع Owner ودوّن Shared Lock أو قسّم Contract.
4. احذف الصف بعد الدمج، وانقل النتيجة إلى Task status/evidence.
5. Lock أقدم من 3 أيام بلا تحديث يراجعه Team Lead؛ لا يزال فعالًا حتى إلغائه صراحة.

## Release/evidence boundary

Module ownership does not grant authority to self-verify runtime, device, Visual Gate or publication evidence. `Built`, source-contract green, or static CI success remains distinct from `Device Verified` and from explicit release-owner approval.
