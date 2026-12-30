# Procedural asset kit — review candidates (U3D-ASSET-001/003/005)

Regenerate deterministically (stdlib Python, no Blender required; OBJs open in
Blender/Unity for review):

```bash
python3 tools/blender/generate_afareet_asset_kit.py --out docs/assets
python3 tools/blender/validate_afareet_asset_kit.py --root docs/assets
python3 -m unittest tools.blender.tests.test_afareet_asset_kit
```

Contents: three seeded Cairo facade variants (`SM_Env_CairoFacade_B/C/D`,
LOD0–2: balconies+rails, AC units, shutters, blank emissive sign band,
awnings, shopfront, cornice/parapet, roof tank/bulkhead/dishes) and an
original hero aero/detail kit (`SM_Vehicle_HeroDetailKit`, LOD0–1: splitter,
canards, skirts, mirrors, wing, diffuser+fins, hood vents, arch lips, lamp
housings). Budgets/provenance/hashes: `asset_kit_manifest.json`.

**Gate:** everything here is `reviewState: candidate`. It is not production,
authored, or device-verified art. Owner/art-director visual approval, Unity
import (shared materials, colliders, LODGroup), screenshot and real-device
evidence (Codex) are required before any runtime promotion.
