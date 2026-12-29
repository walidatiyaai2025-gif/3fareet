# 3Fareet AAA handling layer — merge notes

Original work for 3Fareet. No third-party game assets, names, UI or audio.

## What this folder is

`Scripts/Vehicle/Handling/` is a self-contained arcade-sim handling model
inside the existing `Afareet.Vehicle` assembly (no asmdef change needed —
Unity includes subfolders). Everything except `ArcadeHandlingAdapter` is
pure `System` math, EditMode-testable under
`Tests/EditMode/Vehicle/Handling/` (existing `Afareet.EditModeTests`
assembly already references `Afareet.Vehicle`).

| File | Responsibility |
| --- | --- |
| `HandlingMath.cs` | Clamp/lerp/exp-damp/dead-zone/expo helpers |
| `CarClassTuningProfile.cs` | Street/Sport/Super/Muscle/DriftTuned presets + catalog-stat scaling |
| `WeightTransferPolicy.cs` | Longitudinal/lateral load transfer, tyre load sensitivity, pitch/roll |
| `DriftModelPolicy.cs` | Drift entry/sustain/exit, counter-steer servo, spin guard, score |
| `HandbrakePolicy.cs` | Rear-lock engagement, decel, turn-in yaw kick |
| `NitroBoostPolicy.cs` | Tank, activation, force curve, FOV/shake/exhaust values |
| `AirbornePolicy.cs` | Air control, landing classification/retention |
| `ImpactClassificationPolicy.cs` | Scrape vs hard-scrape vs crash vs head-on |
| `SurfaceGripPolicy.cs` | Asphalt/wet/sand/gravel/boost/slippery, aquaplaning, blending |
| `DriveInputCurvePolicy.cs` | Touch/tilt/gamepad/keyboard conditioning |
| `HandlingStepPolicy.cs` | Composes all of the above into one physics step |
| `ArcadeHandlingAdapter.cs` | Thin MonoBehaviour bridge (observe by default) |

## Safe first merge (no gameplay change)

1. Add `ArcadeHandlingAdapter` to the player car prefab (or `AddComponent`
   next to `ArcadeCarController` in `CarFactory`). Leave
   `PhysicsAuthority` **off**.
2. Camera/post/VFX layers may read `FovDeltaDegrees`, `ShakeAmplitude`,
   `BodyRollDegrees`, `BodyPitchDegrees`, `ExhaustIntensity`,
   `SprayIntensity` and subscribe to `DriftEntered/Exited`,
   `NitroStarted/Ended`, `Landed`, `TookOff`, `ImpactClassified`.
3. Forward the two inputs the controller does not expose:
   `adapter.SetHandbrakeInput(held)` and `adapter.SetNitroInput(held)`
   from wherever touch buttons are polled (the same place that calls
   `ArcadeCarController.SetPlayerInput`).

## Full authority merge (gameplay change, needs device tuning)

In `ArcadeCarController.FixedUpdate`, once the adapter is on the car and
`PhysicsAuthority` is on, the controller's own force/yaw/grip block must
stand down or both systems drive at once. Exact merge point: gate the
section from `var tractionDrive = ...` through
`body.linearVelocity = transform.TransformDirection(localVelocity);`
(the final clamp) behind a new `handlingAdapter == null ||
!handlingAdapter.PhysicsAuthority` check, keeping input reading, stuck
recovery, drift-energy bookkeeping and trail emission as they are.
Alternatively delete that block and let the adapter own it; the adapter
already applies longitudinal acceleration, yaw and lateral-grip decay
and clamps to `EffectiveTopSpeedMetersPerSecond` /
`ReverseMaxSpeedMetersPerSecond`.

Also wire, at the same merge:

- `CarFactory` (or wherever the hero/rival car is built): call
  `adapter.Configure(CarClassTuningProfile.FromNormalizedStats(class,
  definition.TopSpeed, definition.Acceleration, definition.Handling,
  definition.Drift))` so catalog cars keep their identity.
- Race reset: call `adapter.ResetHandlingState()` next to
  `ArcadeCarController.ResetRaceTransientState()`.
- Wet stages/events: set `adapter.WetConditions = true` for rain; sand
  is automatic via the existing `ArcadeSurfaceKind.OffRoad` mapping.
- HUD: `adapter.NitroEnergy`, `adapter.DriftScore`, `adapter.IsDrifting`
  can replace/augment the spirit-policy values once authority is on.
  Until then both nitro models run in parallel (controller's is the one
  that moves the car; adapter's is presentation/events only) — do not
  display both.

## Tuning guidance

- Class character lives in `CarClassTuningProfile.ForClass`. Change one
  number at a time and re-run the EditMode tests; several tests pin
  relationships (Super faster than Street, DriftTuned holds bigger slip
  angles, Muscle brakes worse than Sport) rather than exact values.
- Drift feel: `DriftTargetSlipAngleDegrees`, `CounterSteerAuthority`,
  `DriftModelPolicy.BlendInPerSecond`.
- Nitro punch: `NitroForceMetersPerSecondSquared`,
  `NitroBoostPolicy.MaxFovDeltaDegrees` (camera layer may scale it).

## Honest limits

Written without a Unity compile or device run in this environment.
Structural checks only (brace balance, GUID uniqueness, diff check).
First Unity import must confirm: no compile errors, adapter observe-mode
values move sensibly in PlayMode, and authority mode is tuned on device
before it replaces the current controller forces.
