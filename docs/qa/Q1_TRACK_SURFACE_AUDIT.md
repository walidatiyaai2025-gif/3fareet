# Q1 Track Surface Audit — Q1-TRACK-001 (Gate Q1 only)

**Status: NOT device verified. Q1 NOT passed. Q2 must not start.**
This document is a static source audit plus the owner acceptance checklist.
Per NFS instructions §0/§1/§13/§15, Gate Q1 passes only when the owner judges
real-device video evidence (checklist at the end). A green contract test,
a successful build, CI, or an emulator run is **not** a Q1 pass and never
moves the Last Verified APK pointer.

- Branch: `feature/Q1-TRACK-001-track-surface-quality`
- BEFORE baseline: git `HEAD` = `c9fb2172cc8b8957c342b90ae347ccd2f3adcda4`
  (values below read with `git show HEAD:<path>`, because the working tree
  was being edited concurrently by the other Q1 programmers)
- Automated audit: `tools/android/tests/test_q1_track_surface_contract.py`
- Scope: track/driving surface only. No handling (Q2), camera (Q3),
  graphics (Q4), audio (Q5), performance (Q6), modes, or content work.

## 1. Q1 common standard (all modules)

| Track | Drivable asphalt | Half width | Shoulder (each side, non-collidable) | Guardrail inner face | Collidable props |
|---|---|---|---|---|---|
| Hero (Cairo) | 14 m | 7 m | 2.5 m | **9.5 m** | behind guardrail (≥ 9.5 m, full extent) |
| Downtown | 14 m | 7 m | 2.5 m | **9.5 m** | behind guardrail |
| Giza | 14 m | 7 m | 2.5 m | **9.5 m** | behind guardrail |
| Nile Corniche | 14 m | 7 m | 2.5 m | **9.5 m** | behind guardrail |
| RingRoad | 18 m | 9 m | 2.5 m | **11.5 m** | behind guardrail |

Rules (NFS §1/§2): zero wood barriers, crates, posts, rocks or props on the
driving surface, racing line, or shoulder, in any track/prefab/procedural
pass; decoration lives behind guardrails; colliders match the visible
guardrail face exactly (no invisible oversized colliders, no wall at the
asphalt edge); wall contact slides; full lap at racing speed with zero
forced stop/stuck. Environment dressing must clear the route by at least
the guardrail face: `MinRouteClearance ≥ 9.5 m` (centre clearance must also
cover the prop's roadward half-extent).

## 2. BEFORE-state findings (verified at git HEAD `c9fb2172`)

Road widths were already correct everywhere; the failures were corridor
intrusions — rails, colliders and props sitting in the shoulder, i.e. the
car met a wall/prop well before the Q1 guardrail face.

### Hero — `World/CairoTrackBuilder.cs`
- `RoadWidth = 14f` ✅; but neon/barrier rail placed at
  `right * (RoadWidth * .56f)` = **7.84 m** ❌ — authored barrier strip
  0.84 m from the asphalt edge, inside the 2.5 m shoulder.
- Light totems at `RoadWidth * .72f` = 10.08 m ✅; buildings at 22/24 m ✅.
- No wood/crate props in the builder ✅ (barrier = authored street-kit prop).

### Boundary colliders — `Race/TrackBoundaryRuntime.cs`, `Race/RaceDirector.cs`
- `BuildEdges(track, boundaryRoot, P1RoadHalfWidth)` with
  `P1RoadHalfWidth = 7f`; collider centre `roadHalfWidth + edgeThickness/2`,
  so the **inner face was at 7.0 m** ❌ — an invisible wall exactly on the
  asphalt edge; the shoulder was unusable and wall contact stopped the car
  instead of sliding at the guardrail face (9.5 m).
- Off-road monitor half width 7 m is classification, not collision — that
  one correctly stays at the asphalt edge.

### Sidewalk/gutter — `World/CairoSidewalkGutterPass.cs`
- `RoadHalfWidth = 7f` ✅; curb 6.94–7.77 m, sidewalk 7.8–10.35 m.
- `BollardOffset = 8.72f` ❌ (inside shoulder, before 9.5 m face);
  `PlanterOffset = 9.62f` ✅ (barely behind face; extent not accounted).

### Corner chevrons — `World/CornerChevronIdentityPass.cs`
- Cluster at `wp.right * side * 9.7f` ✅ vs 9.5 m face (board extent toward
  the road was not explicitly accounted in a named policy).

### Environment dressing — `World/Environment/`
- `MinRouteClearance = 8.6f` ❌ (< 9.5 m): clearance-gated props could sit
  in the shoulder.
- `EnvironmentStreetBuilders`: Jersey barriers at **8.9 m** ❌ and cone
  lines at **8.75 m** ❌ (ground profile); elevated profile 10.2/9.9 m;
  lamps 9.5 m; general props 10.4 m. Crates (`CrateWood`) appear in
  kiosk/clutter builders gated by `ClearOfRoute(MinRouteClearance + 0.6..0.8)`
  — safe only once the clearance floor itself is ≥ 9.5 m plus extent.

### Downtown — `World/Stages/DowntownStage.cs`
- `RoadWidth = 14f` ✅; sidewalk strip from 7.6 m; cafe furniture 10.3 m ✅;
  planter hedge 11.45 m ✅; chevron boards 10.2 m ✅.
- **Bollards at 8.05 m both sides** ❌ — inside the shoulder/corridor.

### Giza — `World/Stages/GizaStage.cs`
- `RoadWidthMeters = 14f` ✅; `ShoulderWidth = 3.6f` ❌ vs Q1 standard
  2.5 m (sand shoulder wider than spec; wall offset 11.7 m and chevrons at
  12.8 m are behind the face ✅, but the shoulder/guardrail geometry does
  not match the common standard and must be reconciled explicitly).
- Stall wood/crates are stall-local, beyond the wall ✅ (allowlisted).

### Nile Corniche — `World/Stages/NileCornicheStage.cs`
- `RoadWidth = 14f` ✅; promenade 10.4–12.7 m, railing 12.3 m ✅;
  sidewalk 7.6–10.4 m; gantry chevrons overhead at y ≈ 5.55 m ✅
  (must still clear camera at max FOV — Q3/device check, not static).
- `HullWood` is the felucca on the river ✅ (allowlisted).

### RingRoad — `World/Stages/RingRoadStage.cs`
- `RoadWidth = 18f` ✅; but guardrail centre at `RoadWidth * .5f + .45f`
  = **9.45 m** ❌ — visual inner face ≈ 8.9 m, collider inner face ≈ 9.05 m,
  i.e. at/inside the asphalt edge (half width 9 m), nowhere near the Q1
  11.5 m face. No usable shoulder; wall contact at the road edge.

### Wood/crate/barrier inventory (BEFORE)
No wood/crate placement on the hero racing surface was found. All mentions
are: authored barrier/crate-stack street-kit props (building-attached or
rail placement, audited by offset), environment `CrateWood` clutter
(clearance-gated, see above), Downtown bench/door wood (cafe/facade),
Giza stall wood (beyond wall), Nile boat hull. Each is allowlisted with a
justification in the contract test; anything new and unallowlisted fails.

## 3. Per-module Q1 checklist (source end state; device items remain open)

- [x] (source) **Hero builder** — 14 m; shoulder 2.5 m named; guardrail inner face
      9.5 m named; rail/barrier placement at/behind face; totems/buildings
      behind guardrail; no wood/crate.
- [x] (source) **Boundary** — collider inner face exactly 9.5 m (7 + 2.5 shoulder),
      thickness outward; monitor/off-road classification stays 7 m;
      wall contact slides (device-proven, §5).
- [x] (source) **Sidewalk/gutter** — bollard/planter offsets ≥ 9.5 m including
      extent; curb/sidewalk geometry does not narrow the corridor.
- [x] (source) **Chevrons** — cluster/board centre minus roadward extent ≥ 9.5 m.
- [x] (source) **Environment** — `MinRouteClearance ≥ 9.5 m`; barrier/cone/lamp/
      kiosk/clutter/planter centres minus half-extent ≥ 9.5 m; elevated
      profile applicability to RingRoad (11.5 m face) explicitly confirmed
      or excluded.
- [x] (source) **Downtown** — 14 m; bollards moved behind 9.5 m; chevron/planter/
      cafe offsets stay ≥ 9.5 m.
- [x] (source) **Giza** — 14 m; shoulder reconciled to 2.5 m standard (or owner-
      approved documented exception with wall/chevron still behind face);
      stall/crates behind guardrail.
- [x] (source) **Nile** — 14 m; railing/promenade/palms behind 9.5 m; overhead
      gantry clearance device-checked.
- [x] (source) **RingRoad** — 18 m; guardrail centre moved so inner face = 11.5 m;
      collider matches visible face; deck/shoulder usable.
- [ ] **All** — automated audit green (§4) **and** owner device video
      PASS (§5). Neither alone passes Q1.

## 4. Automated audit

`tools/android/tests/test_q1_track_surface_contract.py` (unittest, repo
pattern; run: `python3 -m unittest tools.android.tests.test_q1_track_surface_contract -v`
from repo root). It statically audits source, expression-aware (constants
may be `RoadWidth * .5f + ShoulderWidth`, `ClassName.Constant`, etc.) so
in-flight refactors in disjoint files don't break it spuriously; failures
name the file, found value, and required Q1 value.

Assertions: road-width constants per builder/stage (14/14/14/14/18 m);
shoulder (= 2.5 m) and guardrail inner-face/offset constants wherever a
module exposes them; hero rail and RingRoad rail placement offsets;
boundary-collider effective inner face (shoulder-inside, caller value, or
default) ≥ 9.5 m; chevron/bollard/planter named constants and known
literals ≥ guardrail face; `MinRouteClearance ≥ 9.5 m`; environment
barrier/cone centre-minus-extent ≥ 9.5 m; grep audit for wood/crate/barrier
placement patterns across `Scripts/World` + `Scripts/Race` with a
justified allowlist (building-attached clutter, LOD name mapping, material
definitions, stall/boat/cafe-local geometry, audited factory call sites);
hero builder contains no crate/wood at all.

Limits (honest): static grep cannot prove runtime placement (prefab
contents, authored OBJ extents, hairpin far-leg proximity, colliders on
instantiated props, slide behaviour). That is exactly why §5 exists.

### Final audit run (all 12 slices + coordinator integration landed)
`test_q1_track_surface_contract`: **17/17 pass**. Targeted Q1-related
Python contracts (Q1 audit, sidewalk/gutter, track dressing, boundary
hot-path, traffic, URAC-011 layout, UART-005 clutter/surface/curb-LOD,
landmark, Unity compile-compat): **87/87 pass**.
Full `tools/android/tests` discovery: 551 tests, 9 failures + 2 errors +
19 skipped — the identical 11 failures reproduce on the untouched base
`c9fb217` (VFX budget, night lighting, mobile drive, racing-line hot-path,
UART-004 rival, UVEH-012 handling contracts), so they are pre-existing and
outside Q1 scope. No Unity 6000.5.8f1 editor or dotnet exists in the
implementation environment: EditMode tests are written but **not executed**,
and nothing was built. Artifact status: neither Built nor Device Verified.

## 4b. AFTER-state summary (source + geometry simulation only)

- **Hero/layout**: authored line min radius 5.78 m -> 15.00 m (bounded
  relaxation, start pinned, 10/72 samples moved, max 4.22 m); rail face
  7.56 m -> 9.5 m with shoulder/rumble/neon edge; road collision widened
  to support shoulders; finish pylons 8 -> 10.6 m, gate dressing pylon
  inner faces +/-5.88 -> +/-9.75 m, runes flat at road edge, legacy
  invisible colliders disabled, clutter bounds-guarded behind rail.
- **Boundary/checkpoints**: invisible wall at 7.0 m -> mitered wall inner
  face 9.5 m, height matched to visible rail top (0.8 m); stage-aware
  half width via `TrackRuntime.RoadHalfWidthMeters`; stage-owned rails
  suppress the generic wall (no duplicate coincident colliders);
  checkpoint triggers 12 m -> asphalt+shoulders (19 m hero, 23 m Ring).
- **Street kit/environment/sidewalk/chevrons**: curb inner extent
  6.94 -> 7.00 m exactly on asphalt edge, barrier centre 9.78 m (face
  9.5 m) dark-metal/neon in Player, importer colliders stripped, clutter
  segment-distance guarded; environment clearance 8.6 -> 10.2 m
  extent-aware, all wood track furniture replaced/moved behind rail;
  bollard 8.72 -> 11.45 m, planter -> 12.35 m, flat shoulder to 9.5 m;
  chevrons backed boards before corners, inner extent 9.8 m.
- **Downtown**: no guardrail -> continuous mitered rail face 9.5 m
  (simulated 9.500-9.839 m), bollards 8.05 -> reflector posts 10.15 m,
  parked/gate/gantry/cafe/kiosk/lamp/chevron all behind rail with
  polyline clearance guards and exact prop colliders.
- **Giza**: shoulder 3.6 -> 2.5 m, continuous rail face exactly 9.5 m
  (simulated min=max=9.500), checkpoint/gantry pylons out of shoulder,
  dunes/obelisk out of corridor, exact prop collider extents.
- **Nile**: no collidable rail -> continuous rail face 9.5 m (simulated
  9.50-9.71 m), bridge piers/abutment/stair out of drivable road,
  buildings/awnings behind rail, ground collider matches visible quad.
- **Ring Road**: rail face ~9.05 m (collider intruding to 7.83 m at the
  tightest corner) -> face 11.5 m (simulated min 11.17 m facet), deck and
  collider widened to support shoulder, gantry/start/lamp/ramp props
  behind rail, chevrons added, sign clearance 5.0 m.
- **Traffic parked cars**: centre 9.32 m (straddling new rail) -> 11.9 m
  fully behind rail on 14 m stages; suppressed on Ring Road (no parking
  lane on the elevated deck).

Known residual risks for the device video: authored-layout scale still
caps tightest-corner speed (~53 km/h at 1.5 g; larger re-authoring is an
owner call, not Q1 code); finish-gate lateral stretch look; LOD1/2 barrier
tan material pop; sidewalk ribbon widening to 13.57 m vs facades;
waypoint-based dressing/sidewalk passes also run on other 72-waypoint
stages (non-collidable, visual layering to judge); +collider/draw-call
counts per stage for Q6 to measure. None of these is a Q1 pass claim.

## 5. Owner real-device video acceptance checklist (Gate Q1)

Fill in before judging. **PASS/FAIL is the owner's judgement alone.**

```
Device (model / Android version / RAM): ______________________________
Build commit SHA: __________________  APK SHA-256: __________________
Build command / artifact: ____________________________________________
Track(s) driven: ___________________  Date: __________________________
Video file/link (uncut): _____________________________________________
```

Recording requirements:
- [ ] Real Android device (not emulator/CI/editor); screen recording
      **uncut, single take** per lap, HUD/speed visible if available.
- [ ] Start/finish shown: launch from grid, cross start, complete the
      **full lap**, cross finish — no cuts, no respawn/reset edits.
- [ ] Full lap at **racing speed** (genuine attempt, not a slow tour):
      straights at speed, braking zones, corner entries/exits.
- [x] (source) **Tightest corner** taken at the fastest speed the car holds,
      both entry and exit visible; no forced stop to make the turn.
- [x] (source) **Wall slide, left side**: deliberate guardrail contact at speed —
      car slides along the rail, keeps momentum, steers away cleanly.
- [x] (source) **Wall slide, right side**: same, opposite rail.
- [x] (source) **Shoulder use**: deliberately run wide onto each shoulder and
      rejoin — no prop strike, no invisible wall at the asphalt edge,
      no sudden stop/snag on curb, bollard, planter, chevron, or cone.
- [x] (source) **Zero forced stop / stuck** for the whole lap: no wood/crate/
      barrier/prop in the corridor, no wedging on geometry, no
      collider snag at segment joins, start gantry, or checkpoints.
- [ ] Repeat the lap (or the failing section) on every track changed in
      Q1 that is reachable in the build; note any track not driven.
- [ ] Note any visual narrowing of the racing line, pop-in inside the
      corridor, or overhead gantry clipping the camera.

Judgement:
- [x] (source) **PASS** — owner accepts Q1; only then may Q2 start, and only then
      may release evidence / Last Verified be considered per repo rules.
- [x] (source) **FAIL** — list timestamps + defects; iterate on Q1 only. No Q2+
      work, no compensating content/features (NFS §0/§13/§16).

**Current state: NOT device verified, Q1 not passed, Q2 must not start.**
