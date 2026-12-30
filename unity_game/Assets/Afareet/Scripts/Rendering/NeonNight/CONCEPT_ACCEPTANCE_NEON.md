# Concept acceptance — neon city (100% target, NOT yet met)

Owner directive (Walid): every track must reach the concept quality
100%; the team does not consider it done until it does. Concept:
`imagine_media/media-generation-cinematic-concept-art-screensh-0-*.webp`
— Nile Corniche frame: glossy purple/gold hero car, violet underglow
pool, mirror-wet road with magenta/cyan/orange neon reflections,
dense Arabic neon facade signs, Cairo Tower in violet, cable bridge
lights, palms, river reflections, spray/fog, teal sky + orange
horizon, heavy bloom, teal-orange grade. Original content only — no
third-party assets, names, UI or music.

**Status: NOT 100%.** This slice now tunes/publishes every value
below, but acceptance = a device screenshot per stage side-by-side
with the concept. Nothing here is Unity-compiled or device-verified
yet. Values = High tier unless noted (`NeonNightPolicy.For`).

## Per-stage checklist (target → current in code → gap)

### nile_corniche — the concept frame, must match closest
- Wet reflections: target mirror road, streak-smear signs → wet
  0.96 / refl 0.97 / distort 0.040 (top of all stages), wet-asphalt
  shader fresnel floor raised 0.25→0.38 → GAP: road material swap to
  `Afareet/NeonNightWetAsphalt` + planar pass on device unverified.
- Neon density/saturation: continuous Arabic facade signs → 14
  signs/100 m target, emission 3.4 HDR capped 4.2, saturated palette
  → GAP: placement geometry is another slice; density only published
  (`_NeonNightSignDensity`), not yet consumed.
- Fog/volumetrics: river haze + spray → teal fog (0.05,0.13,0.26)
  d=0.0034, volumetric 0.85 → GAP: volumetric pass must consume
  `_NeonNightVolumetric`; spray particles are not this slice.
- Skyline glow: violet tower + orange horizon + bridge lights →
  skyline 1.05 (top), horizon warmth 0.75, teal zenith in skyline
  shader → GAP: tower/bridge geometry + their emissives other slices.
- Bloom: heavy but hue-preserving → thr 0.58 / knee 0.45 / int 1.15
  (top) → GAP: post owner must read `Current`/globals (merge point 2).
- Grade: teal-orange → sat 1.28, contrast 1.12, teal-shadow 0.55,
  orange-highlight 0.60, vignette 0.32, violet underglow 1.00 →
  GAP: grade/underglow globals published, consumers not wired.
- FPS budget: cost score 58.9 / 75 High (12.4/30 Low, 77.5/100
  Ultra) → GAP: score is a relative model, not measured ms.

### cairo_night — hero wet-neon street (was the dry-slab defect)
- Wet 0.92 / refl 0.92 (was 0.68/0.78 — weakest city stage, now 2nd),
  bloom 1.08, skyline 0.95, density 16/100 m, volumetric 0.80,
  teal fog d=0.0036, grade sat 1.25 / teal 0.50 / orange 0.55,
  violet underglow 0.95, cost 57.1/75.
- GAP: same wiring/device gaps as corniche; no concept frame of its
  own — judged against corniche frame quality bar.

### downtown — densest sign canyon
- Wet 0.90 / refl 0.88 / distort 0.055 (rougher canyon road),
  density 22/100 m (highest), bloom 1.10, skyline 1.00,
  volumetric 0.90 (highest — trapped haze), fog d=0.0042,
  grade sat 1.30 (highest), cyan underglow 0.85, cost 59.4/75
  (highest High cost — watch device fps here first).
- GAP: sign placement at 22/100 m is the make-or-break; unwired.

### ring_road — sodium highway, sparse billboards
- Wet 0.94 / refl 0.84 / distort 0.070 (fast, rough smear),
  density 5/100 m, bloom 1.00, skyline 0.85, fog d=0.0048
  (thickest), horizon warmth 0.80, orange-highlight 0.65,
  magenta underglow 0.90, cost 49.3/75.
- GAP: billboard/lamp geometry other slices; streaks at speed exist
  (24 High) but untested on device.

### giza — golden-night variant (honest adaptation, not the concept)
- The concept is a flooded neon corniche; Giza plateau must NOT copy
  it literally. Target = same quality bar, golden identity: wet
  0.38 / refl 0.52 (damp-polished, never flooded), warm haze fog
  (0.16,0.11,0.14) d=0.0024, horizon warmth 1.00 (top), orange-
  highlight 0.85 > teal-shadow 0.35, gold underglow, density
  3/100 m (gold signs only), bloom 0.80, skyline 0.65, cost 36.8/75.
- GAP: needs its own golden-night concept frame from Walid to judge
  100% against; until then judged on quality bar + identity only.

## Tier scaling (all stages)
Low: no planar/streaks, refl ×0.30, bloom ×0.35, density ×0.5,
volumetric ×0.3, grade kept (cheap). Mid: refl ×0.85, density ×0.8.
Ultra: emission 3.8, streaks 40, density/volumetric ×1.15.
Every stage×tier is inside its cost budget (pinned by
`EveryStageTierInsideCostBudget`).

## Acceptance gate (what "100%" requires)
1. Integrator wires merge points 1–6 in `NeonNightBootstrap`
   (stage, bloom, fog, wet-asphalt swap, grade, volumetric/
   underglow/density consumers).
2. Unity compile + EditMode tests green.
3. Device screenshot per stage (High) beside the concept: wet mirror
   streaks, sign density/saturation, fog shafts, skyline/horizon,
   bloom hue, grade — corniche recognisably the concept frame.
4. Measured fps on device per stage/tier (downtown High first).
Until 3 passes, report as "tuned toward concept, NOT 100%".
