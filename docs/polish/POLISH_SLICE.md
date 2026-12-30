# 3Fareet polish slice (local, unmerged)

Base: `b329375`. All work is **new files only** — no existing file was
edited, so merging against the content worker (settings/tutorial) and the
integration head should be conflict-free. Every pass self-installs via
`RuntimeInitializeOnLoadMethod`, following the existing
`HeadlightGlowPass` / `CrashResponsePass` / `ProductionRaceHud` pattern.

## What was already there (reused, not duplicated)

- `CameraFeelPass` (960): trauma shake, nitro FOV punch, landing thump,
  near-miss pulse. Polish adds drift offset / speed kick / landing dip /
  directional whoosh + crash jolt at order 965, before obstruction (1000).
- `HeadlightGlowPass`: volumetric cones + glow + wet streak. Polish adds
  the road light pool + damage flicker.
- `RaceStartPulse`: countdown flash + haptics. Polish adds the physical
  3-2-1-GO lamps + beep pitch on the same `RaceDirector.CountdownText`
  edge (haptics stay single-sourced in RaceStartPulse).
- `ProductionRaceHud`: position/time/speed/spirit/wrong-way banner.
  Polish layers beside it (canvas sorting 55 vs HUD 50, flow 80):
  speedometer, minimap, nameplates, pop/split, wrong-way frame.
- `ProductionRaceFlowOverlay`: results panel. Polish finish beat
  (sorting 85) adds slow-mo/confetti/entrance banner above it.

## Files

Vehicle assembly (`Scripts/Vehicle/Polish/`, namespace `Afareet.Vehicle.Polish`):

- `PolishCameraPolicy.cs` — pure camera math (FOV kick, drift yaw/lateral,
  landing dip, whoosh, crash kick; all zero under reduced motion).
- `ChaseCameraPolishPass.cs` — installer + pass (order 965).
- `VehicleDamagePolicy.cs` — pure damage accumulation + visual readouts +
  per-stage headlight pool strength.
- `VehicleDamagePass.cs` — per-car smoke/scratches/paint darkening +
  headlight road pool; `VehicleDamageVisual.Repair()` public hook;
  auto-repair on restart teleport (>25 m jump).

UI assembly (`Scripts/UI/Polish/`, namespace `Afareet.UI.Polish`):

- `PolishHudPolicy.cs` — pure HUD math + layout rects/guards.
- `PolishUiKit.cs` — canvas/label/image helpers, procedural disc/ring sprites.
- `RacePolishHud.cs` — gauge/RPM/nitro, position pop, checkpoint split,
  wrong-way frame, start lights, minimap, rival nameplates.
- `RaceFinishPolish.cs` — finish slow-mo/confetti/results entrance.

Tests: `Tests/EditMode/Vehicle/PolishCameraDamagePolicyTests.cs`,
`Tests/EditMode/UI/PolishHudPolicyTests.cs` (pure policies only).

## Merge points vs content worker (settings / tutorial)

1. **Reduced motion**: polish reads the existing shared PlayerPrefs key
   `afareet.camera.reduced_motion` (same as CameraFeelPass/PostFx). If
   settings adds a toggle, point it at that key — no polish change needed.
   If settings introduces a different key/service, swap the three
   `ReducedMotion` getters (ChaseCameraPolishPass, RacePolishHud,
   RaceFinishPolish).
2. **Tutorial overlays**: polish canvases sort at 55 (HUD) and 85
   (finish). Tutorial prompts should sort above 85 or hide during
   Countdown; start lights occupy centre-top (y 510–574 reference).
3. **Settings for HUD elements** (minimap/nameplates on/off): gate in
   `RacePolishHud.Update` visibility block; widgets are independent
   roots (`minimapRoot`, nameplates list) so toggles are one-liners.
4. **Repair hook**: if content/integration adds an explicit restart
   event, call `VehicleDamageVisual.Repair()` on each car; the teleport
   heuristic already covers grid resets meanwhile.
5. **Rival names**: `PolishHudPolicy.RivalName` (original EN/AR names by
   grid slot). If career/content adds named rivals, feed that name into
   `SyncNameplates` instead of the slot table.
6. **Stage id**: minimap label + headlight pool read
   `AfareetPostFxPass.CurrentStageId`; route polyline is discovered from
   live `Waypoint NN` objects, so new stages work with no polish change.
7. **Finish slow-mo** writes `Time.timeScale` only during its 0.9 s
   Results window and force-restores on phase change/pause/destroy.
   If a future system also owns timeScale at Results, arbitrate there.

## Honest limits

- Not Unity-compiled and not device-verified in this environment (no
  Unity/dotnet available); structural checks only: brace/paren balance,
  GUID uniqueness across all `.meta`, API cross-check against existing
  code/stubs, layout-overlap policy test logic.
- Gauge arc fill orientation (Radial360 origin + 135° rotation) and
  nameplate safe-area offset need a visual check on device.
- Paint darkening re-asserts property blocks at 2 Hz while damaged; a
  pass that also writes `_Color` blocks on body renderers could fight it.
- Damage repair-on-restart is a teleport heuristic until an explicit
  restart event exists.
