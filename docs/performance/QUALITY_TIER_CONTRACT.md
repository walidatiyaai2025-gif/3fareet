# Quality Tier Contract (AAA uplift, worker 6)

Runtime quality for built-in RP. Source of truth for values:
`unity_game/Assets/Afareet/Resources/Config/runtime_builtin_quality_tiers.json`
(schema v2). Frame/memory pass-fail budgets stay in `UNITY_DEVICE_TIERS.md`;
this doc is the runtime contract other systems code against.

## How other systems plug in (env/art, cars, VFX, traffic)

```csharp
using Afareet.Rendering;
var budget = MobileRenderQualityController.CurrentBudget; // QualityTierBudget
MobileRenderQualityController.TierChanged += b => ApplyBudget(b);
```

- Read `CurrentBudget` at spawn/build; subscribe to `TierChanged` for live
  changes (manual settings change or Auto guardrail step). Unsubscribe on destroy.
- Do **not** read `QualitySettings` directly, keep local tier tables, or
  hardcode per-tier numbers in feature code. If a budget you need is missing,
  add a field to the profile + JSON + `QualityTierBudget` (monotonic
  Low ≤ Medium ≤ High ≤ Ultra, enforced by `ValidateConfig`).
- Budget fields: `PixelLightCount`, `VertexLightBudget`, `ShadowDistanceMeters`,
  `SoftShadows`, `PostProcessingEnabled`, `PostResolutionScale`,
  `TrafficDensityScale`, `MaxTrafficVehicles`, `EnvDetailDistanceMeters`,
  `PropCullDistanceMeters`, `TrafficCullDistanceMeters`,
  `ParticleBudgetScale`, `MaxParticles`, `LodBias`, `MaximumLodLevel`,
  `TargetFps`, render-scale range.
- Post: built-in RP ships no post package yet. The VFX owner gates its blit
  chain on `PostProcessingEnabled` and renders it at `PostResolutionScale`.
- Traffic/VFX scale authored counts by the `*Scale` fields and hard-cap at
  the `Max*` fields. Env/art culls props beyond `PropCullDistanceMeters`;
  the controller already caps camera far clip at `EnvDetailDistanceMeters`.

## Tiers and budgets

| Budget | Low | Medium | High (Adreno 710 target) | Ultra |
|---|---:|---:|---:|---:|
| Default FPS target | 30 | 60 | 60 | 60 |
| Render scale (DRS range) | 0.80 (0.55–0.80) | 0.90 (0.60–0.90) | 1.00 (0.70–1.00) | 1.00 (0.80–1.00) |
| Pixel / vertex lights | 2 / 8 | 4 / 12 | 6 / 16 | 8 / 24 |
| Shadows | 35 m hard, 0 casc. | 55 m soft, 2 casc. | 75 m soft, 4 casc. | 100 m soft, 4 casc. |
| AA / aniso / LOD bias | 0 / off / 0.75 | 2× / on / 1.0 | 4× / force / 1.25 | 4× / force / 1.5 |
| Post (enabled @ res scale) | off | on @ 0.5 | on @ 0.75 | on @ 1.0 |
| Traffic density / max vehicles | 0.45 / 8 | 0.70 / 14 | 0.90 / 20 | 1.0 / 26 |
| Env detail / prop cull / traffic cull | 240 / 120 / 160 m | 340 / 180 / 220 m | 460 / 260 / 300 m | 600 / 360 / 400 m |
| Particles (scale / max) | 0.35 / 800 | 0.60 / 2000 | 0.85 / 4000 | 1.0 / 7000 |

## Selection, override, guardrails

- **Auto** (default): `DeviceTierPolicy` parses the GPU model numerically
  into bands (Adreno ≥735 → Ultra, 650–734 → High incl. the 710 target,
  610–649 → Medium, <610 → Low; Mali G7xx/Immortalis-G715+ → Ultra,
  G6xx/G77/G78 → High, G5xx/G52–G76 → Medium, G31/G51/G310 → Low;
  Xclipse ≥900 → Ultra, ≥500 → High; Apple A17+/M → Ultra, A13–A16 →
  High). RAM caps use **reported** usable RAM, not the marketed size
  (4/6/8 GB phones report roughly 3.4–3.9 / 5.3–5.8 / 7.3–7.9 GB):
  Ultra needs ≥7168 MB reported, High ≥5120 MB, and only <3072 MB or
  shader level <35 is a hard Low floor. Unknown GPUs use a
  conservative-but-not-Low heuristic over RAM/shader/graphics-memory/
  refresh-rate/resolution: Medium by default, High only when several
  signals agree, Low only on multiple weak signals. (Playtest fix:
  the old 4096 MB floor made every marketed-4 GB phone Low, unlisted
  Mali models such as G510/G520/G620 fell to Low, and 6/8 GB phones
  could never hold High/Ultra.) Settings shows "Auto (Medium)" plus
  the detected GPU/RAM/refresh and a per-tier description
  (`QualityLabels.TierDescription` / `DetectedDeviceSummary`, EN/AR).
  This is only the starting estimate — sustained frame time is authoritative
  via the guardrails below, per `UNITY_DEVICE_TIERS.md`.
- **Manual override** (persisted): settings UI calls
  `QualitySettingsService.SetManualTier/SetAuto/SetFpsTarget(30|60|0)`;
  labels from `QualityLabels` (Arabic/English). Manual mode disables
  guardrail tier steps (DRS still protects frame rate within the tier).
- **Dynamic resolution**: EMA frame time vs the 30/60 FPS budget with a
  deadband (over >1.08×, headroom <0.72×). Scale steps 0.05, down-cooldown
  0.5 s, up-cooldown 2 s (asymmetric hysteresis, no pumping). Hitches are
  clamped in the EMA so loading spikes don't crater resolution.
- **Tier guardrails (Auto only)**: pinned at DRS floor with a **severe**
  miss (smoothed frame time >1.35× budget, ≈44 FPS at a 60 target)
  sustained for 8 s past a 6 s post-load/tier-apply grace → step one
  tier down; marginal misses are absorbed by render scale alone and
  never demote the tier. Pinned at ceiling with headroom for 12 s →
  step up, never above the auto-detected ceiling.

## Profiling / QA

- Profiler markers: `Afareet.Quality.Apply`, `.DrsTick`, `.TierStep`,
  `.QaOverlay` (`AfareetPerfMarkers`).
- Opt-in overlay: settings toggle or PlayerPrefs `afareet.qa_perf_overlay=1`
  shows FPS, frame ms, tier, render scale, draw calls, triangles
  (ProfilerRecorder; `n/a` where a counter is unavailable). Off = zero cost.
- QA frame budgets incl. Ultra (p95 16.7 ms / p99 18 ms / PSS 1300 MiB) in
  `QaDiagnosticsPolicy` + `tools/android/analyze_device_smoke.py` (kept in sync).

## Honest limits

No device profiling yet: tier thresholds, DRS tuning and budget numbers are
engineering estimates for Adreno-710-class hardware and must be validated on
device (sustained/thermal runs per `UNITY_DEVICE_TIERS.md`) before release.
