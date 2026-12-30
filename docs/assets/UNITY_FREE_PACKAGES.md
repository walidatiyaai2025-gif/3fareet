# Unity free packages / features for 3Fareet — evaluation

- **Date / baseline:** 2026-12-30, repo HEAD `01b03ba`, Unity **6000.5.8f1**, project `unity_game/`.
- **Current manifest (read, not changed):** `com.unity.collab-proxy 2.13.5`,
  `com.unity.ide.visualstudio 2.0.26`, `com.unity.inputsystem 1.19.0`,
  `com.unity.test-framework 1.7.0`, `com.unity.ugui 2.5.0`, plus `com.unity.modules.*`
  (incl. `modules.adaptiveperformance`). No URP, no Cinemachine, no Shader Graph.
- **Constraint:** free only, commercial use. No paid Asset Store assets are recommended here.
- **Companion file:** `tools/assets/unity_packages_proposal.json` — adopt-now manifest
  additions only. This document does **not** change `manifest.json`.

## Bottom line

1. **Adopt now (pipeline-agnostic, low risk):** Cinemachine, ProBuilder,
   Memory Profiler, Profile Analyzer. Plus use what is already free/built-in:
   Profiler, Frame Debugger, TextMeshPro (already inside uGUI 2.5), Adaptive
   Performance module (already in the manifest).
2. **URP verdict: LATER — planned, gated migration, not now.** URP is the right
   long-term pipeline (Built-in was deprecated in Unity 6.5), but migrating
   mid-polish would invalidate the existing custom post FX / planar reflections /
   volumetric work and the current look/perf baseline before it has even passed a
   device FPS gate. Do a time-boxed spike on a branch after the Built-in build is
   device-verified; merge only if it beats Built-in on the same device, same route.
3. **Skip:** HDRP (no Android/iOS), Terrain Tools for now (city tracks, no Terrain),
   VFX Graph until/unless URP lands, Addressables until content/build size forces it.

> Correction to a common assumption: Shader Graph does **not** strictly require
> URP/HDRP — since 2021.2 it has a Built-in target — but Unity documents that
> support as compatibility-only: no feature updates, and **GPU Instancing does not
> work with Shader Graph shaders in Built-in**. 3Fareet relies on instanced props,
> so Shader Graph in Built-in is a trap; it only pays off under URP.
> Source: https://docs.unity.cn/Packages/com.unity.shadergraph@17.5/manual/install-shader-graph.html

## License / free-tier note (applies to every row below)

- All packages below are Unity first-party packages, free to use commercially under
  the Unity Companion License / Unity Editor Software Terms; there is no per-package
  fee, royalty, or runtime fee (the Runtime Fee was cancelled).
- **Unity Personal is free while Total Finances (gross revenue + funding) are
  ≤ US$200,000 in the most recent trailing 12 months.** Above that threshold Unity
  Personal may not be used at all (even for prototyping) and a Pro seat is required.
  Track this before launch revenue, not after.
  Sources: https://unity.com/legal/editor-terms-of-service/software ·
  https://support.unity.com/hc/en-us/articles/30322080156692-Cancellation-of-the-Runtime-Fee-and-Pricing-Changes
- "Free package" ≠ free content: samples/third-party assets inside a package can carry
  their own licenses — check before shipping sample scenes/textures.

## Package table

Version = version verified as *released for / shipped with Unity 6000.5* where a
source says so; otherwise flagged **UNVERIFIED for 6000.5** (confirm in Package
Manager on 6000.5.8f1 before pinning — do not trust this table alone).

| Package (id) | Version for 6000.5 | Free / license | Pipeline requirement | Verdict | Why / notes |
|---|---|---|---|---|---|
| Universal RP (`com.unity.render-pipelines.universal`) + SRP Core | 17.5.0 — core package, fixed to Editor; 17.5 line confirmed via Shader Graph/VFX/SRP Core 17.5 docs, exact URP patch **partly unverified** from official page | Free, Companion | Is the pipeline | **Later** (gated spike) | SRP Batcher, RenderGraph, Volume post, decals, Forward+, future support. Migration cost below. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-core |
| Shader Graph (`com.unity.shadergraph`) | 17.5.0, core package | Free, Companion | URP/HDRP for full support; Built-in = compatibility-only, no GPU instancing | **Later** (with URP) | Visual shaders for paint/wet asphalt/neon. Do not author production Built-in graphs. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-core/com-unity-shadergraph |
| Visual Effect Graph (`com.unity.visualeffectgraph`) | 17.5.0, core package | Free, Companion | URP/HDRP only; mobile URP support still maturing | **Later** (with URP) | GPU particles (rain, sparks, spirit trails). Built-in Particle System stays the mobile-safe default. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-core/com-unity-visualeffectgraph |
| Cinemachine (`com.unity.cinemachine`) | **3.1.8 released for 6000.5** ✅ | Free, Companion | Any (Built-in OK) | **Adopt now** | Chase/replay/menu cameras, impulse shake over bumps, blends. Replaces hand-rolled camera damping. Note: becomes a core package in 6.6 — no action needed now. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-safe/com-unity-cinemachine |
| ProBuilder (`com.unity.probuilder`) | 6.1.4 is latest seen (released for 7000.0; 6.1.0–6.1.4 listed under 6000.0) — **UNVERIFIED for 6000.5** ⚠️ | Free, Companion | Any (editor tooling) | **Adopt now** (verify pin first) | Greybox/edit Cairo blocks, ramps, barriers in-editor; export/keep meshes. Editor-only cost, zero runtime risk if meshes are baked. https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/packages-all/pack-safe/com-unity-probuilder |
| Profiler (built-in) | Built into Editor | Free | Any | **Adopt now** (no package) | CPU/GPU/Rendering/Memory modules, Highlights target-FPS module. Workflow below. https://docs.unity.com/en-us/engine/6000.5/manual/analysis/profiler/introduction |
| Frame Debugger (built-in) | Built into Editor | Free | Any (incl. Built-in) | **Adopt now** (no package) | Per-drawcall inspection: overdraw, reflection/volumetric passes, batching breaks. https://docs.unity.com/en-us/engine/6000.5/manual/analysis/graphics-performance-profiling/profile-rendering |
| Memory Profiler (`com.unity.memoryprofiler`) | **1.1.12 released for 6000.5** ✅ (1.2.x also listed) | Free, Companion | Any | **Adopt now** | Snapshot diffs for texture/mesh memory across 5 stages; find leaks between races. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-safe/com-unity-memoryprofiler |
| Profile Analyzer (`com.unity.performance.profile-analyzer`) | **1.2.4 released for 6000.5** ✅ (Unity docs mirror) | Free, Companion | Any | **Adopt now** | Median/p95 frame stats + compare two Profiler captures (before/after a change, Built-in vs URP spike). https://docs.unity.cn/6000.5/Documentation/Manual/com.unity.performance.profile-analyzer.html |
| TextMeshPro (inside `com.unity.ugui`) | Already have ugui **2.5.0**, shipped alongside 6000.5 ✅; TMP merged into uGUI in 2.0 | Free, Companion | Any | **Already adopted** — do not add `com.unity.textmeshpro` (deprecated) | SDF text for HUD/menus. Still import TMP Essential Resources if not present; keep existing Arabic shaping layer (TMP RTL support is limited). https://docs.unity3d.com/Packages/com.unity.ugui@2.5//changelog/CHANGELOG.html |
| Addressables (`com.unity.addressables`) | **UNVERIFIED for 6000.5** ⚠️ (2.9.1 released for 6000.4; 2.11.2 for 6000.6 — no 6000.5 pin found) | Free, Companion (CCD hosting is a paid service — not needed for local bundles) | Any | **Later** | Only when APK/AAB size, Play Asset Delivery, or downloadable stages force it. Today it means reworking `Resources/` loading + build pipeline for no player-visible gain. https://docs.unity3d.com/6000.4/Documentation/Manual/com.unity.addressables.html |
| Burst (`com.unity.burst`) | **1.8.31 released for 6000.5** ✅ | Free, Companion | Any | **Later** (with Jobs) | Adding Burst alone does nothing; adopt together with a jobified hot path (traffic, instancing culling, rival AI). Costs build time/AOT size. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-safe/com-unity-burst |
| Jobs / Collections | Job System is core; Collections exact 6000.5 pin **UNVERIFIED** ⚠️ | Free, Companion | Any | **Later** (with Burst) | Same trigger as Burst. Do not add Entities/ECS for this game. |
| Adaptive Performance | Already in manifest as `com.unity.modules.adaptiveperformance 1.0.0`; standalone package moved into the module (6.0.0 changelog) | Free, Companion | Any (render scalers richest under URP) | **Already adopted** — do not add `com.unity.adaptiveperformance 5.1.x` | Thermal/bottleneck feedback to drive existing quality tiers on Android. Verify an Android provider is enabled in Project Settings; iOS support is narrower. https://docs.unity3d.com/Packages/com.unity.adaptiveperformance@6.0//changelog/CHANGELOG.html |
| Terrain Tools (`com.unity.terrain-tools`) | **5.3.4 released for 6000.5** ✅ | Free, Companion | Any | **Skip for now** | Tracks are urban/procedural; no Unity Terrain in evidence. Revisit only for a Giza/desert stage built on Terrain. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-safe/com-unity-terrain-tools |
| FBX Exporter (`com.unity.formats.fbx`) | **5.1.7 released for 6000.5** ✅ | Free, Companion | Any (editor only) | **Later** (optional) | Round-trip ProBuilder/Unity meshes to Blender. Add when an artist workflow actually needs it; harmless but pointless today. https://docs.unity.com/en-us/engine/6000.5/manual/packages-list/packages-all/pack-safe/com-unity-formats-fbx |
| HDRP (`com.unity.render-pipelines.high-definition`) | 17.5 line, core | Free, Companion | HDRP only | **Skip** | No Android/iOS support — wrong pipeline for a mobile racer, regardless of looks. https://docs.unity.com/en-us/engine/6000.5/manual/render-pipelines/choose-a-render-pipeline/feature-comparison |

## URP migration: benefit vs cost

**Benefits (real, but not automatic FPS):** actively developed pipeline (Built-in
deprecated in 6.5, supported with bug fixes through the 6.7 LTS lifecycle);
SRP Batcher + RenderGraph pass culling; native Volume post (bloom, tonemapping,
color grading) replacing hand-rolled post; full Shader Graph + VFX Graph;
decals, Forward+ many-lights (Cairo night!), Adaptive Probe Volumes; better
long-term Asset Store/free-sample compatibility.
Sources: https://docs.unity.com/en-us/engine/6000.5/manual/render-pipelines/choose-a-render-pipeline/feature-comparison ·
https://docs.unity.com/en-us/engine/6000.7/manual/whats-new/unity65

**Costs / risks specific to this repo:**

1. **19 custom shaders** sit in `unity_game/Assets/Afareet/Resources/` alone
   (PBR, Lit, Glass, PostFx, AdvancedPost, VolumetricCone, GlowCone, Trail,
   SoftParticle, wet-asphalt/neon set, car paint/glow/speed-lines, grade…).
   Unity is explicit: custom Built-in shaders **cannot be auto-converted**;
   materials turn pink; surface shaders are unsupported in URP; each shader must
   be rewritten (HLSLPROGRAM + URP `Core.hlsl`, `UnityPerMaterial` CBUFFER for
   SRP Batcher) or recreated in Shader Graph.
   https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@12.1/manual/upgrading-your-shaders.html
2. **Render-hook C# must be re-architected:** `AdvancedPostFxPass`,
   `PlanarReflectionPass`, `VolumetricLightPass`, `CairoNightLightingPass`
   (Built-in camera callbacks / `Graphics.Blit` style) become URP Renderer
   Features on the RenderGraph API (legacy RenderGraph API is obsolete in 6.5).
   Planar reflections + volumetrics are the two hardest, most perf-sensitive.
3. **Look re-tune everywhere:** lighting model, fog, shadows, tonemapping and
   color space response differ; all 5 stages + menu/garage need a visual pass.
   The Render Pipeline Converter only converts Unity's own Built-in materials
   and makes irreversible changes — branch + backup mandatory.
4. **Perf is a re-baseline, not a guarantee:** SRP Batcher helps CPU draw cost;
   URP's intermediate textures / post can hurt tile-based mobile GPUs at High.
   Quality tiers (`QualityTierContract`, dynamic resolution, FPS guardrails)
   must be re-mapped to URP assets per tier and re-measured on device.
5. **Instancing/material-property changes:** instanced props must be SRP-Batcher
   compatible or deliberately excluded; per-instance data paths need rework.
6. **Schedule risk:** this is a multi-slice wave (shaders → passes → materials →
   lighting → perf) that blocks visual polish sign-off while it runs. Doing it
   before the current build passes a device gate means debugging two unknowns.

**Verdict:** stay Built-in for the current milestone; schedule URP as its own
gated wave (below). If the spike cannot match Built-in FPS + look on the target
devices, shipping on Built-in within the 6.7 LTS support window is legitimate.

## Recommended phased plan

- **Phase 0 — now (this proposal):** add Cinemachine 3.1.8, ProBuilder (pin =
  version Package Manager shows as released for 6000.5; expected 6.1.x),
  Memory Profiler 1.1.12, Profile Analyzer 1.2.4. No pipeline change, no
  runtime behaviour change until Cinemachine cameras are actually wired in
  behind the existing camera rig (keep a fallback toggle for one milestone).
- **Phase 1 — measure:** run the Profiler workflow below on real devices;
  record Built-in baselines per stage/tier. This baseline is the URP gate.
- **Phase 2 — URP spike (branch, time-boxed):** install URP 17.5 core package,
  run Render Pipeline Converter on a copy, rewrite the 19 shaders (Shader Graph
  where sensible), port planar reflection + volumetric + post to Renderer
  Features / Volume, re-tune one stage (Nile Corniche) end-to-end.
  **Gate:** same device/route — High ≥55 FPS and Mid ≥30 FPS, look approved
  side-by-side, APK size and load time not regressed. Fail = discard branch.
- **Phase 3 — only if spike passes:** roll URP to remaining stages, then adopt
  Shader Graph authoring + VFX Graph for rain/sparks/spirits; re-run full QA.
- **Phase 4 — when triggered, not before:** Burst+Jobs for a profiled CPU hot
  path; Addressables when build size / Play Asset Delivery / DLC stages require
  it (pin the then-current 6000.5-verified version); FBX Exporter when an artist
  round-trip is needed; Terrain Tools only for a Terrain-based stage.

## Profiler workflow for the FPS gate (High ≥55, Mid ≥30)

Frame budgets: **High ≥55 FPS ⇒ ≤18.2 ms/frame; Mid ≥30 FPS ⇒ ≤33.3 ms/frame**
(CPU active and GPU each below budget — check the Highlights module).

1. **Build correctly:** Development Build + Autoconnect Profiler (or
   `adb forward` + attach), IL2CPP, same quality tier/settings as release,
   vsync/target FPS set as in production. Never gate on Editor Play mode.
2. **Fixed route:** same stage, car, camera, time-of-day, traffic density;
   60 s run incl. worst corner (dense neon + reflections). Record device model,
   Android version, thermal state; start cool, note throttling on repeat runs.
3. **Capture:** Profiler CPU + GPU + Rendering + Memory modules; enable
   Highlights with target 55 (High) / 30 (Mid). Save the `.data` capture per
   stage/tier/device — these are the regression artifacts.
4. **Judge by percentiles, not averages:** Profile Analyzer median + p95 frame
   time and % frames over budget. Gate: p95 within budget and no sustained
   (>2 s) below-gate stretch; isolated load hitches logged separately.
5. **Diagnose in order:** Highlights says CPU- or GPU-bound → CPU: Timeline
   (scripts/physics/GC allocs — zero per-frame GC in race), Rendering module
   (batches/draw calls, SRP/instancing breaks) → GPU: Frame Debugger on the
   worst frame (overdraw, planar-reflection render, volumetric/post passes,
   shadow cascades) → Memory Profiler snapshot before/after a race and after
   returning to menu (leak = snapshot diff growth).
6. **Compare, don't eyeball:** every perf change ships with Profile Analyzer
   A/B (baseline vs new) on the same route; a change that wins average FPS but
   loses p95 is a regression.
7. **Record:** stage, tier, device, build SHA, median/p95 FPS, worst-frame
   cause, capture file path — in the PR/handoff, labelled Built vs
   Device Verified per repo rules. Emulator/Editor numbers never pass the gate.

## Version-verification status

- **Verified for 6000.5 from Unity docs:** Cinemachine 3.1.8, Memory Profiler
  1.1.12, Profile Analyzer 1.2.4, Burst 1.8.31, Terrain Tools 5.3.4,
  FBX Exporter 5.1.7, uGUI 2.5.0 (shipped with 6000.5), Shader Graph/VFX Graph/
  SRP Core 17.5 core line, Adaptive Performance module move.
- **UNVERIFIED for 6000.5 (flagged in table, confirm in Package Manager):**
  ProBuilder exact pin (6.1.4 seen for 7000.0 / listed under 6000.0),
  Addressables exact pin (no 6000.5 released version found),
  Collections exact pin, URP exact patch beyond the 17.5.0 core line.
- Nothing here was installed or compiled; versions are documentation-verified
  only, not device-verified.
