# عفاريت الأسفلت — تعليمات الوصول لمستوى Need for Speed
# NFS-Level Graphics & Handling Instructions for the Implementing Programmer

**Status:** Mandatory implementation brief — owner feedback, 2026-12-29
**Branch base:** `feature/closure-integration-professional-pass`
**Scope:** Instructions only in this commit. Implementation is by the assigned programmer.
**Reference feel (not assets/branding):** modern Need for Speed / Asphalt-style arcade racing:
fast, wide, smooth, cinematic night racing. Do **not** copy EA assets, logos, car designs,
UI, music, or names. Build an original Premium Neon Egyptian Fantasy identity
(see `docs/ART_DIRECTION.md`).

> Owner verdict on the current build (video review): the game does not look good yet,
> the wooden barriers/props inside the road make smooth driving impossible, and the
> graphics are still far from the target. Fix drivability and track readability first,
> then visual richness. A pretty screenshot with bad driving is a failure.

---

## 0. Non-negotiable rules

1. **Driving first, decoration second.** No visual feature may narrow the racing line,
   add surprise collisions, or drop frame rate below the gates in §10.
2. **No obstacles inside the drivable road.** No wooden barriers, crates, posts, rocks,
   or props on the racing surface. Ever. Decoration lives outside the guardrail.
3. **No dummy/fake implementations.** No empty systems, no disabled features to pass
   compilation, no static screenshots presented as gameplay.
4. **Real-device proof.** Emulator/CI/static tests do not prove graphics, handling, or
   performance. Acceptance requires the video + metrics evidence in §11.
5. Respect `AGENTS.md`, module ownership, Task ID/lock, and Last Verified APK policy.
   Do not replace the Last Verified pointer without real-device approval.

---

## 1. Track redesign (highest priority)

### 1.1 Remove the wood problem
- Delete/disable every wooden barrier, fence segment, crate, and prop that sits on or
  overhangs the road surface or the racing line, in **all** tracks/scenes/prefabs —
  search prefabs, scene hierarchies, and procedural track generation, not just one scene.
- Wooden/rustic material language is banned for track furniture. Replace with:
  dark metal guardrails, concrete Jersey barriers with neon edge strips, glowing
  chevron signs, and light posts — all **outside** the drivable width.
- Audit colliders separately from visuals: an invisible collider wider than its mesh
  is treated as a bug. Collider must match the visible guardrail face.

### 1.2 Road dimensions and layout
- Drivable asphalt width: **14–18 m** on straights, never below **12 m** in corners
  (car width ≈ 2 m ⇒ at least 6 car widths to fight, drift, and overtake).
- Add a **2–3 m shoulder/rumble strip** each side (visual + mild vibration/sound,
  no speed penalty, no collision) before the guardrail.
- Corner radius must allow full-throttle arcade lines at target speed; no hairpins
  tighter than the drift system can hold without stopping. Bank long corners slightly.
- Guardrails follow a smooth spline — no segmented zig-zag walls that catch the car.
  Wall contact must **slide** (see §3.4), never stop or spin the car.
- Track readability at speed: continuous neon edge lines (cyan left / gold right or
  consistent scheme), chevrons before every significant turn, braking-zone markers,
  and distant landmark silhouettes (pyramids, minarets, bridges) as orientation cues.
- Start grid, checkpoints, and finish must be readable from the chase camera without HUD.

### 1.3 Environment placement
- Buildings, palms, signs, crowds, parked props: behind guardrails only, with
  setback so camera near-plane never clips them.
- Overhead gantries/banners must clear the camera at maximum FOV/nitro height.
- No pop-in inside the visible road corridor; use LOD/fog to hide streaming (§9).

---

## 2. Camera (feel of speed)

- Chase camera: positioned behind/above car with speed-based pull-back and FOV
  widening (e.g. 62° → 78° at top speed/nitro), smooth critically-damped follow,
  look-ahead into corners based on steering + velocity direction.
- Camera must never clip guardrails/props; implement collision/occlusion pull-in.
- Subtle effects only: speed lines / radial blur at nitro, tiny shake on impacts
  and rumble strips, landing compression. No constant shake, no motion sickness.
- Drift camera: slight lateral offset showing car angle and road ahead.
- Provide at least Near/Far chase + hood/bumper options if the framework allows;
  default = Far chase tuned for mobile screens and thumbs not covering the road.

---

## 3. Vehicle physics & handling (arcade, NFS-like)

### 3.1 Core model
- Arcade model, not simulation: strong grip, predictable breakaway, instant fun in
  the first 10 seconds. Top speed, acceleration curve, and braking tuned per class.
- Steering: speed-sensitive angle + input curve (small inputs precise, full lock
  only at low speed), fast return-to-center, no input lag beyond one frame.
- Mobile controls: tilt and touch buttons both tuned; steering assist that keeps the
  car stable on straights without fighting the player in corners.

### 3.2 Drift
- Dedicated drift initiation (brake tap / handbrake / sharp steer at speed) with
  controllable slip angle, counter-steer recovery, drift score, smoke + tire marks +
  sound. Drift must be faster around tight corners than gripping, and must never
  end in a spin unless the player grossly overdoes it.

### 3.3 Nitro / Spirit
- Nitro gives FOV kick, exhaust flame, light streaks, audio rise, and real
  acceleration. Meter fills from drift, near-miss, airtime, and clean racing.
- Near-miss detection with traffic/opponents rewards risky clean driving.

### 3.4 Collisions & recovery
- Wall scrape: slide along rail, sparks, small speed loss (≈5–10%), steering stays
  alive. Head-on at speed: bounce back into road direction, never full stop,
  never stuck against geometry, never flip the car unrecoverably.
- Car-to-car: push/shove feel, no interpenetration, no instant spin for either car.
- Off-road/shoulder: mild slowdown + vibration only. Reset-to-track button and
  auto-recovery if stuck > 2 s. Wrong-way indicator.

### 3.5 AI opponents
- AI uses the same road width and racing lines (apex lines, not center-line trains),
  rubber-banding subtle and capped, mistakes/overbraking occasionally, no
  teleporting, no unfair top speed. AI must also not hit removed-prop colliders —
  verify nav/waypoints after track redesign.

---

## 4. Car visuals

- Hero-quality player cars: wide stance, detailed wheels/tires with rotation +
  steering visuals, brake discs/calipers where visible, glass with reflections,
  emissive headlights/taillights with real light cones at night (fake cones +
  spotlight budget per quality tier).
- PBR paint: metallic/roughness tuned for clearcoat look, flake/pearl variants,
  dirt/scratch subtlety, under-glow and rim light per art direction.
- Damage-lite: scratches, cracked glass, smoke on heavy damage — cosmetic only,
  never degrading handling into frustration.
- LODs for opponent cars; player car highest detail. No unlicensed real-brand
  badges/models; original designs only.

---

## 5. Environment & lighting (the NFS look)

- Time of day: cinematic dusk/night Cairo fantasy — deep navy sky, warm gold
  practicals, cyan/magenta neon. One hero lighting setup per track, art-directed,
  not default Unity lighting.
- Physically-based materials everywhere: asphalt with roughness variation, wet-look
  patches with planar/screen-space reflections where tier allows, painted lines with
  emissive edge strips, concrete, metal rails, glass towers with emissive windows.
- Lighting: baked/mixed GI for static environment, one shadow-casting directional
  (moon/sunset) with tuned cascade for the road corridor, contact shadows under cars,
  light probes/reflection probes placed along the track (updated per segment).
- Sky: gradient + stars/moon + distant city glow; fog color-matched to sky horizon
  so geometry fades cinematically, never grey wash.
- Landmarks: pyramids, Nile bridge, minarets/domes, elevated highways, billboards
  with original Arabic neon signage — large silhouettes readable at 200 km/h.

## 6. Post-processing & VFX

- Color grading (ACES tonemapping, teal/gold grade), bloom **controlled**
  (neon glows, image never washed out), vignette light, chromatic aberration only
  at nitro/impact, motion blur optional per tier (off on low).
- VFX: tire smoke (drift/burnout), sparks (wall scrape), nitro flames + heat
  distortion if affordable, dust on shoulder, rain/wet spray only if a track is
  designed for it. All pooled, GPU-instanced/particle-budgeted per tier.
- Quality tiers (Low/Mid/High/Ultra) must actually switch: shadows, reflections,
  post stack, particle counts, texture resolution, traffic density. Auto-detect +
  manual override, persisted. See `docs/performance/QUALITY_TIER_CONTRACT.md`.

## 7. UI / HUD / Menus

- HUD minimal: position/lap/time top, speedometer + nitro bottom-right, drift/score
  popups transient, minimap only if it does not cover the road. Dark glass/metal
  skin, cyan outlines, gold highlights, custom fonts with correct Arabic RTL.
- Menus/Garage: hero car center stage, cinematic Cairo backdrop, showroom lighting,
  no default Material/Unity widgets visible anywhere.
- Countdown, finish, results, and reward screens with the same skin and motion
  language (fast, confident, no long unskippable animations).

## 8. Audio & haptics (support the feel)

- Engine pitch tied to RPM/speed, drift/skid loop, nitro whoosh, wall scrape,
  near-miss whoosh, UI clicks, countdown. Music: original rap/shaabi-electronic
  energy, ducked under engine at speed. Use the existing SoundBank; no placeholder
  beeps in a release candidate.
- Haptics: rumble strip, wall scrape, nitro engage, landing — subtle, tiered,
  with settings toggle. Verify VIBRATE permission in merged Android manifest.

## 9. Performance engineering

- Budgets (mid Android device, e.g. Snapdragon 7-series / equivalent):
  **60 FPS target** on High, **stable 30 FPS floor** on Low, no frame > 50 ms
  during racing after warm-up, no GC spikes (pool everything, zero per-frame allocs
  in race loop).
- Techniques: GPU instancing for rails/lights/props, texture atlases + ASTC,
  mesh LOD + occlusion/streaming by track segment, baked lighting, shadow distance
  limited to corridor, reflection resolution by tier, particle budgets.
- Loading: race scene interactive quickly with honest progress; no multi-second
  freezes mid-race for streaming. Memory ceiling defined per tier and measured.

## 10. Implementation order (do not reorder)

1. **Track de-clutter + widen + guardrail/collider audit** (§1) — prove smooth laps.
2. **Handling + camera retune** (§2–3) on the widened track — prove fun.
3. **AI lines** on new geometry.
4. **Lighting/materials/post** pass (§5–6) — prove the NFS look at speed, not parked.
5. **Car detail + VFX + audio/haptics** (§4, §6, §8).
6. **UI/HUD/garage skin** (§7).
7. **Performance tiers + device matrix** (§9), then content (more tracks/cars).

Each step lands as its own reviewable PR with before/after video. Do not bundle a
full-game rewrite into one unreviewable change.

## 11. Acceptance criteria (all required)

- [ ] Zero collidable props inside drivable road on every track (automated scene/
      prefab audit + manual drive-through video).
- [ ] Full lap at racing speed with no forced stop, no stuck state, wall contact
      slides; drift holds through the tightest corner.
- [ ] Side-by-side video vs current build: wider road, readable corners, FOV/speed
      feel, night neon grade, hero car — owner judges "close to NFS feel".
- [ ] FPS/memory/thermal report on at least one mid and one low Android device,
      10-minute race session, per quality tier.
- [ ] Unity 6000.5.8f1 clean compile, CI green, experimental ARM64 APK built via
      `Afareet.Editor.AfareetBuild.BuildAndroidExperimental`.
- [ ] Real-device smoke checklist (`docs/SMOKE_TEST_CHECKLIST.md`) with evidence;
      Last Verified APK updated only after owner device approval.
- [ ] Handoff report: Task ID, branch, PRs, changed files, tests, build result,
      artifact status (Built vs Device Verified), commit SHA, APK SHA-256, risks,
      remaining blockers, exact local build command.

## 12. Explicitly banned shortcuts

- Leaving wood barriers/props in the road and "tuning around" them.
- Narrowing FOV / slowing the car to hide track or streaming problems.
- Bloom/blur overload to fake graphics quality.
- Dummy classes, disabled systems, deleted call sites to pass compilation.
- Claiming NFS-level quality from parked screenshots or emulator footage.
- Copying Need for Speed assets, branding, UI, or car designs.
