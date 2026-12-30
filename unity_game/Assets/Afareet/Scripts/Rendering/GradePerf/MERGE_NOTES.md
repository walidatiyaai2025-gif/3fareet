# GradePerf merge notes (worker 4/4, base 66989c2)

New files only. Nothing existing was edited. Integration is a small,
reviewable diff in three existing files + one config value. Original
grade/budgets only — quality bar is "rich night racer", no third-party
assets, names, UI or music anywhere.

## What was wrong (device video, 2026-12-30)

1. **Dark slab / washed**: Low tier config has
   `postProcessingEnabled: false`, so on Low the whole composite
   (grade, vignette, LUT) disappears. On High, ACES amount 1.0 + LUT
   amount 1.0 are blended full-frame in **gamma** space
   (`m_ActiveColorSpace: 0`): ACES(0.5)=0.616 lifts midtones toward
   grey and dulls emissive highlights; the flat shadow-tint addition
   greys blacks; contrast pivots at 0.5 and crushes shadows.
2. **Auto Low on capable devices**: `lowBelowSystemMemoryMb: 4096`
   compares against *usable* RAM (`SystemInfo.systemMemorySize`): a
   4 GB phone reports ~3.6 GB and hard-floors to Low; unlisted Mali
   models return Low outright in `DeviceTierPolicy.ClassifyGpu`;
   Apple GPUs fall to a fallback that needs shaderLevel ≥ 45 and
   graphicsMemory ≥ 2048 for High.

## Merge points (integrator)

### 1. `Scripts/Vehicle/AfareetPostFxPass.cs` (single post owner)
- Load shader `GradePerfGrade` instead of `AfareetPostFx`
  (`GradePerfMaterialBinder.ShaderResourcePath`). Same pass indices
  0/1/2 and uniform names, plus `_ShadowLift/_BlackPoint/_SplitTone/
  _AcesExposure/_AcesKnee`.
- Replace the grade-uniform block in `OnRenderImage` (the
  `_Exposure…_LutTex` lines) with one call:
  `GradePerfMaterialBinder.Apply(material, foldIn, exposureScale,
  saturationScale, bloomScale, blueTint, nitroBlend, guardrailStep)`
  where `foldIn = NightGradePolicy.FoldInFor(CurrentTier,
  CurrentStageId, ReducedMotion, PlayerPrefs grain toggle)`.
  Keep `_BloomTex/_BloomTint/_SpeedLines/_Flash/_Aspect` lines as-is;
  binder sets `_BloomIntensity/_Threshold` (drop the
  `advancedMerge` multipliers — fold-in values are absolute).
- Delete `advancedMerge` / `StageGraphicsProfiles.PostMergeFor` use
  and `AdvancedPostFxPass.CreateLut()` (binder caches per-stage LUTs).
  Do **not** stack `PostFxPolicy.GradeForStage` under the fold-in.
- Bloom RT sizing: use `PerfBudgetPolicy.ForTier(tier)` divisor /
  blur iterations / blur step (Ultra now distinct from High; pass
  count unchanged). `QualityTierBridge.VfxTier` clamp (Ultra→High)
  no longer needs to gate bloom.
- HDR: enable when budget.Bloom (Mid+); Low stays LDR single-pass
  **but composite grade stays on** (see config below).

### 2. `Resources/Config/runtime_builtin_quality_tiers.json`
- `low.postProcessingEnabled: true` (composite grade only; bloom is
  gated by budget). This is the single most visible fix for Low.
- Selection thresholds may stay for the legacy path, but Auto should
  call `AutoTierSuggestionPolicy.Suggest(gpu, sysMem, gfxMem,
  shaderLevel, processorCount)` and log `suggestion.ToLogLine(...)`.

### 3. `Scripts/Rendering/MobileRenderQualityController.cs`
- Auto ceiling from `AutoTierSuggestionPolicy` instead of
  `DeviceTierPolicy.Classify` (keep manual override + guardrail
  step-down/up exactly as-is).
- Tick `FpsGuardrailPolicy.Evaluate(p95Ms, targetFps, step, …)`
  alongside `DynamicResolutionPolicy`: ladder sheds grain/CA →
  bloom iteration → reflection rate/scale → cones/rain → glow cars,
  then escalates. Apply via `FpsGuardrailPolicy.ApplyStep(budget,
  step)`; pass `step` to the binder for grain/CA shedding.
- Reflection/volumetric/instancing configure calls read
  `PerfBudgetPolicy` (adds reflection RT caps 768×432/960×540/
  1280×720 and Mid half-rate reflections; other values match
  `AdvancedGraphicsPolicy`).

### 4. Settings UI (whoever owns it)
- Grain toggle → `NightGradePolicy.GrainEnabledKey`
  (`afareet.postfx.grain`, default on; reduced-motion overrides).
- FPS 30/60 choice already exists (`afareet.fps_target`); defaults
  Low 30 / Mid+ 60 via `PerfBudgetPolicy.ResolveTargetFps`.

### Already active without merge
`GradePerfPostGuard` self-installs and disables stacked
`AdvancedPostFxPass`/duplicate owners on MainCamera (log
`AFAREET_POST_OWNER_GUARD`). No visual change when already clean.

## Tier table (PerfBudgetPolicy)

| | Low | Mid | High | Ultra |
|---|---|---|---|---|
| FPS default | 30 | 60 | 60 | 60 |
| Render scale | .55–.80 | .60–.90 | .70–1.0 | .80–1.0 |
| Grade composite | ON | ON | ON | ON |
| Bloom | off | ÷4, 1 iter | ÷2, 2 iter | ÷2, 2 iter, wider step |
| Full-screen passes | 1 | 4 | 6 | 6 |
| Reflections | off | .35, ≤768×432, half-rate | .50, ≤960×540 | .65, ≤1280×720 |
| Volumetric cones | 0 | 12 | 24 | 40 |
| Instancing batch/cull | 512/90m | 768/130m | 1023/180m | 1023/240m |
| Rain particles/density | 0 | 450/.50 | 900/.85 | 1200/1.0 |
| Underglow cars | 1 blob | 3 blob | 6 + hero light | 8 + hero light |
| Headlight cones | 1 | 3 | 6 | 8 |
| Grain | off | .008 | .016 | .020 |

## Not verified
No Unity compile, no device FPS, no screenshot. Grade values are
pinned by CPU-mirror tests (`GradeRgb`) and numeric checks; the look
is only proven by a device build + screenshot vs concept (see
CONCEPT_ACCEPTANCE.md).
