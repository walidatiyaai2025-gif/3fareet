# Car presentation vs concept — 100% target checklist

Walid's bar: «اللعبة كلها والتراكات لازم تطلع بنفس الجودة ديه بنسبة %100» —
the concept frame (glossy deep-purple/gold hero, violet underglow pool on
wet asphalt, gold rims, dominant red taillight bar, neon reflections on
paint, clean HUD) is the target. **Nothing in this slice is "done" until a
real-device screenshot of each stage passes the rows below.** Code values
are tuned to the concept; verification is the screenshot gate.

Original content only — palette/mood reference, no third-party
assets, names, or liveries.

## Tuned defaults (this slice)

| Element | Concept read | Value in code |
|---|---|---|
| Hero paint | deep violet lacquer, highlights carry the colour | `HeroPaint (0.13, 0.01, 0.34)`, metallic 0.15, smoothness 0.95, clearcoat ≤1.0 / 0.98, flake ≤0.45 |
| Gold accents | metallic gold roof/trim/graphic, reflective not emissive | `GoldAccent (0.83, 0.55, 0.13)` on accent + bright-trim slots, env 1.35 |
| Rims | bronze-gold ring vs dark tire | `GoldRim (0.62, 0.42, 0.14)`, metallic 1, env 1.45 (rivals stay chrome) |
| Env reflections | cyan/purple/orange neon streaks on panels | `_EnvReflection 1.35` paint / 1.45 rims; vertex-colour 0.7 so baked shading doesn't muddy hue |
| Underglow | saturated **violet** pool (cyan is scene reflection, not the pool), spills past sills, trails rear bumper | default = Corniche Violet `(0.48, 0.10, 1)`, base intensity 1.0, pulse ±6%, pool 4.0×6.2 m hero (rivals 3.4×5.2 @ 0.7×), rear shift −0.3 m, softness 1.25 |
| Taillight | full-width red bar is the rear hero; halo secondary | running 1.6, brake 3.4; halo 0.30 / 0.75; spoiler edge dim gold 0.35 / 0.60 |
| Exhaust | restrained; no flame show at cruise | nitro-only, envelope 0.85→1.15, shell 1.1×, brightness 1.25, flicker ±13% |
| Speed lines | near-absent in concept; HUD corners clean | onset 140 kph, cap 0.32 High / 0.24 Mid, nitro floor 0.22, edge mask from r=0.62 |
| Headlight cones | present, not fog cannons | cone 0.25, halo 0.6 (only when HeadlightGlowPass hasn't claimed the car) |

Scope guards: concept palette applies **only** to the stock hero paint
(`IsDefaultHeroPaint`); the spirit unlock and rival liveries keep their
colours. Saved underglow choices are untouched — violet is only the
first-run default. Low tier: no pulse, no speed lines, flake off,
clearcoat 0.55 (gloss never fully shed).

## Per-stage device checklist (screenshot each, chase cam, night)

For every stage capture: (1) grid/start rear 3/4, (2) mid-race chase at
~120 kph, (3) braking shot, (4) nitro shot ≥180 kph. Record device, tier,
and FPS (avg + 1% low over 60 s) beside each set.

### 1. `cairo_night` — Cairo Night — Spirit Circuit
- [ ] Paint reads deep violet (not magenta, not black) under streetlights
- [ ] Gold accents/rims visible in rear 3/4; rims not chrome, not orange
- [ ] Violet pool spills past both sills and behind bumper; no hard quad edge
- [ ] Neon reflections streak across roof/quarters; no grey sheen
- [ ] Taillight bar dominant; brake clearly brighter; spoiler line dim gold
- [ ] FPS: High ≥55 avg / Mid ≥30 avg, no pool/glow flicker at speed

### 2. `nile_corniche` — Nile Corniche (concept stage — strictest compare)
- [ ] Side-by-side vs concept: paint hue, gold, violet pool, red bar match
- [ ] Cyan scene light reflects *on* paint but pool stays violet
- [ ] Wet-road reflection + pool don't double into a white/pink blowout
- [ ] Rivals dimmer/smaller pools; hero is the visual anchor
- [ ] HUD corners clean at 180+ kph (speed lines edge-only)
- [ ] FPS: High ≥55 avg / Mid ≥30 avg through the corniche curve

### 3. `downtown` — Downtown Cairo
- [ ] Dense signage reflections on paint without blowing out to white
- [ ] Gold trim still reads in shadowed streets; paint not crushed black
- [ ] Pool visible on darker asphalt; not clipped by props/curbs
- [ ] Exhaust restrained in traffic; no flame cones through rival cars
- [ ] FPS: High ≥55 avg / Mid ≥30 avg at peak traffic density

### 4. `giza` — Pyramids of Giza
- [ ] Open-sky env reflection keeps violet hue (no blue wash-out)
- [ ] Pool contrast holds on lighter/desert-edge asphalt
- [ ] Gold rims/accents read at distance in chase cam
- [ ] Taillight bar readable against bright horizon elements
- [ ] FPS: High ≥55 avg / Mid ≥30 avg on the longest straight

### 5. `ring_road` — Ring Road
- [ ] High-speed: gloss/reflections stable, no flake sparkle noise
- [ ] Speed lines edge-only at top speed + nitro; centre/HUD clean
- [ ] Pool stays glued at speed, fades correctly over crests/jumps
- [ ] Brake bar + halo readable in dense traffic at night
- [ ] FPS: High ≥55 avg / Mid ≥30 avg at peak traffic + top speed

## Honest gap (why this is not yet 100%)

- **Mesh/art is procedural, concept is authored.** The concept car has a
  sculpted supercar body, gold roof panel, detailed wing/diffuser, treaded
  tires and a modelled interior. This slice only retunes materials/glow on
  the existing procedural mesh — silhouette, panel gaps, roof gold coverage
  and tire detail cannot reach the concept by values alone. Closing that
  gap needs authored/retopologised car art (or a much richer procedural
  builder), which is outside this slice's ownership.
- **Reflections are env-cube + emissive**, not planar/ray-traced wet-road
  reflection of the car itself; the pool quad fakes the ground spill.
- **Not compiled or device-verified here.** No Unity/device in this
  environment: EditMode tests are written, not run. The gate is Walid's
  local build + the screenshots above, per stage, before anyone calls a
  stage "concept quality".
