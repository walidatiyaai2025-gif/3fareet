# Concept acceptance — grade/perf (all 5 tracks)

Target (Walid, 2026-12-30): whole game and **all tracks at 100% of
the concept image quality** (glossy purple/gold hero car, purple
underglow, wet neon reflections, Arabic neon signs, corniche/bridge,
fog, teal-orange grade). A track is not "done" until every axis
below passes on a **device screenshot compared side-by-side with the
concept**. No 100% claim without that evidence. This file is the
grade/perf slice of that gate; car/world/HUD slices own their axes.

Concept grade read: deep teal sky, cyan+magenta neon, sodium-orange
reflection streaks on wet asphalt, deep (not grey) blacks, white-hot
sign cores with coloured halos, low mist, minimal vignette, dark
glass HUD panels that the grade must not wash.

## Per-stage checklist (grade/perf axes)

For each stage, on High (design tier) and repeated on Low/Mid/Ultra:

- [ ] **Teal-orange grade match** — shadows lean teal, highlights
      lean orange, midtones neutral (`NightGradePolicy` +
      `SplitToneLutPolicy`; CPU-mirror tested, screenshot decides).
- [ ] **Exposure/readability** — road edge, rivals, kerbs readable;
      no dark slab, no washed grey, sign cores not blown slabs
      (`BloomHeadroomOk` emissive ceiling per stage).
- [ ] **Fog depth** — teal-blue Exp² fog at stage density
      (`ConceptAcceptancePolicy.TargetForStage`); skyline layers
      separate, track ahead stays readable.
- [ ] **Wet reflection budget** — planar reflections at tier scale
      produce colour streaks (not mirror-sharp, not absent);
      road `_Wetness` at stage target.
- [ ] **Neon bloom headroom** — halos coloured, cores white-hot,
      no white rectangles; bloom threshold/intensity per stage.
- [ ] **Underglow presence** — hero purple underglow pools on wet
      road; rivals per tier car budget.
- [ ] **HUD cleanliness support** — vignette/grain/CA do not darken
      or shimmer HUD corners; road centre under speedometer not blown
      (`HudSupportOk`).
- [ ] **FPS tier** — 30 (Low) / 60 (Mid+) sustained in a full race,
      guardrail ladder not pinned at step ≥4, no thermal collapse.

## Stage targets + honest gap at base 66989c2 (before merge)

| Stage | Exp/Sat | Fog dens. | Wetness target (base) | Bloom thr/int | Known gap before merge |
|---|---|---|---|---|---|
| cairo_night | 1.09/1.18 | .0034 | .55 (.15) | .68/.92 | road too dry for concept streaks; fog profile exists but density/colour differ; Low grade off |
| nile_corniche | 1.07/1.14 | .0038 | .85 (.85 ✓) | .70/.85 | no per-stage fog wiring; reflection plane on Nile ✓ |
| downtown | 1.05/1.22 | .0032 | .80 (.80 ✓) | .66/1.00 | no per-stage fog; densest neon = highest blow-out risk |
| giza | 1.11/1.10 | .0022 | 0 dry ✓ | .76/.70 | dry by design — concept match is grade/fog/bloom only; darkest stage, readability risk |
| ring_road | 1.07/1.16 | .0045 | 1.00 (1.00 ✓) | .68/.90 | no per-stage fog; rain+reflections+cones = heaviest perf load |

## Tier gap honesty (budget-side, `ConceptAcceptancePolicy.Evaluate`)

- **Low**: grade ✓ fog ✓ FPS-30 ✓ — but **no planar reflections**
  (wet streaks = road specular only), **no bloom** (neon without
  halo), hero-only underglow. Low cannot match the concept; it must
  still look like the same game (grade identity on).
- **Mid**: half-rate 0.35 reflections, quarter-res bloom, 3 underglow
  cars — close, visibly softer than concept.
- **High/Ultra**: budget-sufficient on every axis. Whether it
  *matches* is a screenshot question, not a budget question.

## Evidence required to close
Per stage: device screenshot (High, 60 FPS) + FPS log line +
`AFAREET_AUTO_TIER` line, compared against concept. Until then every
stage status is **not verified**, regardless of code completeness.
