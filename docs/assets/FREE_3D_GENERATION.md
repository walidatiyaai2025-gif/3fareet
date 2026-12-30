# Free 3D Generation for 3Fareet — Research & Pipeline (2025–2026)

> Scope: commercial Unity mobile game, **original content only**, **no paid
> accounts**, no API tokens/keys in chat or files. Researched 2026-12-30.
> Licenses/terms change — re-read the linked license before shipping an asset.
> This is research, not legal advice.
>
> **Honest headline:** free tools can get *close* to AAA-looking props and
> set-dressing, but no free image-to-3D model outputs a game-ready hero car.
> Raw output is a dense, blobby triangle soup with baked lighting, no clean
> topology, no separate wheels/glass/lights, and weak undersides. The AAA feel
> comes from the pipeline *around* the generator: good input art → generation →
> Blender cleanup/retopo/decimate → PBR material work → LODs → Unity lighting.
> Budget the cleanup time; it is not optional.

Project constraints that shape this doc:

- Unity 6000.5.8f1, project in `unity_game/`, **no URP in `Packages/manifest.json`**
  (Built-in render pipeline today). PBR maps (base color / roughness / metallic /
  normal) still work in Built-in Standard shader; do not assume URP Lit features.
- Binary assets cannot be snapshot-pushed to GitHub by the parent agent, so
  prefer **script-fetch / local generation**: commit the recipe (input image,
  seed/settings, cleanup script), generate the `.glb`/`.fbx` locally on Walid's
  machine, and keep binaries in Git LFS / release assets / local backup.
- The Muse VM (1.5 CPU / 6 GB RAM, no GPU) **cannot run any of these models**.
  Generation happens on Walid's Windows GCC machine or in a free web demo.

---

## 1. Ranked table

Quality = geometry + texture fidelity for a single object from one clean image,
judged for a mobile racing game (seen at speed, mostly rear 3/4 for cars).

| # | Tool | Free? | Commercial license? (weights/output) | GPU needed (local) | Quality | Verdict for 3Fareet |
|---|------|-------|--------------------------------------|--------------------|---------|---------------------|
| 1 | **TRELLIS.2-4B** (Microsoft) | Yes, open weights + free HF Space | **Yes — MIT, code AND weights**, worldwide, no cap. Keep MIT notice if redistributing code/weights. ⚠️ Default background-removal (BRIA RMBG-2.0) is CC BY-NC — see §2 | NVIDIA ≥24 GB VRAM, Linux only (officially); ~16 GB weights | Best free: native PBR GLB (base/rough/metal/opacity), 512³–1536³ | **Primary choice.** Use HF Space if no 24 GB card; avoid the NC background remover for commercial assets |
| 2 | **TRELLIS (v1) image-large** (Microsoft) | Yes, open weights + HF Space | **Yes — MIT code and weights** | NVIDIA, ~16 GB VRAM class (estimate; CUDA extensions required) | Very good, textured GLB, no true PBR split | Fallback if TRELLIS.2 too heavy; still MIT-clean |
| 3 | **Meshy free plan** (hosted) | 100 credits/mo, ~10 assets, 10 untextured Lite downloads/mo, no card | **Yes, with attribution — CC BY 4.0** ("Model created with Meshy – CC BY 4.0 License" in credits/store page). No API on free | None (web) | Good, game-oriented, quad/UV options on paid; free is limited | **Best zero-hardware option** for a few hero props, if attribution is acceptable. Rights follow plan at generation time |
| 4 | **SF3D / Stable Fast 3D** (Stability AI) | Yes, open weights | **Conditional — Stability AI Community License:** free commercial only if annual revenue < US$1M (all sources), must register + "Powered by Stability AI"; ≥$1M needs enterprise license. Outputs owned if compliant | ~6 GB VRAM class, Linux best, Windows experimental | Fast (0.5 s class), UV-unwrapped textured mesh, material params; geometry softer than TRELLIS.2 | Usable while under $1M, but registration + revenue cliff = future risk. Prefer MIT tools |
| 5 | **TripoSR** (Stability AI + Tripo/VAST) | Yes, open weights | **Yes — MIT code and weights**, no cap | ~5–6 GB VRAM; **can run CPU-only** (slow) | 2024-era: blobby, vertex-color-ish, weak detail, no PBR | **CPU fallback / batch blockout only.** Not hero quality. Cleanest license + lightest hardware |
| 6 | **Hunyuan3D 2.1 / 2.0** (Tencent) | Yes, open weights + HF Spaces | **⚠️ Conditional & territorial — Tencent Hunyuan 3D Community License:** royalty-free, Tencent claims no rights in outputs, BUT license **does not apply in EU, UK, South Korea** and §5(c) bans distributing outputs there; >1M MAU needs separate license; no training other AI on outputs | 2.1: 10 GB shape / 21 GB paint / 29 GB both (split stages on 24 GB). 2.0: 6 GB shape / 16 GB total | Excellent shape + PBR paint, arguably #1/#2 quality | **Do NOT ship in a global store release** unless EU/UK/KR are excluded from distribution. Fine for internal prototyping/comparison only |
| 7 | **InstantMesh** (Tencent ARC) | Yes, open weights | **⚠️ Trap:** InstantMesh code/weights Apache-2.0, BUT default pipeline downloads **Zero123++ v1.2 weights under CC-BY-NC 4.0** ("cannot use in a commercial product pipeline") | NVIDIA ~12–16 GB class | Good 2024 multi-view mesh, vertex colors or texmap OBJ | **Avoid for commercial assets** unless Zero123++ stage is replaced with a commercially-licensed view generator and that is documented |
| 8 | **Tripo (hosted platform)** | ~200 credits/mo free | **No — free output is public + non-commercial**, and upgrading later does not convert free outputs. Commercial = paid plan | None (web) | Very good | **Not usable free for this game.** Do not confuse with MIT TripoSR (#5) |
| 9 | **Rodin / Hyper3D (hosted)** | Free previews, 10 private assets, legacy-model exports only | **No (free)** — commercial/"any use" starts on paid Creator; free exports limited to legacy models | None (web) | Excellent hero quality (paid) | **Not usable free for this game** |
| — | **Blender procedural + CC0 libraries** (Poly Haven etc.) | Yes | Blender GPL (output is yours); CC0 assets commercial, no attribution (verify per-asset) | Any | Depends on skill/scripts; perfect topology/UVs | **Always-on baseline**, especially buildings/roads. Often beats AI for architecture (see §3) |

### License distinctions that actually matter

- **Code license ≠ weights license ≠ output rights ≠ dependency licenses.**
  Check all four. TRELLIS.2 is MIT/MIT, but its *default pipeline* pulls
  BRIA RMBG-2.0 (CC BY-NC 4.0, commercial use needs a BRIA agreement) for
  background removal, and DINOv3 under Meta's DINOv3 license. Solution: feed
  TRELLIS.2 an image that already has transparency / clean background prepared
  with a permissive tool (e.g. BiRefNet MIT, or manual cutout in GIMP/Blender),
  so the NC component never touches a shipped asset. Same pattern kills
  InstantMesh (Apache-2.0 shell, NC Zero123++ core).
- **"Open-source" marketing ≠ OSI license.** Hunyuan3D and SF3D are
  community-license open *weights* with territory/revenue conditions.
- **Hosted free tiers license the output, not the tool.** Meshy free = CC BY 4.0
  (commercial OK + attribution). Tripo/Rodin free = non-commercial / no current
  export. Rights are fixed at generation time; upgrading later generally does
  not retro-fix free outputs (explicit in Tripo's terms).
- **Input image rights are on us.** Only generate from original concept art /
  photos we own. A model generated from someone else's car photo/artwork is
  not "original content" regardless of the tool's license, and real car
  badges/designs are trademark/trade-dress risks. Design fictional cars.

---

## 2. Hardware reality

| Environment | What runs |
|---|---|
| Muse VM (1.5 CPU, 6 GB, no GPU) | Nothing here. Docs/scripts/Blender-headless procedural only |
| Windows PC, no/weak GPU (<6 GB VRAM) | HF Space TRELLIS.2 (browser, ZeroGPU quota/queue), Meshy free (web), TripoSR on CPU (slow, blockout), Blender procedural |
| NVIDIA 6–12 GB VRAM | TripoSR, SF3D, Hunyuan3D 2.0 shape / 2.1 shape-only (prototype only, license §1) |
| NVIDIA 16 GB VRAM | + TRELLIS v1, Hunyuan 2.0 shape+texture (prototype only) |
| NVIDIA ≥24 GB VRAM + Linux/WSL2 | **TRELLIS.2 local** (official: Linux, CUDA 12.4, verified A100/H100; Windows native not documented — use WSL2), Hunyuan 2.1 split-stage (prototype only) |

Run `tools/assets/free3d/requirements-check.py` on the target machine first —
it prints exactly which rows above are feasible there. No tokens/keys needed.

Hugging Face Spaces: the official `microsoft/TRELLIS.2` Space was reported live
on ZeroGPU with no login/credits and free textured GLB export, subject to a
daily quota and shared queue (checked 2026-12-28 by source below). A free HF
account raises quota but is **not required**; do not put any HF token in the
repo. Space availability/quota can change without notice — treat it as a
convenience, not infrastructure. Same for Hunyuan Spaces (and their output
inherits the Hunyuan territory license).

---

## 3. Recommended pipeline

### Hero car (player + rivals)
Do **not** ship a raw AI mesh as the hero car. Wheels must spin/steer, glass
and lights need separate materials, paint needs a clean metallic/roughness
response, and AI undersides/rear ends are unreliable at chase-cam distance.

1. **Original concept:** fictional car, 3/4 front + side + rear reference
   images we own (drawn/generated concept art, no real badges). One clean
   object, plain background, even lighting, no ground shadow baked in.
2. **Generate base form:** TRELLIS.2 (HF Space or local ≥24 GB) at 1024³
   (1536³ for hero if quota/VRAM allows), input pre-cut with transparency to
   skip BRIA RMBG-2.0. Export GLB with PBR maps.
3. **Blender cleanup (the AAA step):** import GLB → fix scale/orientation
   (forward = +Z in Unity, ground at y=0) → delete interior/underside garbage →
   separate wheels (replace with clean lathe-modeled wheel+tire, 4 instances),
   glass, lights, spoiler as own meshes/materials → decimate/retopo body to
   target (hero ≤30–50k tris LOD0 mobile, rivals ≤15–25k; LOD1 ~50%, LOD2 ~25%)
   → smart UV / re-unwrap panels → bake/repaint PBR (paint: metallic ~0.9,
   roughness 0.25–0.4 with clearcoat feel via env reflections; trim/tire
   roughness 0.8+) → check normals, no baked headlight glow.
4. **Unity import:** FBX (or GLB via a glTF importer — none in manifest today,
   so **FBX from Blender is the zero-dependency route**) into
   `unity_game/Assets/...`, Built-in Standard shader materials, prefab with
   LODGroup, wheel pivots at hub centers, simple box colliders (never mesh
   collider on the body for the player car).
5. **Record provenance** next to the recipe: tool + version, date, input image
   path, settings, license (MIT), cleanup steps. Commit recipe + input image;
   binary via LFS/release/local backup per repo policy.

If TRELLIS.2 is unavailable: Meshy free (accept CC BY attribution) for the base
form, same Blender cleanup. TripoSR/SF3D only for background traffic cars at
distance, after heavy decimation.

### Buildings / Cairo environment
AI generation is the *wrong* tool for whole buildings (warped windows, no
repeatable floors, huge textures). Use it for **props**: kiosks, signs (blank —
add Arabic text ourselves as textures/decals), AC units, barriers, palms,
street furniture, hero landmarks as one-off set pieces.

1. Buildings: modular procedural kits in Blender (scripted floor/window grids,
   shared trim-sheet/atlas textures, vertex-color variation) — crisp, cheap,
   instancing-friendly, perfectly UV'd. This is how mobile racers hit "AAA".
2. Props/landmarks: TRELLIS.2 → Blender decimate to ≤2–5k tris (small props),
   one 512–1024 texture, LOD + distance culling.
3. Textures: CC0 PBR sets (verify per-asset license) + our own painted signs;
   keep texture budget mobile-first (ASTC, mipmaps, atlases over many materials).

### What "AAA quality, free" realistically means
Achievable: strong silhouettes, PBR materials, good lighting/post, dense
set-dressing, clean LODs, 60 fps. Not achievable free: hand-sculpted hero
topology, scanned-quality interiors, per-panel damage. Spend effort on
lighting, materials, and cleanup — that is where players perceive quality.

---

## 4. Exact steps for Walid (Windows GCC machine)

### Step 0 — Check the machine (2 min, no installs)
```powershell
python tools\assets\free3d\requirements-check.py
```
Read the "Feasible on this machine" list. It needs only Python 3.8+ stdlib.

### Path A — No/weak GPU (start here, $0, no signup required)
1. Prepare input: original car/prop concept image, single object, plain
   background, ideally PNG with transparency (cut out in GIMP/Blender).
2. Open the official TRELLIS.2 Hugging Face Space
   (`huggingface.co/spaces/microsoft/TRELLIS.2`), upload, generate, download GLB.
   Expect queue/daily ZeroGPU quota; retry off-peak. No account needed;
   a free account only raises quota — never paste a token into chat/repo.
3. (Optional, few assets) Meshy free plan in browser; save the CC BY 4.0
   attribution line for the game credits if any Meshy asset ships.
4. Blender cleanup per §3 → export FBX → Unity prefab + LODGroup → playtest.

### Path B — NVIDIA ≥24 GB VRAM (local TRELLIS.2, no queue)
Officially Linux-only: use **WSL2 Ubuntu** on Windows.
```bash
# in WSL2, check first:
nvidia-smi            # must show >= 24 GB VRAM
python3 tools/assets/free3d/requirements-check.py
# then follow Microsoft's TRELLIS.2 README exactly (CUDA 12.4, conda env);
# weights are ~16 GB download — do this on Walid's machine, not in Muse VM.
# Feed pre-cut transparent PNGs so BRIA RMBG-2.0 (CC BY-NC) is never invoked.
```
Stop-on-failure: if `nvidia-smi` shows <24 GB or CUDA setup fails twice,
fall back to Path A instead of burning hours — output quality is identical.

### Path C — CPU-only fallback (blockout/background assets)
TripoSR (MIT) runs CPU-only, slowly, at blockout quality:
```bash
python3 tools/assets/free3d/requirements-check.py   # confirms CPU route
# clone VAST-AI-Research/TripoSR, follow its README, run.py --device cpu
# expect minutes per asset, blobby mesh -> Blender decimate -> distant traffic/props only
```
Plus Blender procedural buildings (§3), which need no GPU at all and are the
recommended route for architecture regardless of GPU.

### Every asset, before it ships
- [ ] Input image is original/owned; no real badges or copied designs
- [ ] Tool + license recorded (MIT / CC BY attribution / etc.), no NC component used
- [ ] Blender: scale/orientation, separate wheels/glass/lights, tri budget, UVs, PBR
- [ ] Unity: FBX import, Standard materials, LODGroup, colliders, device playtest
- [ ] Recipe committed; binary stored per repo policy (LFS/release/local)

---

## 5. Pitfalls

- **Hunyuan territory trap:** best-looking free output, but shipping it in
  EU/UK/South Korea stores is unlicensed under its own terms. Global release
  ⇒ don't build the asset library on it.
- **NC dependencies inside permissive tools:** BRIA RMBG-2.0 in TRELLIS.2,
  Zero123++ in InstantMesh. Pre-cut inputs / replace the stage, document it.
- **Free-tier hosted output:** Tripo/Rodin free ≠ commercial; Meshy free =
  CC BY attribution forever for those assets. Screenshot/save terms at
  generation date.
- **SF3D revenue cliff + registration:** fine today, a liability at $1M revenue.
- **Topology/UV reality:** raw GLBs are 100k–1M+ tris, one material, baked
  shading, mirrored/asymmetric details, fused wheels. Uncleaned = slow,
  ugly under Unity lighting, unusable for animation/steering.
- **No URP in manifest:** don't follow URP-only tutorials/materials; Built-in
  Standard + good env lighting first, URP migration is a separate decision.
- **GLB import:** no glTF package in manifest → FBX from Blender, or adding a
  glTF importer is its own reviewed change.
- **Spaces are not infrastructure:** quota, queue, downtime, terms can change;
  keep input images + settings so any asset can be regenerated locally.
- **Text/logos in generated textures** come out garbled — generate blank,
  add real Arabic signage ourselves.
- **Don't download large weights in the Muse VM** (6 GB RAM, no GPU) and
  **never commit tokens/keys** for HF/Meshy/etc. Local generation needs none.

---

## 6. Sources (checked 2026-12-30 via web search; re-verify before shipping)

- TRELLIS / TRELLIS.2 MIT (code + weights), BRIA RMBG-2.0 CC BY-NC caveat,
  HF Space free/ZeroGPU, 24 GB Linux requirement:
  https://starterloot.com/guides/is-hunyuan3d-or-trellis-2-free-for-commercial-use/
  https://starterloot.com/guides/how-to-use-trellis-2-for-free/
  https://cloudgpu.app/guides/how-much-vram-for-trellis-2-and-which-cloud-gpu-to-rent
- Hunyuan3D 2.0/2.1 Community License (EU/UK/KR exclusion, 1M MAU, output
  rights) and VRAM (2.1: 10/21/29 GB; 2.0: 6/16 GB):
  https://open.windriver.com/info/uni-license-list/licenses/tencent-hunyuan-3d-2.0-cla.html
  https://digialps.com/is-hunyuan-3d-free/
  https://graphiccardprices.com/guides/hunyuan3d-gpu-requirements/
- TripoSR MIT code + weights, CPU-capable:
  http://stability.ai/news-updates/triposr-3d-generation
  https://vram16.ullu-egg.com/en/models/triposr/
- SF3D Stability AI Community License (<$1M, registration, enterprise above):
  https://huggingface.co/stabilityai/stable-fast-3d
  http://stability.ai/license
- InstantMesh Apache-2.0 + Zero123++ CC-BY-NC dependency trap:
  https://www.aipotluck.org/product/instantmesh
  https://globalaiproductindex.com/products/instantmesh/
- Meshy free plan (100 credits, CC BY 4.0 commercial with attribution, no API):
  https://docs.meshy.ai/en/webapp/pricing
  https://help.meshy.ai/en/articles/16102098-can-i-use-meshy-assets-commercially
- Tripo / Rodin free tiers non-commercial / legacy-export only:
  https://almighty.you/blog/ai-3d-model-generator-commercial-use-licenses-compared
  https://bestai3dmodeler.com/tripo-vs-rodin.html
