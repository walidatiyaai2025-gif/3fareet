# Free PBR textures + night HDRI (CC0 pipeline)

Real scanned/photogrammetry PBR sets to lift 3Fareet past the procedural
ceiling — **free only, commercial-safe, no paid accounts**. Everything
here is CC0 from Poly Haven and ambientCG. Binaries are not committed by
the fetch tooling; `tools/assets/fetch_free_pbr.py` downloads them
locally (or in CI) into `unity_game/Assets/Afareet/Art/FreePBR/`.

Catalog (machine-readable): `tools/assets/free_pbr_catalog.json`.
All asset IDs were verified live against the public APIs on 2026-12-30
(Poly Haven `api.polyhaven.com`, ambientCG `ambientcg.com/api/v2`).
No unverified IDs are in the catalog.

## Licenses — verdict: ship it

| Source | License | Commercial | Attribution | Redistribute raw files | License page |
|---|---|---|---|---|---|
| Poly Haven | CC0 1.0 (public domain dedication) | Yes | Not required (appreciated) | Yes, incl. inside a sold product | https://polyhaven.com/license |
| ambientCG | CC0 1.0 Universal | Yes | Not required (appreciated) | Yes, "include the raw files in your project, for example a video game" | https://docs.ambientcg.com/license/ |

Caveats that actually matter:

- Poly Haven's CC0 covers the **assets** (HDRIs/textures/models), not
  site content (logo, example renders, thumbnails, text). We only ship
  asset files, so this does not bite.
- No account, API key, or payment is needed for either download path.
  The fetch script identifies itself with a User-Agent, as Poly Haven's
  API terms ask.
- The script writes `LICENSE_CC0.txt` + `README.md` into every fetched
  set folder, so provenance survives even though CC0 doesn't require it.
  A credits-screen line is still a nice touch and costs nothing.

## The sets

Core (fetched by default, ~27 MB at 1k total):

| Key | Source / ID | Use in 3Fareet |
|---|---|---|
| `asphalt_road` | Poly Haven `asphalt_02` | Hero road (cairo_night/downtown/ring_road). Wet look = `Afareet/Pbr _Wetness`, not a wet texture |
| `sidewalk_concrete` | Poly Haven `concrete_pavement` | Sidewalks, curbs, barriers, plaza ground |
| `facade_brick` | Poly Haven `painted_brick` | Cairo residential walls; per-building `_Color` tint. No windows/emission in the set — keep procedural lit-window emission |
| `facade_glass` | ambientCG `Facade021A` | Modern glass towers (downtown/Corniche). Includes an **Emission** map (verified in the zip) for lit windows |
| `metal_plate` | Poly Haven `metal_plate` | Guardrails, lamp posts, barriers, car bright-trim/brake detail. Real Metal map included |
| `sandstone_giza` | Poly Haven `sandstone_blocks_04` | Giza stone structures/walls |
| `hdri_night_city` | Poly Haven `modern_buildings_night` | Primary night-city sky + reflections (urban, artificial light) |
| `hdri_street_night` | Poly Haven `cobblestone_street_night` | Warmer street-level night sky; menu/garage presentation candidate |

Optional (`--include-optional`, +~14 MB at 1k): `asphalt_alt`
(ambientCG `Asphalt033`, darker 2.5 m-tile asphalt for side streets)
and `hdri_night_alt` (ambientCG `NightEnvironmentHDRI013`, city
alley/plaza night sky if the Poly Haven skies read too European).

Honest gaps:

- **Car paint**: no CC0 library has real automotive paint, and none is
  needed — hero paint stays `Afareet/RuntimeLit` clearcoat + flake
  (`MaterialLibrary.CarPaintVertexColor`). `metal_plate` is for trim
  and props, not body panels.
- **Plain glass**: no useful CC0 "glass sheet" PBR set exists; glass is
  a shader here (`Afareet/Glass`), and `Facade021A` covers glass
  *buildings*, which is where glass area actually is.

## How maps bind to the existing shaders

`Afareet/Pbr` (`Resources/AfareetPbr.shader`) is the target shader;
no URP needed, this is all built-in pipeline:

| Fetched file | Shader slot | Notes |
|---|---|---|
| `T_<Set>_BC.jpg` | `_MainTex` | Photo albedo is **full colour** — set `_Color` white or a light tint. The procedural sets are near-neutral and expect `_Color` to carry the palette; reusing those tints on photo albedo double-darkens |
| `T_<Set>_N.jpg` | `_BumpMap` | OpenGL-convention normal (`nor_gl` / `NormalGL`), which is what Unity expects. The script deliberately never downloads DirectX normals |
| `T_<Set>_Mask.png` | `_MaskMap` | Packed by the script as **metallic(R) / AO(G) / roughness(B)** — the `ProceduralPbrTextures` contract |
| `T_FacadeGlass_E.jpg` | `_EmissionMap` | With HDR `_EmissionColor` (e.g. intensity 1.5–3) so windows bloom |
| `T_<Set>_R/_AO/_M.jpg` | — | Source maps kept for repacking/tweaking; not bound directly |
| `T_<Set>_ARM.jpg` | — | Poly Haven packed AO(R)/roughness(G)/metallic(B). **Different channel order from `_MaskMap` — never plug ARM straight in**, it makes roads metallic and mirror-smooth in the wrong places. Kept only as a repack source |

Suggested material values: road `_Wetness` 0.6–0.85,
`_ReflectionStrength` ~0.85, `_Smoothness` ~0.9 (mask roughness is
already scaled by `_Wetness` in-shader); sidewalk `_Wetness` 0.25–0.45;
brick `_Wetness` 0–0.15; glass facade `_Wetness` 0.1; metal
`_Metallic` 1, `_Smoothness` ~0.9.

`Afareet/RuntimeLit` has no normal/mask slots — it can take `_MainTex`
only. Prefer `Afareet/Pbr` for these sets (via `PbrMaterialFactory`-style
creation); RuntimeLit remains the car-paint/legacy path.

Wiring note for whoever integrates: `PbrMaterialFactory` /
`ProceduralPbrTextures` currently always generate procedural sets.
Adopting fetched sets means a loader branch (e.g. `Resources.Load` —
which would require the folders under `Resources/`, or authored `.mat`
assets referencing the textures). That decision is deliberately **not**
made here; this slice only lands the assets + provenance.

### Commit the binaries or fetch in CI?

- If authored materials/prefabs reference these textures, **commit the
  fetched files + Unity-generated `.meta`** (CC0 explicitly allows
  redistribution). GUIDs then stay stable across clones.
- If a runtime loader resolves them by path/name, gitignore
  `unity_game/Assets/Afareet/Art/FreePBR/` and run the fetch script in
  CI before the Unity build. Do not gitignore while materials hold GUID
  references — a fresh clone would regenerate GUIDs and break them.

## Unity import settings (per map, after first import)

Unity generates `.meta` on first import; set these once per texture
(or via an Editor import preset/postprocessor in the wiring slice):

| Map | Texture Type | sRGB | Wrap | Mipmaps | Max size / compression |
|---|---|---|---|---|---|
| `_BC`, `_E` | Default | **On** | Repeat | On | 1024 (2048 hero road/facade on high tier), ASTC 6x6 Android / ASTC iOS |
| `_N` | **Normal map** | Off (forced) | Repeat | On | 1024, ASTC; "Create from Grayscale" **off** |
| `_Mask`, `_R`, `_AO`, `_M`, `_ARM` | Default | **Off** (linear data) | Repeat | On | 1024, ASTC 8x8 is fine for mask |
| `.hdr` | Default, **Texture Shape: Cube** only if baking a cubemap (see below); otherwise 2D | Off | Clamp | Off | 1024–2048 |

Anisotropy: 4–8 on road/sidewalk BC+N (grazing-angle street view),
1–2 elsewhere. Filter mode Trilinear.

Getting sRGB wrong is the classic failure: normal/roughness/AO/mask
imported as sRGB look washed-out and light wrong at night; albedo
imported linear looks too dark. The table above is the whole trick.

## HDRI without URP (built-in pipeline)

1. **Skybox**: create a material with shader `Skybox/Panoramic`, set
   the `.hdr` as its texture (Mapping: Latitude Longitude Layout,
   Image Type: 360 Degrees), assign to `RenderSettings.skybox`
   (Window → Rendering → Lighting → Environment, or from code).
   Exposure ~0.6–1.0 at night; tune against the existing grade.
2. **Reflections**: add a `ReflectionProbe` per stage area (or one
   large probe at stage centre), Type: Baked, and bake — the probe
   captures the skybox + scene, giving car paint / wet PBR surfaces a
   real night-city env instead of the shader's SH fallback. Cheaper
   alternative: bake the HDRI to a cubemap texture (Texture Shape:
   Cube, Mapping: Latitude-Longitude) and set Lighting →
   Environment Reflections → Source: Custom. Realtime probes are
   already gated by `MobileRenderQualityPolicy.realtimeReflectionProbes`
   — baked is the mobile-safe default.
3. **Ambient**: `CairoNightLightingPass` (and stage builders) currently
   force `AmbientMode.Trilight`. That keeps working with an HDRI
   skybox/reflection setup — ambient stays art-directed trilight, the
   HDRI only drives sky + specular env. Switching ambient to
   `AmbientMode.Skybox` is possible but changes the tuned night look
   and fights the existing passes; do it as a deliberate art change,
   not as part of importing the HDRI.
4. The planar-reflection pass (`_AfareetPlanarReflection`) is
   unaffected and remains the hero wet-road reflection; the HDRI env
   fills in where planar reflection doesn't reach (car body, facades).

## Run it (Walid / CI)

From the repo root, Python 3.8+, no dependencies (Pillow optional —
only used to pack `_Mask.png`; `pip install Pillow` recommended):

```bash
python3 tools/assets/fetch_free_pbr.py --dry-run   # URLs + sizes, no download
python3 tools/assets/fetch_free_pbr.py             # core sets, 1k (~27 MB)
python3 tools/assets/fetch_free_pbr.py --res 2k --include-optional
python3 tools/assets/fetch_free_pbr.py --only asphalt_road hdri_night_city
```

Then open `unity_game/` in Unity 6000.5.8f1 once (imports + generates
`.meta`), apply the import-settings table, and build materials per the
shader-binding table. Re-running the script is safe: Poly Haven files
are skipped when size+md5 match the API, ambientCG sets when the
sha256 manifest (`.fetch_manifest.json` in the output root) matches;
`--force` re-downloads everything.

Verification level of this slice: catalog IDs and licenses verified
against the live APIs/pages on 2026-12-30; `--dry-run` exercised for
all 10 sets; a real fetch of `asphalt_road` + `facade_glass` into a
scratch folder verified md5/CRC, mask packing, and idempotent re-run.
**Not** yet Unity-imported or device-verified — that gate is Walid's
local Unity import + playtest, same as the rest of the AAA waves.
