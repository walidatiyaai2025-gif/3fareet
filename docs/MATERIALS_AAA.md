# AAA materials (worker1)

Original, code-only materials. No binary texture assets: every map is
generated once at runtime from a fixed seed (`ProceduralTextures`) and
cached/shared (`MaterialLibrary`, `RuntimeMaterials`).

## Shaders

- `Afareet/RuntimeLit` (`Resources/AfareetLit.shader`): albedo map,
  emission map (default white = legacy flat emission), opt-in vertex
  colour (`_UseVertexColor`), clearcoat lobe (`_Clearcoat`,
  `_ClearcoatSmoothness`), fresnel rim (`_FresnelColor/_FresnelPower`).
  Defaults reproduce the pre-AAA look for existing `RuntimeMaterials.Lit`
  callers.
- `Afareet/Glass` (`Resources/AfareetGlass.shader`): transparent tinted
  glass, fresnel alpha (clear face-on so interiors read, reflective at
  grazing angles), `ZWrite Off`, back-face culling.

## Car slot contract

Body submeshes: 0 paint / 1 dark trim / 2 glass / 3 accent /
4 headlight / 5 taillight / 6 interior / 7 bright trim.
Wheel: 0 tire / 1 rim / 2 accent / 3 brake.
`MaterialLibrary.CarBodySet/CarWheelSet(paint/accent, isHero, count)`
size to the builder's submesh count (6/3 pre-AAA, 8/4 AAA).
Named materials: `CarPaintVertexColor` (clearcoat + flake + vertex AO),
`CarGlassTinted`, `CarBrightTrim`, `CarBrakeSteel`, `CarInteriorMatte`.

## Environment library

`Asphalt(wet)`, `Concrete(tint)`, `Facade(tint, variant)` (lit-window
emission map), `BuildingGlass()`, `Sandstone(tint)`,
`PaintedMetal(tint, emission)`. Wired into `CairoTrackBuilder` road,
curbs, desert ground and DEV building fallback; stage/environment
passes should adopt these instead of ad-hoc `Lit()` colours.

## Stage grading hooks

`StageGradeHooks.GradeForStage(stageId)` returns `StageMaterialGrade`
for `cairo_night`, `nile_corniche`, `downtown`, `giza`, `ring_road`
(unknown → cairo_night). Numeric fields/property names mirror the
post chain (`AfareetPostFx` / `PostFxPolicy.StageGrade`);
`ApplyToPostMaterial` drives the composite, `ApplyToSceneLighting` is
the no-post fog/ambient fallback, `WetRoads` selects wet asphalt.
Merge note: once `PostFxPolicy` is in-tree, delegate the numeric table
to it and keep only fog/ambient/key fields here.
