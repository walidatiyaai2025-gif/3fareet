# Concept 100% acceptance — neon-night wave (all 5 stages)

Owner directive (Walid): «اللعبة كلها والتراكات لازم تطلع بنفس الجودة ديه
بنسبة %100» — the whole game and every track at 100% of the concept
frame quality (`imagine_media/media-generation-cinematic-concept-art-
screensh-0-e0fb9cbe-0d04-4041-933e-79da57a17012.webp`: glossy deep
purple/gold hero, violet underglow pool, mirror-wet road with
magenta/cyan/orange neon streak reflections, dense Arabic neon facade
signs, violet tower + cable-bridge lights, palms, river reflections,
spray/fog, teal sky + orange horizon, heavy hue-preserving bloom,
teal-orange grade, clean HUD). Quality bar: rich night-racer feel.
**Original content only** — no third-party assets, names, UI, music
or branding anywhere in this wave.

**Status: NOT 100%.** This integration wires the four slices
(city / car / world density / grade-perf) into the game, but nothing
is Unity-compiled or device-verified yet. A stage is "100%" only when
a device screenshot of it passes every axis below side-by-side with
the concept at the stated FPS. Until then report "tuned/wired toward
concept, NOT 100%". Slice detail docs remain the source for values:
`Scripts/Rendering/NeonNight/CONCEPT_ACCEPTANCE_NEON.md`,
`docs/polish/CAR_PRESENTATION_CONCEPT_CHECKLIST.md`,
`Scripts/World/NeonDensity/ACCEPTANCE.md`,
`Scripts/Rendering/GradePerf/CONCEPT_ACCEPTANCE.md` + `MERGE_NOTES.md`.

## What integration wired (shared files, 4 only)

1. `Core/AfareetBootstrap.cs` — after `BuildTrack`:
   `NeonNightBootstrap.SetStage(id)` and
   `NeonDensityRegistry.BuildAlongRoute(transform, id, centreline,
   StageAiProfile half-width, closedLoop: true, seed: 7)` in a
   try/catch (density failure never kills the race; root is a child
   of the bootstrap root so teardown destroys it). Log:
   `AFAREET_NEON_DENSITY … verified=false`.
2. `Vehicle/AfareetPostFxPass.cs` (single post owner) — shader
   `GradePerfGrade` (fallback `AfareetPostFx`), grade block replaced
   by `NightGradePolicy.FoldInFor` + `GradePerfMaterialBinder.Apply`
   (absolute values; no `GradeForStage`/`PostMergeFor` stacking —
   that was the washed-gamma defect). Bloom soft-knee consumed from
   `NeonNightBootstrap.Current.BloomSoftKnee`; bloom threshold/
   intensity stay GradePerf-owned. `guardrailStep: 0` for now.
3. `Resources/Config/runtime_builtin_quality_tiers.json` —
   `low.postProcessingEnabled: true` (composite grade on Low; bloom
   still tier-gated). This is the single most visible Low fix.
4. `Rendering/MobileRenderQualityController.cs` — Auto ceiling from
   `AutoTierSuggestionPolicy.Suggest(...)` + `AFAREET_AUTO_TIER` log
   line, replacing `DeviceTierPolicy.Classify` (usable-RAM floor /
   unlisted-Mali Low traps). Manual/QA override and runtime FPS
   step-down unchanged.

Self-installing, no wiring needed: `NeonNightBootstrap` (globals +
road/neon material boost + streaks/skyline), `CarPresentationPass`,
`GradePerfPostGuard` (disables stacked post owners).

## Deferred merge points — wired in convergence (bbb3839 + f356d91)

- Fog: `CairoNightLightingPass` remains the single fog owner and now
  consumes the per-stage neon fog values (source of `_NeonNightFog*`)
  when NeonNight is installed; hierarchy fog is the fallback.
- Wet-asphalt shader swap: `NeonNightBootstrap` switches road
  materials to `Afareet/NeonNightWetAsphalt` on Mid+ (albedo/tint
  carried over, authored shader restored on Low); Low keeps the
  boosted PBR road. Planar-pass interaction still device-unverified.
- Volumetric intensity × stage `VolumetricIntensity` in
  `AdvancedGraphicsBootstrap.Apply`; underglow pool colour/intensity
  from the stage table in `CarPresentationRig` (saved player colour
  still wins); sign density single-sourced via
  `NeonDensityPolicy.SignageSpacing` (clamped to the tier budget).
- `FpsGuardrailPolicy` ticked by `MobileRenderQualityController`
  (p95 window, 2 Hz): step feeds the grade binder (grain/CA shed),
  `_AfareetGuardrailStep` global trims volumetrics at step >= 4,
  ladder exhaustion escalates to a tier step-down in Auto.
  Still deferred: `PerfBudgetPolicy` bloom RT sizing / reflection
  caps in the quality controller.
- Grain settings toggle UI → `NightGradePolicy.GrainEnabledKey`
  (default on, reduced-motion overrides; no UI yet).
- NeonNight bloom threshold/intensity globals are published but not
  consumed (GradePerf fold-in owns them; consuming both would
  double-tune). Reconcile the two tables in one owner later.

## Per-stage checklist — target / current in code / gap

Axes for every stage: **car gloss/underglow · wet reflections · neon
density · fog/volumetrics · grade · HUD cleanliness · FPS.**
Car (all stages, stock hero only): deep purple paint
`(0.13,0.01,0.34)`, metallic 0.15, smoothness 0.95, clearcoat ≤1.0,
env reflection 1.35 (rims 1.45, gold), violet underglow pool
4.0×6.2 m spilling past sills, red taillight bar 1.6/brake 3.4,
speed lines edge-only from 140 kph. Gap (all stages): procedural
mesh vs authored concept car — silhouette/panel/tire detail cannot
reach the concept by material values; reflections are env-cube +
pool quad, not planar car reflection. HUD (all stages): vignette/
grain/CA must not darken or shimmer HUD corners, speed lines
edge-only, centre under speedometer not blown — unverified.
FPS (all stages): High ≥55 avg / Mid ≥30 avg, 1% low recorded,
guardrail not pinned; Low 30 / Mid+ 60 target. No FPS measured yet.

### nile_corniche — the concept frame, strictest compare
- Wet: target mirror road → wet 0.96 / refl 0.97 / distort 0.040
  (top), bloom knee from NeonNight, grade bloom thr/int GradePerf.
  Gap: wet-asphalt swap + planar pass on device unverified; pool +
  road reflection must not blow out to white/pink.
- Neon density: continuous Arabic facade signs → density layer now
  spawns (storefronts/blade/stacked signs, billboards, props,
  parked cars) + 14 signs/100 m published. Gap: river-side
  placement, tower/bridge geometry + emissives are other slices.
- Fog/volumetrics: river haze → teal fog d=0.0034 published,
  volumetric 0.85 published, halos supplied. Gap: scene fog +
  volumetric consumption deferred (above); spray not supplied.
- Grade: teal-orange sat 1.28 (NeonNight) / GradePerf fold-in
  absolute. Gap: screenshot decides; two tables not yet reconciled.
- Car/HUD/FPS: cyan scene light reflects on paint, pool stays
  violet; rivals dimmer. Gap: unverified on device.

### cairo_night — hero wet-neon street (was the dry-slab defect)
- Wet 0.92 / refl 0.92 (road was `_Wetness 0.15`), density
  16/100 m, volumetric 0.80, fog d=0.0036, violet underglow 0.95.
- Gap: same wiring/device gaps; no concept frame of its own —
  judged against the corniche frame quality bar. Paint must read
  deep violet (not magenta/black) under streetlights.

### downtown — densest sign canyon, highest cost
- Wet 0.90 / refl 0.88 / distort 0.055, density 22/100 m (highest),
  volumetric 0.90 (highest), fog d=0.0042, sat 1.30, cyan underglow
  0.85. Cost model highest on High — measure FPS here first.
- Gap: sign placement at 22/100 m is make-or-break; densest neon =
  highest bloom blow-out risk; pool must not clip props/curbs.

### ring_road — sodium highway, sparse billboards, rain
- Wet 0.94 / refl 0.84 / distort 0.070, density 5/100 m, fog
  d=0.0048 (thickest), horizon warmth 0.80, magenta underglow 0.90,
  rain + streaks/splashes supplied (rain cap 0 on Low).
- Gap: billboard/lamp geometry balance, splash ground height,
  streaks at speed untested; rain+reflections+cones = heaviest
  perf load; pool glued at speed over crests unverified.

### giza — golden-night variant (honest adaptation, not the concept)
- The concept is a flooded neon corniche; the plateau must not copy
  it literally. Same quality bar, golden identity: wet 0.38 /
  refl 0.52 (damp-polished, never flooded), warm haze d=0.0024,
  horizon warmth 1.00, gold underglow, density 3/100 m, bloom 0.80.
- Gap: needs its own golden-night concept frame from Walid to judge
  100% against; until then judged on quality bar + identity only.
  Pool contrast on lighter asphalt and taillight vs bright horizon
  unverified.

## Tier honesty
Low: grade identity ON (new), but no planar reflections, no bloom
halo, hero-only underglow, density ×0.5 — Low cannot match the
concept; it must still look like the same game. Mid: softer
reflections/bloom, 3 underglow cars — close, visibly softer.
High/Ultra: budget-sufficient on every axis; matching is a
screenshot question, not a budget question.

## Screenshot protocol (the gate)
Per stage, on a real device, High tier first then Low/Mid/Ultra:
1. Build + install; confirm logs `AFAREET_AUTO_TIER`,
   `AFAREET_NEON_DENSITY`, `AFAREET_NEON_NIGHT_ACTIVE`,
   `AFAREET_POSTFX_ACTIVE` with the expected stage/tier.
2. Capture 4 shots: grid/start rear 3/4, mid-race chase ~120 kph,
   braking, nitro ≥180 kph. Corniche also: the curve framing
   closest to the concept (bridge + tower + river in frame).
3. Record device, tier, FPS avg + 1% low over 60 s per stage.
4. Side-by-side vs concept, score each axis pass/fail with the
   slice checklists; a stage is 100% only when every axis passes.
5. EditMode tests green in Unity (written, not run here).

## Perf risks to watch on device
Downtown High (densest signs + volumetrics), ring_road rain +
reflections + cones, density-layer draw calls per chunk
(`AFAREET_NEON_DENSITY drawCalls=`), Low composite pass cost on
weak GPUs, Auto suggestion optimism (guardrail step-down is the
safety net — watch for tier oscillation), LUT cache memory
(≤5 × 96 KB), material-boost scan at 1 Hz.
