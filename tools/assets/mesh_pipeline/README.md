# Hero-car mesh pipeline (free, original, procedural)

`generate_hero_car.py` builds the 3Fareet hero car — an **original** sculpted
sports coupe (no real car brand shapes, badges or trademarks) — from pure
Python + NumPy. No Blender, no trimesh, no paid assets, no pip installs.
It is deterministic: same arguments → byte-identical outputs, so only the
script needs to live in git; meshes are regenerated locally on demand
(binaries are never committed).

The body is a loft of shaped cross-sections (superellipse rings with
tumblehome, a character-line crease, fender haunches, a hood valley and
recessed wheel-arch wells with carbon arch lips). Separate parts: glass
canopy loft, carbon aero (splitter, side skirts, diffuser + fins, swept
rear wing), front/rear light bars, mirrors, and four wheel assemblies
(tire lathe, rim lip, five twin spokes, hub, brake disc, accent cap).

## Run it

```bash
# any machine with Python 3.10+ and numpy (already present in the Muse VM)
python3 tools/assets/mesh_pipeline/generate_hero_car.py --out /tmp/hero_car --quality high
python3 tools/assets/mesh_pipeline/generate_hero_car.py --out out_mid  --quality mid
python3 tools/assets/mesh_pipeline/generate_hero_car.py --out out_low  --quality low --paint 0.05 0.25 0.75
```

On Walid's Windows machine: `py -3 generate_hero_car.py --out hero_car --quality high`
(install NumPy once with `py -3 -m pip install numpy` if missing — free).

| quality | use | verts | tris | GLB | OBJ |
|---|---|---:|---:|---:|---:|
| high | hero LOD0 | 20,725 | 35,332 | ~1.10 MB | ~3.33 MB |
| mid  | hero LOD1 / rivals | 9,431 | 14,300 | ~0.48 MB | ~1.36 MB |
| low  | LOD2 / traffic | 5,463 | 7,172 | ~0.27 MB | ~0.73 MB |

Outputs in `--out`:

- `hero_car.glb` — glTF 2.0 binary (stdlib `struct` packing, PBR materials),
  one node per part; **wheel nodes are placed at their axle pivots** so they
  can steer/spin. Preferred Unity route (see below).
- `hero_car.obj` + `hero_car.mtl` — whole car, one `o` group per part,
  wheels baked in place. Text, diffable, imports everywhere.
- `parts/<Part>.obj` (+ `.mtl`) — each part alone. **Wheels are in local
  space: origin at the axle centre, axle along +X, outboard face toward +X**
  (rotate Y by 180° for the left side). Body/canopy/aero/details are in car
  space with the ground-centre pivot.
- `manifest.json` — per-part counts, bounds, validation, SHA-256 of files.

## Axes, scale, pivots

- **Meters. +Y up, +Z forward (nose at +Z), +X to the car's right** —
  the same convention as `docs/ASSET_PIPELINE.md` and `tools/blender/`.
  Pivot at ground centre, so the car root sits on the road at `y = 0`.
- Size ≈ **4.64 long × 1.96 wide body (2.01 incl. mirrors) × 1.31 high**.
- Wheel axles: `z = ±1.45`, `x = ±0.82`, centre height = radius
  (front r = 0.355, rear r = 0.375, tire width 0.27).
  Note: the current procedural `CarFactory` places wheel pivots at
  `x = ±1.02, y = 0.38, z = ±1.35` — when swapping this mesh in, move the
  pivots to the values above (or the wheels will float outside the arches).
- UVs are in [0, 1]: cylindrical (angle × length) on lofts/lathes,
  box-projected per face on hard-edged parts. Good enough for paint,
  stripes/decals via a wrap texture, and triplanar-free detail maps;
  not a hand-unwrapped atlas.
- Normals: area-weighted smooth on lofts/lathes, flat on boxes/spokes.
- Materials (groups, also GLB PBR): `M_Vehicle_Paint`, `Glass` (alpha 0.55),
  `Carbon`, `Trim`, `Tire`, `Rim`, `Brake`, `Accent`,
  `LightFront` / `LightRear` (emissive, for bloom).

Validation (in `manifest.json`, checked at generation): all positions and
normals finite, unit normals, UVs within [0, 1], zero degenerate and zero
non-manifold triangles. Body, canopy and details are watertight (0 boundary
edges after seam welding). Aero and wheels contain open shells (arch lips,
lathe profile ends) that are visually closed by overlapping parts — fine
for rendering, not for 3D printing or boolean work.

## Unity 6000.5.8f1 import

**Option A — GLB via glTFast (free, recommended).** Add the Unity package
`com.unity.cloud.gltfast` (Package Manager, free) or drop the GLB in and
let glTFast import it as a prefab with the node hierarchy intact:
`Body, GlassCanopy, AeroCarbon, Details, Wheel_FL/FR/RL/RR`.
Reparent each wheel node under the existing `WheelPivot > WheelSpin`
hierarchy (keep its local position at zero under the spin node; the GLB
node translation already encodes the axle position if you keep the GLB
root at the car origin). glTF is +Y up with the front facing +Z, matching
this pipeline; if the nose ends up facing −Z after import, rotate the
prefab root 180° about Y once and bake it — do not mirror-scale.

**Option B — OBJ (no packages).** Copy `hero_car.obj/.mtl` (or the
`parts/*.obj` files for separate wheel pivots) into
`Assets/Afareet/Art/HeroCar/`. Import settings: Scale Factor 1,
Normals = Import, Tangents = Calculate Mikktspace, Material Creation Mode
= Import via MaterialDescription (or remap to project URP materials).
Unity's OBJ importer may flip the nose to −Z depending on version —
check in the Scene view against the +Z forward convention and rotate the
prefab root if needed. With per-part OBJs, place wheel meshes under
`WheelPivot > WheelSpin` at local position (0,0,0) and rotate left wheels
180° about Y.

**Materials (URP Lit):** Paint — metallic 0.85, smoothness ≈ 0.68,
clearcoat if using the physical shader; Glass — transparent, alpha 0.55,
smoothness 0.92, render queue after opaque; Carbon/Trim/Tire — smoothness
0.3–0.55 / 0.05; Rim — metallic 0.95, smoothness 0.72; Light bars —
emission on (front cool white, rear red) so bloom picks them up.
Keep a simple box collider (≈1.9 × 1.05 × 4.4, centre y ≈ 0.55) — never
use the render mesh as a collider. Use high/mid/low as LOD0/1/2 in one
`LODGroup` so body and wheels switch together.

## Blender: verdict and headless alternative

**In this Linux VM Blender is not installed** (`which blender` → not found)
and the apt package lists are empty (`apt-cache policy blender` returns no
candidate), so it cannot be installed without first refreshing apt.
Feasibility: mesh generation is CPU-only and headless-friendly, so it
*would* run here — but it is a several-hundred-MB install to do a job the
NumPy pipeline above already does deterministically in ~1 s. **Not
installed, on purpose.** If ever needed:

```bash
sudo apt update && sudo apt install -y blender   # Ubuntu/Debian (version may lag)
blender -b --factory-startup -noaudio --python script.py -- --out /tmp/out
```

On Walid's Windows machine (free, official):

```powershell
winget install BlenderFoundation.Blender
blender -b --factory-startup -noaudio --python refine_hero_car.py -- hero_car.obj hero_car.fbx
```

Blender is best used here as a **refinement/conversion step** on top of the
generated mesh (weighted normals, bevels, hand tweaks, FBX export for
Unity's native importer), not as the generator. Sketch:

```python
# refine_hero_car.py — run: blender -b --factory-startup -noaudio --python refine_hero_car.py -- in.obj out.fbx
import bpy, sys
argv = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.obj_import(filepath=argv[0], forward_axis='NEGATIVE_Z', up_axis='Y')
for ob in bpy.context.scene.objects:
    if ob.type != 'MESH':
        continue
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.shade_smooth()
    mod = ob.modifiers.new("WeightedNormal", 'WEIGHTED_NORMAL')  # crisp paint reflections
    mod.keep_sharp = True
    # optional: ob.modifiers.new("Bevel", 'BEVEL').width = 0.004
bpy.ops.export_scene.fbx(filepath=argv[1], use_selection=False,
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True,
                         mesh_smooth_type='FACE', use_mesh_modifiers=True)
```

(Blender's own axes are +Z up / −Y forward; the import/export axis flags
above keep the car nose on Unity's +Z. Verify orientation after the first
import — axis conventions are the one place this pipeline can silently
flip.) A from-scratch `bpy` generator (cube → subdivision → lattice) is
possible but strictly worse than the loft here: harder to keep
deterministic, version-sensitive API, and it still needs Blender installed
everywhere the mesh is regenerated.

## Licence / provenance

Original procedural design generated by this script; no third-party models,
textures or brand references. Free for commercial use in 3Fareet.
