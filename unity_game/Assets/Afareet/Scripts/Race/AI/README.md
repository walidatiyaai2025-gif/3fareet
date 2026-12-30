# Afareet.Race.AI — AI opponents (AAA wave 2)

Original AI opponent system for 3Fareet. No third-party assets, names or
branding. Everything except `AiOpponentDriver` is pure C# (no UnityEngine)
and deterministic for a given seed, so behaviour is EditMode-testable.

## Files

| File | Responsibility |
| --- | --- |
| `AiMath.cs` | XZ vector + deterministic hash/clamp helpers. Laterals are metres right of travel direction. |
| `AiPersonality.cs` | Archetypes: Clean, Aggressive, Erratic, Defensive, LateBraker. Slot-cycled with seeded jitter. |
| `AiDifficulty.cs` | Tiers: Rookie, Club, Pro, Elite (pace offset, reaction, mistakes, rubber-band strength). |
| `StageAiProfile.cs` | Per-stage tuning for cairo_night / nile_corniche / downtown / giza / ring_road (mirrors StageRegistry pace/traffic + builder road widths). |
| `RacingLineBuilder.cs` | Outside-inside-outside racing line + curvature target speeds with braking pass, from any stage centreline. |
| `AiDecisionPolicy.cs` | Overtake / follow / block / traffic-avoidance decisions. |
| `AiMistakePolicy.cs` | Deterministic mistake scheduler (late brake, wide line, early throttle, wobble) + recovery/reset recommendation. |
| `AiRubberBandPolicy.cs` | Subtle, rate-limited rubber band; replaces (not stacks with) the RivalPacePolicy rubber term for brain-driven rivals. |
| `AiStartGridPolicy.cs` | Grid slot geometry, launch reaction/ramp, first-corner blend + caution. |
| `AiDriverBrain.cs` | Stateful composition: lateral rate limiting, one-move block + cooldown, throttle/brake/nitro/drift command. |
| `AiOpponentDriver.cs` | Thin MonoBehaviour adapter to ArcadeCarController.SetAiInput. |

## Merge points (WIRED in final integration)

1. **Bootstrap swap** — done: `AfareetBootstrap` creates
   `AiOpponentDriver` (never `AiRacer` on production rivals) with
   `Configure(waypoints, i, definition.Id,
   AiDifficulty.FromStageDifficulty(definition.Difficulty),
   definition.RivalPaceScale * mode.RivalPaceScale)` — StageRegistry x
   mode is the single pace source; `StageAiProfile` keeps geometry /
   traffic / mistake tuning only.
2. **Pace-gap feed** — done: `RaceDirector.FeedRivalPaceGaps` (4 Hz)
   calls `driver.SetPaceGapMeters(...)`; the brain's rubber band is the
   only one for driver cars (no RivalPacePolicy stacking). `AiRacer`
   lookups remain as legacy/test fallback only.
3. **Green light** — done: `ReleaseRacers` enables the driver and calls
   `NotifyGreenLight()`; `FreezeRacer` disables it and re-arms the grid
   hold (`ArmForGreenLight`) for restarts/results.
4. **Behind-gap for blocking** — done: the same feed computes the
   nearest chaser by race progress and calls
   `SetBehindGapMeters(gap, lateral)`; feeds expire after 1 s.
5. **Reset** — done: the feed polls `ConsumeResetRecommendation()`
   (latch + 6 s cooldown) into the new
   `RivalResetController.RequestReset()`; the driver resyncs navigation
   on `RivalReset`. The AI never teleports a car itself.
6. **Power-ups** — done: `BindPowerUpRuntime` /
   `EvaluateBoundPowerUpDecision` ported from `AiRacer` with identical
   signatures; `RaceDirector` binds/evaluates the driver first.
7. **Traffic classification**: default is "ArcadeCarController root =
   rival, other rigidbody = traffic". If traffic vehicles gain a marker
   component, set `AiOpponentDriver.ObstacleClassifier` accordingly.

## Tuning invariants (pinned by tests)

- Effective pace is always clamped to 0.70..0.97 (RivalPacePolicy ceiling):
  no tier, stage or rubber-band state matches a full-throttle player.
- Rubber band: 22 m deadband, max -5.5% / +7.5% at strength 1, drift
  limited to 0.02/s. Elite strength is 0.25 (nearly no help).
- Racing-line offsets never exceed usable half width (road half width
  minus 1.6 m edge margin); target speeds respect braking distance.
- Mistakes never start before 18 s, are bounded (<= ~2.2 s), and recover
  via a sine envelope. Clean/Elite rivals mistake rarely and small;
  Erratic/Rookie rivals mistake often and visibly.
- Blocking is one covering move (<= 2.5 s) with a 4 s cooldown — no weaving.

## Known limits

- Not yet Unity-compiled or device-tested (authored without a Unity
  editor); EditMode tests are written but must be run in Unity/CI.
- First-corner distance in the adapter is a 120 m default; per-stage
  values should come from the stage builders at merge time.
- Perception is a single forward sphere-cast (34 m) plus the
  RaceDirector behind-gap feed; no side sensing beyond clearances.
