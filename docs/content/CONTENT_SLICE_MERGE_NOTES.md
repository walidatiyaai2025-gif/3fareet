# Content Slice — Merge Notes & Playable-Loop Audit

Base: `b329375`. All new code lives in
`unity_game/Assets/Afareet/Scripts/UI/Content/` (namespace
`Afareet.UI.Content`, inside the existing `Afareet.UI` assembly — no new
asmdef). Tests: `Tests/EditMode/UI/ContentSliceTests.cs` (existing
`Afareet.UiFlowEditModeTests` assembly).

## What was added (new files only, unless listed under Hooks)

- `ContentLocalization.cs` — AR/EN string table for this slice, kept
  separate from `RuntimeLocalization` so HUD-worker edits there cannot
  conflict. Locale truth stays `RuntimeLocalization`. Parity is
  EditMode-tested (same keys, none blank).
- `ControlSettings.cs` — steering mode (Hybrid/TouchOnly/TiltOnly),
  touch/tilt sensitivity (0.5–1.5), steering-buttons toggle. Defaults
  reproduce pre-settings behaviour exactly.
- `Tutorial.cs` — pure step machine (steer → nitro → drift → checkpoint,
  14s per-step timeout, skip) + persistence (first race only, Settings
  replay is one-shot).
- `Achievements.cs` — 14 original achievements, lifetime stats, pure
  evaluation (idempotent), versioned codec, PlayerPrefs store + toast
  queue.
- `Leaderboards.cs` — top-10 local boards per stage+mode (time ascending,
  drift score descending), name sanitization, codec, player-name store,
  last-result snapshot for results UI.
- `RaceContentTracker.cs` — per-race glue: tutorial prompt card, stat
  collection (drift seconds, nitro uses, near misses via the existing
  `PostFxPolicy.IsNearMiss`, hard-impact heuristic for clean race), and
  one-time results settlement (achievements + leaderboard + toasts)
  0.6s after `ResultsReady` so bootstrap settlement (position/cups) is
  final regardless of subscription order.
- `AchievementToastOverlay.cs` — self-installing toast card (sorting 160),
  drains the achievement queue + generic messages, reduced-motion aware.
- `ContentScreensOverlay.cs` — Settings / Achievements / Leaderboards /
  Credits (sorting 120). Every control binds a real store and applies
  live: `QualitySettingsService`, `AudioSettings`, `HapticsSettings`,
  `ControlSettings`, `RuntimeLocalization`,
  `CameraImpactAccessibilityPass.SetReducedMotion`, `TutorialStore`,
  `LeaderboardStore`. Player-name entry uses an on-screen keyboard (no
  soft-keyboard dependency); Latin/digit names via the pad, an existing
  Arabic name is preserved until edited.
- `docs/store/STORE_ASSETS.md` — icon/screenshot/feature-graphic
  checklist, AR/EN listing drafts, privacy notes. Docs only.

## Hooks into existing files (the only edits outside new files)

1. `UI/Menu/MainMenuOverlay.cs` (+24 lines): `using Afareet.UI.Content;`
   and a bottom row of four buttons on Home (Settings / Achievements /
   Leaderboards / Credits) at y=-216. Each hides the menu, shows the
   content screen, and re-shows the menu on close.
2. `Core/AfareetBootstrap.cs` (+10 lines): tracker field, one
   `Configure(...)` call after HUD creation in `BuildRace`, one
   `Teardown()` call in `TeardownRace`, plus the results dead-end fix
   below.
3. `UI/PrototypeHud.cs` (4 small hunks, **polish/HUD merge point**):
   - `ApplyMotionControls`: early-out when
     `!ControlSettings.TiltSteeringAllowed` (TouchOnly).
   - tilt steer target scaled by `ControlSettings.TiltSensitivity`.
   - steer buttons drawn only when `ControlSettings.SteeringButtonsVisible`.
   - touch steer scaled by `ControlSettings.TouchSensitivity`, gated by
     the same visibility flag.
   If the polish worker rewrites the HUD, re-apply these four reads of
   `ControlSettings`; nothing else in this slice touches HUD/camera.

## Merge points offered to polish (optional, not required)

- Results panel can show rank/personal-best from
  `LeaderboardStore.LastRank` / `LastWasPersonalBest` (set ~0.6s after
  results; poll or read on panel refresh). Until then the rank is shown
  as a toast, so the feature is complete without the HUD edit.
- Pause menu could deep-link `ContentScreensOverlay.Show(Settings, …)`;
  settings are currently reachable from the main menu only.
- Tutorial prompt card (sorting 135) and toasts (160) sit above the race
  flow overlay; if polish reorders canvas sorting, keep toasts on top.

## Playable-loop regression audit (code-level; no device run)

Traced: boot → splash → main menu → (modes/cups/garage/paint/daily) →
stage select → loading → ready/countdown → racing → pause
(resume/restart/stages/mute/vehicle/haptics/quality/handling) → results
(restart/stages) → stage select close → main menu; settings persistence
for every store above; restart from pause/results/countdown.

Findings:

1. **Fixed (dead end):** after finishing a race, going Results → Stages →
   close → main menu → RACE → re-picking the *same* stage with the same
   mode/garage/paint hit `OnStageChosen`'s "already built" early return
   and dropped the player back onto the stale results panel instead of a
   fresh race. The early return now also requires
   `race.Phase != RaceRoundPhase.Results`. (Mid-race pause → stages →
   same stage still returns to the paused race, as intended.)
2. **OK:** pause → stages → close returns to the still-paused race
   (pause panel re-shows; `OnStageSelectClosed` only opens the menu when
   there is no race or phase is Results).
3. **OK:** stage-build failure falls back to stage 1 or the main menu;
   `loadingStage` is always cleared, so later stage choices are not
   swallowed.
4. **OK:** restart from pause/results/countdown unpauses and re-grids
   (`RaceDirector.RestartRace`); aborted runs settle nothing. The
   content tracker resets its stats when phase leaves Results, so a
   restarted race can settle achievements/leaderboard again — exactly
   once per finish.
5. **OK:** cup/daily races bypass the same-stage early return and settle
   through the same `ResultsReady` path; tracker reads final position
   from the published results summary (solo/elimination-safe).
6. **Reported, not fixed (outside content scope):** the pre-race ready
   screen and touch row are still `PrototypeHud` IMGUI with hardcoded
   English strings ("HOLD PHONE COMFORTABLY, THEN START", "HYBRID DRIVE
   • TILT + TOUCH") — polish/HUD scope; Arabic players see English
   there. Also `MainMenuOverlay.Show()` always resets to Home, so
   returning from a content screen loses the previous menu sub-screen
   (acceptable, noted).
7. **Settings persistence:** audio/haptics/quality/locale/reduced-motion
   stores already persisted; new control/tutorial/achievement/
   leaderboard/name state persists via PlayerPrefs with versioned keys
   and fail-soft codecs (corrupt data → empty state, never a crash).

## Honest limits

- Not Unity-compiled or device-verified in this environment; structural
  checks only (Roslyn stub compile, GUID uniqueness, localization
  parity, layout arithmetic). First device pass must check: tutorial
  prompt vs touch-row overlap on small screens, slider drag feel,
  toast timing over the results panel, Arabic text shaping in the new
  screens (same legacy-font path as the existing menu).
- Clean-race detection is a conservative speed-collapse heuristic (no
  collision callback reaches this layer); it only gates one achievement.
- Leaderboards/achievements are local-only by design; no account or
  network component exists.
- Name pad is Latin/digits; Arabic names can be kept but not typed yet.
