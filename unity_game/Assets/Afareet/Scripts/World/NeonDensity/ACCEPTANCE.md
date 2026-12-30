# NeonDensity — concept-quality acceptance (Worker 3 slice)

Target (Walid): whole game, ALL tracks, 100% of concept image quality
(glossy car/underglow = vehicle slice; wet neon reflections, Arabic neon
signs, corniche/bridge, fog, teal-orange grade). **Not done until a
device screenshot of each stage matches the concept side-by-side.**
Code below supplies the density layer's part only — no 100% claim.

| Criterion | cairo_night | nile_corniche | downtown | giza | ring_road |
|---|---|---|---|---|---|
| Neon density (both sides, no bare stretch) | supplied, hookup pending | supplied, hookup pending | supplied, hookup pending | supplied, hookup pending | supplied, hookup pending |
| Storefront/billboard density | shops+blade+stacked signs, billboards | same | same (densest) | same | same |
| Wet reflections support | Wet + streaks | Wet + streaks | Wet + streaks | Damp + light streaks | Rain + full streaks/splashes |
| Fog/volumetrics support | halos supplied; volumetrics = rendering slice | same | same | same | same + rain |
| Grade support | saturated palette; grade = rendering slice | same | same | golden-dusk identity vs night concept — confirm with Walid | same |
| HUD cleanliness | n/a (HUD slice) | n/a | n/a | n/a | n/a |
| FPS budget | chunks x <=32 materials, tier culling | same | same | same | + rain particle cap (0 on Low) |

Remaining gaps (honest): (1) stage builders must call
`NeonDensityRegistry.BuildAlongRoute(...)` — until then nothing spawns
(safe fallback); (2) true planar reflections/fog/grade are rendering
slice; streaks+halos are the density contribution; (3) Corniche
river-side placement, Ring Road splash ground height, Giza palette
question; (4) no Unity compile/device screenshot yet — that screenshot
vs concept is the gate for every stage.
