# Q2–Q6 Quality Audit — 3Fareet / عفاريت الأسفلت

**Date:** 2026-12-29 · **Branch:** `feature/Q2-Q6-quality-parallel` (stacked on
Q1 `feature/Q1-TRACK-001-track-surface-quality`, Draft PR #274)
**Tasks:** Q2-HANDLING-001, Q3-CAMERA-001, Q4-GRAPHICS-001,
Q5-AUDIO-001, Q6-PERF-001 · **Programmers:** 20 parallel slices with
disjoint file ownership + coordinator integration.

> **Owner override (2026-12-29):** Q2–Q6 *code* was explicitly authorised
> in parallel before the Q1 real-device video. Gate **acceptance** is
> unchanged: Q1→Q6 pass in order only by owner-judged real-device video.
> Nothing here is `Built` or `Device Verified`; no Unity 6000.5.8f1
> compile, EditMode run, APK, or device session exists for this branch
> yet. No modes/career/multiplayer/monetization (§6/§8/§9/§17) were
> started; they remain forbidden until Q1–Q6 all PASS.

## Q2 — Car feel (§3) + AI lines (§7)

Already present: weight-transfer physics, drift phase machine, nitro
force, collision slide, assists traction limiter, baked racing line.
Gaps closed: sensitivity + all-device speed-sensitive steering + fast
return-to-centre + NaN fail-safe input; negative corner-load bug,
tyre grip curve with residual floor, combined-slip friction circle,
gross-over-input spin severity, suspension travel/bump-stop/sag,
soft-clamp body roll/pitch + asymmetric settle; Hyper class (appended,
no renumbering), per-class powertrain table, RPM/gear/shift model with
torque cut + kick, launch/burnout, brake-reverse transition, ABS on
low grip, braking-distance model; drift initiation from grip
(handbrake/brake-tap/sharp-steer flick), score chain banking +
multiplier, sweet-spot scrub, tank-slapper recovery; surfaces
Shoulder/Dirt first-class (Q1 shoulder no longer sand-bog), wet
patches, per-surface sound/vibration/spray hooks, name-classification
ordering bug; nitro signed-forward gate, force taper, clean-racing +
drafting/slipstream + anti-farm near-miss meter sources, audio/streak
hooks, drive-modifier nitro axis; scrape retention inside 5–10% band,
time-based scrape bleed, scrape spark hook (wired to VFX), car-car
relative impulse + anti-interpenetration + anti-flip, traffic
forgiveness, flip auto-recovery at 2 s, wrong-way hook; persisted
driver assists (steering/brake/traction levels/auto-accelerate/
sensitivities) wired into the legacy controller; AI line spacing
independence, lateral-slope limit, duplicate-waypoint handling, Q1
width caps (never plans onto shoulder), shared corner-speed budget.

## Q3 — Camera & speed sensation (§4)

Already present: chase rig, pull-back, obstruction sphere-cast, trauma
shake, speed lines. Gaps closed: Chase Near/Far + Hood/Bumper views
(persisted, C-key/HUD-ready, no photo mode), critically-damped follow
with velocity feedforward (~0 steady-state lag vs ~6.9 m), corner
look-ahead from steering + lateral velocity, drift lateral offset,
FOV ladder 62→76 high-speed / 78 nitro at 173 kph reference with a
single composed 78° ceiling across all passes, gantry-height config
validation, reduced-motion leaks closed (flashes/pulse/trauma),
subtler shake caps, obstruction skips attached views and rival cars,
stale hero bindings fixed. Radial blur landed in Q4 post (nitro-only,
RM-gated).

## Q4 — Graphics polish (§10), hero track+car

Already present: night lighting hierarchy, PBR sets, ACES/teal-gold
post, pooled VFX. Gaps closed: fog = sky horizon band (seam removed),
single atmosphere owner per stage (`SetStageId` wired in bootstrap),
corridor-tuned shadow cascades/bias, procedural reflection cubemap
(probes were a fake tier claim), alloc-free practical-light budget,
slope-aligned tier-scaled contact shadows; PBR/named-material
cache-key collisions fixed, Metal + NeonStrip surfaces (append-only),
emissive edge-strip material, building-glass lit windows, seamless
periodic noise, uneven roughness, emission-map tiling, clearcoat
hooks (inert until `Afareet/Pbr` declares the lobe); chromatic
aberration now nitro/impact-only (was constant), bloom capped,
vignette capped, radial blur added, planar-reflection fallback bug
fixed, single post owner hardened; VFX dust/heat-shimmer/speed-streak
systems inside the same per-car cap (Low 116 / Mid 278 / High 444),
burnout/brake smoke, flame over-emission fixed, tangential scrape
sparks, zero-alloc hot paths. Candidate/generated art remains
candidate — UART-003/004 production-art blockers are unchanged.

## Q5 — Audio & haptics (§11)

Already present: 6-layer RPM engine, skid/nitro/scrape/crash SFX,
67-clip original-synthesis bank, music ducking, haptics patterns.
Gaps closed: per-class engine voices incl. Hyper, up/down shift model
with cooldown, stale-edge sync after pause/cull, airborne skid gate,
tangential scrape, culled-rival voice budget, nitro burst re-arm;
SoundBank loop-intent pause semantics, pool rebuild/voice budget,
NaN-safe pitch/gain layering, named ids for all 67 clips, layered
(non-beep) synth fallbacks built lazily only on real clip miss,
invalid countdown/UI ids silent instead of placeholder beeps; horn
lane/distance/closing gates + duck, near-miss phase gating, haptics
NaN-silence, explicit Off/Low/Medium/High tiers, player-only relay,
normal-component crash haptic. **VIBRATE permission cannot be verified
from source** (no AndroidManifest in repo; Unity generates it) — must
be checked in the built APK merged manifest.

## Q6 — Performance (§14)

Already present: real tier switching, auto-detect + persisted manual
tier, instancing, QA diagnostics. Gaps closed: texture mipmap limit
per tier, >50 ms hitch guard with 2.5 s warm-up, thermal policy
(Android thermal status, 5 s poll) + per-tier memory budget ceilings
(budgets to measure, not measured), FPS policy enforced
(Low 30 / Mid·High·Ultra 60, override is a cap never a raise),
honest-tier monotonicity validation (≥4 axes differ per step),
auto-detect holes (Xclipse/PowerVR/graphics-memory floor), Ultra no
longer collapses to High in the bridge, late-spawn camera handling;
instancing group-key/camera caching/bounds cull, QA percentile
single-sort, 10-minute session policy + memory verdicts, baseline
capture warm-up/percentiles/self-disable, overlay text caching,
HUD RTL mirroring + contrast/readability policy, QA frame ring
buffer (O(1)/frame, 36000 samples = 10 min @ 60 FPS). Q4 visuals were
not gutted; tiers shed honestly.

## Tests (exact)

- New Q2–Q6 Python contracts: **133/133 pass**
  (`test_q2_*`, `test_q3_*`, `test_q4_*`, `test_q5_*`, `test_q6_*`).
- Stale contracts updated to the new truth and passing: VFX budget
  (13-arg rows, 460 cap), Cairo night lighting (4 budgets/Ultra),
  racing-line hot path, ground-surface sensor, drive modifiers,
  Q5 engine voice (6 classes).
- Full `tools/android/tests` discovery after stale-test fixes:
  **684 tests, 7 failures, 0 errors, 19 skipped** — all 7 pre-existing
  on the Q1 base (mobile-drive ×4, UVEH-012 ×2, UART-004 ×1); no new
  failures introduced by Q2–Q6.
- 20 new EditMode test files written, **not executed** (no Unity /
  dotnet on this machine). `git diff --check` clean, no duplicate
  GUIDs, brace balance clean. C# compile is unverified — first
  licensed Unity 6000.5.8f1 compile + EditMode run is a hard
  prerequisite for any device build.

## Owner acceptance sequence (in order, real device)

1. **Q1** — uncut full-lap drive-through per Q1 audit; PASS/FAIL.
2. **Q2** — owner drives: launch/burnout, gears, braking distances,
   drift tightest corner (faster than grip), counter-steer recovery,
   nitro + meter sources, wall scrape slide, car-car shove, flip/
   stuck recovery, assists on/off, surfaces incl. Q1 shoulder.
3. **Q3** — Near/Far/Hood/Bumper, FOV/pull-back at top speed + nitro,
   corner look-ahead, drift offset, occlusion, shake subtlety,
   reduced-motion on/off; no sickness/occlusion.
4. **Q4** — hero track+car side-by-side vs current build: lighting,
   PBR/wet patches, post (bloom/CA/radial blur restraint), VFX
   density per tier; no default-Unity look.
5. **Q5** — engine per class + shifts, skid/drift, nitro, scrape,
   near-miss, horn, countdown, UI, music ducking; haptics
   rumble/scrape/nitro/landing/countdown; merged-manifest VIBRATE.
6. **Q6** — 10-minute sessions, mid device 60 FPS High / low device
   stable 30 floor, no frame >50 ms after warm-up, memory/thermal
   per tier at Q4 quality.

Only after Q1–Q6 PASS: modes/career/progression/multiplayer/
monetization (§6/§8/§9/§17). Until then they stay forbidden.
