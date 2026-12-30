# Advanced Graphics — 3Fareet

Walid's requested stack, implemented as new files only (no edits to
existing systems), Built-in pipeline, tier-gated via
`MobileRenderQualityController` / `QualityTierBudget`.

| Technique | Implementation | Low | Mid | High | Ultra |
|---|---|---|---|---|---|
| GPU procedural instancing | `InstancedPropRenderer` — `DrawMeshInstanced`, ≤1023/batch, frustum+distance cull, per-instance colour | on (saves draw calls) | on | on | on |
| PBR textures | `ProceduralPbrTextures` — seeded fBm albedo/normal/metallic-AO-roughness mask/emission for asphalt, wet road, concrete, facade, car paint, sand; tiling, detail map, anisotropy, mip bias | 256, aniso 2 | 512/4 | 512/8 | 1024/8 |
| Planar reflections | `PlanarReflectionPass` — mirrored camera, oblique clip, projective sampling in `Afareet/Pbr`; fake env fallback | fake only | 0.35× | 0.5× | 0.65× |
| Emissive bloom | `AdvancedPostFxPass` pass 0/1 — threshold + soft knee, mip pyramid gaussian | off | 3 mips | 4 | 5 |
| Volumetric light | `VolumetricLightPass` — additive cone shells, depth/near fade, nearest-first cap | off | 12 cones | 24 | 40 |
| Colour grading | ACES + procedural 32³ LUT + per-stage exposure/saturation/contrast/tint + film grain | grade only | full | full | full |

Shaders live in `Assets/Afareet/Resources/` (`AfareetPbr`,
`AfareetVolumetricCone`, `AfareetAdvancedPost`) so `Shader.Find` keeps
them in the build (stripping-safe, same pattern as existing shaders).

## Merge points (for integration / audit owner)

1. Stage select / race start: `AdvancedGraphicsBootstrap.Instance.SetStage(stageId)`
   for per-stage grade; `Reflections.PlaneY` per stage (Nile water level).
2. Stage builders: register repeated props with
   `Instancing.Register(mesh, material, matrices, colors)` using an
   `Afareet/Pbr` material instead of per-prop GameObjects.
3. Road/water/glass materials: switch to `Afareet/Pbr` +
   `ProceduralPbrTextures.ApplyToMaterial(...)`; set `_Wetness` on wet
   stages (Corniche/Downtown/Ring Road rain).
4. Post: bootstrap does NOT stack on the existing `AfareetPostFxPass`;
   fold bloom/ACES/LUT uniforms into that pass if it stays single owner.
5. Volumetrics: call `Volumetrics.Refresh()` after stage lamps spawn.

## Honest limits

Not Unity-compiled, shaders not compiled, no device FPS yet. Reflection
camera doubles scene draw cost at tier scale — first thing to profile on
Adreno. Procedural textures are clean/generated, not hand-painted AAA
maps. EditMode policy tests written, not run.

## Wiring (completion pass, on top of b329375)

The merge points above are now wired:

1. **Race start** (`AfareetBootstrap.BuildRace`, the one hook file):
   `ClearStageProps()` before the stage build, `SetStage(stageId)` after
   the camera exists — sets `Reflections.PlaneY` from
   `StageGraphicsProfiles` (Corniche = Nile water level −1.2, others road
   0), applies the per-stage grade, and calls `Volumetrics.Refresh()` so
   cones spawn around the stage's practical lights. `TeardownRace` also
   clears instanced props (they are not scene objects).
2. **Instanced props**: builders offer repeated props to
   `InstancedPropCollector` via their batchers — lamp lanterns, lit/dark
   windows, shop glow, neon signs/strips, chevron bars, kerb barriers,
   tram sleepers, bollard caps, palm trunks/fronds, date clusters, rocks,
   scrub, guardrail barriers/steel, Cairo road runes. Active on Mid+
   with instancing support; Low / unsupported devices keep the merged
   fallback meshes unchanged. Props draw with PBR-twin materials
   (`PbrMaterialFactory.FromLitMaterial`) and per-instance tint variation.
3. **Road/water/glass PBR**: stage palettes (Corniche wet road + Nile
   water + glass, Downtown wet road + fountain + window/car glass, Giza
   dry asphalt + sand shoulder, Ring Road rain-wet deck) and
   `MaterialLibrary.Asphalt/BuildingGlass` (Cairo road, building glass)
   create `Afareet/Pbr` materials via `PbrMaterialFactory` +
   `ProceduralPbrTextures.ApplyToMaterial`, `_Wetness` from the stage
   profile (Corniche 0.85, Downtown 0.80, Ring Road 1.0, Cairo 0.15,
   Giza 0). Lit fallback if the shader is missing. Merged stage meshes
   now carry world-planar UVs + tangents so the sets have real detail.
   PBR albedo sets are near-neutral; palette `_Color` owns the tint.
4. **Single-owner post**: `AfareetPostFxPass` owns the chain. Advanced
   bloom scaling, ACES and the procedural LUT fold into its composite
   via `StageGraphicsProfiles.PostMergeFor(tier, stage)` (owner grade /
   weather / speed lines / flash unchanged, no double exposure).
   `AdvancedPostFxPass` is superseded: bootstrap and owner disable any
   instance; it remains only as the shared LUT generator.

Still not Unity-compiled; shader compile + device FPS remain the gate.
