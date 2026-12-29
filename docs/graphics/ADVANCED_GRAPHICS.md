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
