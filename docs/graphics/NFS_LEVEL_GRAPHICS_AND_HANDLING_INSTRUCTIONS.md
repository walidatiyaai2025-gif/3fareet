# عفاريت الأسفلت — Quality-First Game Instructions
# NFS-Level Core Driving, Graphics & Polish — Features Second

**Status:** Mandatory implementation brief — owner feedback, 2026-12-29
**Branch:** `feature/closure-integration-professional-pass`
**Scope:** Instructions only. Implementation is by the assigned programmer.
**Goal (owner priority, 2026-12-29): QUALITY FIRST, extra features second.**
One track, one hero car, and one race that feel like driving a real powerful
car at Need-for-Speed/Asphalt level beat ten modes on a bad-feeling game.
Wide smooth tracks, cinematic neon Egyptian fantasy — original identity only,
no copied EA assets, logos, car designs, UI, music, or names. Respect
`AGENTS.md`, module ownership, Task ID/lock, and Last Verified APK policy.

> Owner verdict: current build is far from target; wooden barriers in the road
> make smooth driving impossible. This brief is NOT a starting point only — it
> defines the quality bar. Extra content (modes, career, live-ops, crews,
> seasons, monetization) is explicitly DEPRIORITIZED until the core gates in
> §0 pass on a real device. A pretty screenshot with bad driving is a failure;
> a long feature list with bad driving is a bigger failure.

---

## 0. QUALITY-FIRST PRIORITY & HARD GATES (read first)
Owner instruction: fix quality, not add features. Work proceeds gate by gate.
**No extra mode/feature/content work may start until the previous gate passes**
with real-device video evidence judged by the owner. If a gate fails, iterate
on that gate only — do not compensate by adding content.

- **Gate Q1 — Track & driving surface:** wood/clutter removed, wide smooth
  road (§2), colliders exact, full lap at racing speed with zero forced
  stop/stuck, wall contact slides. Evidence: uncut drive-through video.
- **Gate Q2 — Car feel:** handling/physics (§3) — steering, weight transfer,
  drift, nitro, braking, collisions, recovery — feels like a real powerful
  car, predictable and fun at speed. Evidence: owner plays it / video review.
- **Gate Q3 — Camera & speed sensation:** §4 camera, FOV, shake, look-ahead;
  speed reads clearly without motion sickness or occlusion.
- **Gate Q4 — Graphics polish:** lighting/PBR/post/VFX (§10) on the hero
  track+car; no default Unity look, no bloom/blur hiding weak art.
- **Gate Q5 — Audio & haptics polish:** engine/skid/nitro/music/haptics (§11)
  layered and ducked correctly; no placeholder sounds.
- **Gate Q6 — Performance:** §14 FPS/thermal/memory on mid+low devices for a
  10-minute session, at the quality shown in Q4 — not by gutting visuals.
- **Only after Q1–Q6 pass:** expand content — more tracks/cars (§2/§5
  rosters), modes/career (§6), progression/economy (§8), multiplayer-ready
  (§9), and §17 items (police, weather, crews/ranked/live-ops, seasons,
  monetization). Until then these sections are a backlog, not a work order.
  Exception: fixes required for compile/store/privacy compliance only.

Scope rule: prefer polishing the existing hero track, hero car, AI race, and
HUD to excellence over breadth. Cut or defer anything that dilutes Q1–Q6.

---
## 1. Non-negotiable rules
1. No obstacles inside the drivable road, ever: no wood barriers, crates, posts,
   rocks, or props on the racing surface or racing line, in any track/prefab/
   procedural generation. Decoration lives behind guardrails.
2. No dummy/fake systems, disabled features, or deleted call sites to pass
   compilation. Core systems (§2–§5, §7, §10–§12) must work end-to-end;
   extra-feature systems are deferred by default until §0 gates pass.
3. Real-device proof required; emulator/CI/static tests never prove handling,
   graphics, or performance.
4. No visual feature may narrow the racing line, add surprise collisions, or
   break the performance gates in §14.

## 2. Track design (complete)
- Drivable asphalt 14–18 m wide on straights, never below 12 m in corners;
  2–3 m shoulder/rumble strip each side (sound+vibration, no collision/penalty)
  before guardrails. Colliders match visible guardrail faces exactly; invisible
  oversized colliders are bugs.
- Replace all wood/rustic track furniture with dark metal guardrails, concrete
  Jersey barriers with neon edge strips, glowing chevrons, light posts — all
  outside drivable width. Guardrails follow smooth splines; wall contact slides.
- Corner radius/banking allow full-throttle arcade lines; no hairpin tighter
  than the drift system holds without stopping.
- Readability at 200 km/h: continuous neon edge lines, chevrons before turns,
  braking markers, landmark silhouettes (pyramids, Nile bridge, minarets,
  elevated highways, original Arabic neon signage), start grid/checkpoints/
  finish readable without HUD.
- Track roster (minimum complete content): 8+ tracks across Cairo neon city,
  Nile corniche/bridge, pyramids desert highway, old Cairo alleys (wide),
  coastal Alexandria, industrial port, mountain pass, airport runway sprint;
  each with reverse variant, day/dusk/night variant where feasible, shortcuts
  that reward skill without breaking AI/checkpoints, and jump/airtime spots.
- Streaming by segment with LOD/fog; no pop-in inside road corridor; overhead
  gantries clear camera at max FOV/nitro.

## 3. Real-car-feel physics & handling
- Arcade-real hybrid: weight transfer under braking/acceleration/cornering,
  suspension compression/rebound visible on body roll/pitch, tire grip curve
  with predictable breakaway, speed-sensitive steering with input curve and
  fast return-to-center, no input lag beyond one frame.
- Powertrain feel: RPM curve, gear shifts with audio/visual kick, launch
  control/burnout start mini-game, braking distances per class, handbrake,
  reverse, airborne control and landing compression.
- Surfaces: asphalt grip vs wet patches vs shoulder vs dirt/sand slowdown,
  each with distinct sound, vibration, spray/dust, and handling delta.
- Drift: dedicated initiation (brake tap/handbrake/sharp steer), controllable
  slip angle, counter-steer recovery, drift score chain, smoke+tire marks+
  sound; drifting tight corners must be faster than gripping; spin only on
  gross over-input.
- Nitro/Spirit: real acceleration, FOV kick, exhaust flame, light streaks,
  audio rise; meter from drift, near-miss, airtime, clean racing, drafting/
  slipstream behind opponents.
- Collisions: wall scrape slides with sparks and ~5–10% speed loss; head-on
  bounces back into road, never full stop/stuck/flip-unrecoverable; car-to-car
  shove without interpenetration or instant spin; traffic cars solid but
  forgiving; reset-to-track + auto-recovery if stuck >2 s; wrong-way indicator.
- Assists (toggleable, persisted): steering assist, brake assist, traction
  control levels, auto-accelerate option, tilt/touch/gamepad controls with
  sensitivity sliders and button layout editor.
- Per-class tuning tables (Street/Sport/Super/Hyper) for top speed, accel,
  braking, grip, drift factor, nitro power; data-driven, no magic numbers
  scattered in code.

## 4. Camera
- Chase Near/Far + hood/bumper; speed pull-back, FOV 62°→78° at top speed/
  nitro, critically-damped follow, corner look-ahead from steering+velocity,
  drift lateral offset, collision/occlusion pull-in, subtle impact/rumble
  shake only, speed lines/radial blur at nitro, photo mode with free camera.

## 5. Cars & garage
- Roster: 20+ original cars across classes, each hero-quality: wide stance,
  detailed wheels/tires with rotation+steering, brake discs/calipers, glass
  reflections, emissive lights with real cones at night, PBR clearcoat paint,
  under-glow, damage-lite cosmetics (scratches/cracked glass/smoke).
- Garage/showroom: cinematic Cairo backdrop, turntable, showroom lighting,
  hero car center stage; customization: paint (metallic/matte/pearl/flake),
  vinyls/decals, rims, spoilers, under-glow color, license plate text,
  engine/tires/nitro/weight upgrades with visible stat deltas and test drive.
- LODs for opponents, highest detail for player; no unlicensed real-brand
  badges/models.

## 6. Game modes & career — BACKLOG until Q1–Q6 pass
- Career campaign: chapters/acts across Egypt with story beats (original
  characters, Arabic VO/text), star ratings, boss races, unlock flow.
- Modes: Circuit, Sprint, Time Trial (ghost), Drift Challenge, Elimination,
  Checkpoint Rush, Traffic Takedown/Near-Miss, Drag (shift timing), Daily
  Challenge, Weekly Event, Free Roam (city district, collectibles, jumps,
  speed traps), Practice/Tutorial with progressive teaching.
- Events calendar, rotating rewards, seasonal themes; every mode has results,
  rewards, replay, and leaderboard hooks.
- Difficulty tiers per event; rubber-banding subtle and capped.

## 7. AI opponents & traffic
- Racing-line AI (apex lines, not center trains), per-driver personality
  (aggressive/clean/drifter), mistakes/overbraking, blocking/defending,
  nitro usage, catch-up capped and invisible; same physics rules as player;
  verify waypoints after track redesign; traffic with lanes, indicators,
  horn/brake reactions, density by quality tier and mode.

## 8. Progression & economy — BACKLOG until Q1–Q6 pass
- XP/level, coins + premium currency earned in-game (ads optional, no paywall
  blocking core fun), car unlocks, upgrade tiers, daily login rewards,
  achievements, driver profile/stats, collection completion; save system
  robust (local + cloud-ready), anti-corruption backup, migration between
  versions; no progress loss on update — tested.

## 9. Multiplayer-ready architecture — BACKLOG until Q1–Q6 pass
- Deterministic-friendly race state, ghost recording/playback, asynchronous
  rivals (beat-a-ghost), leaderboard service interface, matchmaking/room
  interfaces stubbed behind clean abstractions with real local fallback;
  no fake online claims in UI until backend exists; anti-cheat validation
  points for times/scores.

## 10. Graphics pipeline (NFS look)
- Cinematic dusk/night Cairo: deep navy sky, warm gold practicals, cyan/
  magenta neon; one art-directed hero lighting setup per track, never default
  Unity lighting. Baked/mixed GI, one shadow directional with corridor-tuned
  cascades, contact shadows, light/reflection probes along track.
- PBR everywhere: asphalt roughness variation + wet reflective patches
  (planar/SSR by tier), emissive edge strips, concrete, metal rails, glass
  towers with emissive windows, gradient sky+stars/moon+city glow, fog matched
  to horizon.
- Post: ACES tonemapping, teal/gold grade, controlled bloom, light vignette,
  chromatic aberration only nitro/impact, motion blur by tier.
- VFX pooled/budgeted: tire smoke, sparks, nitro flame/heat, dust, rain spray
  where designed, confetti/fireworks at finish, speed streaks.
- Quality tiers Low/Mid/High/Ultra actually switch shadows, reflections, post,
  particles, textures, traffic density; auto-detect + manual override persisted.

## 11. Audio & haptics
- Engine RPM-layered audio per class, gear shifts, skid/drift loop, nitro,
  scrape, near-miss whoosh, traffic horn, countdown, UI; original rap/shaabi-
  electronic music ducked under engine; use SoundBank, no placeholder beeps.
- Haptics: rumble strip, scrape, nitro, landing, countdown; subtle, tiered,
  toggleable; verify VIBRATE permission in merged manifest.

## 12. UI/UX
- Minimal HUD: position/lap/time, speedometer+nitro, transient drift/score,
  minimap only if road stays clear; dark glass/metal, cyan outlines, gold
  highlights, correct Arabic RTL + English, custom fonts, no default widgets.
- Full menu flow: home, career map, garage, events, daily, profile, settings
  (graphics/audio/controls/language), results/rewards, pause, tutorials;
  fast confident motion, skippable animations, thumb-safe layouts.

## 13. Implementation order (quality gates, §0)
Q1 track de-clutter+widen+colliders → Q2 handling → Q3 camera → AI lines on
the polished track → Q4 lighting/materials/post/VFX → hero car polish →
Q5 audio/haptics → HUD/UI polish → Q6 performance tiers/device matrix.
STOP and get owner judgement at each gate. Only after Q1–Q6: modes/career/
progression/garage breadth/content expansion/live-ops. Each step its own
reviewable PR with before/after real-device video; no unreviewable rewrite,
and no feature PRs while a quality gate is failing.

## 14. Performance gates
- Mid Android (Snapdragon 7-series equiv.): 60 FPS High; Low stable 30 FPS
  floor; no frame >50 ms in race after warm-up; zero per-frame allocations in
  race loop; pooled VFX/objects; GPU instancing, ASTC atlases, LOD/occlusion,
  segment streaming, memory ceiling per tier measured; 10-minute thermal test.

## 15. Acceptance gates (all required)
- [ ] Zero collidable props in drivable road on every track (automated audit +
      drive-through video).
- [ ] Full laps at racing speed: no forced stop/stuck; wall slides; drift
      holds tightest corner; launch, gears, braking, surfaces feel real.
- [ ] Q1–Q6 gates passed in order with owner-judged real-device video;
      extra features (§6/§8/§9/§17) not started before that.
- [ ] Side-by-side video vs current build; owner judges close to NFS feel.
- [ ] FPS/memory/thermal per tier on mid+low devices, 10-min session.
- [ ] Unity 6000.5.8f1 clean compile, CI green, ARM64 experimental APK via
      `Afareet.Editor.AfareetBuild.BuildAndroidExperimental`.
- [ ] Real-device smoke checklist with evidence; Last Verified APK only after
      owner approval. Handoff: Task ID, branch, PRs, files, tests, build,
      artifact status, commit SHA, APK SHA-256, risks, blockers, build command.

## 16. Banned shortcuts
Leaving wood in road and tuning around it; narrowing FOV/slowing car to hide
problems; bloom/blur overload; dummy systems; parked-screenshot quality
claims; copying NFS assets/branding/UI/car designs; fake multiplayer UI.

## 17. Extra-feature backlog (2026-12-29) — do NOT start before Q1–Q6 pass
- Police/pursuit mode: heat levels, roadblocks outside racing line, escape/cooldown, bust meter, pursuit rewards; never unavoidable stops.
- Dynamic weather/time: rain grip/spray/reflections, dust storm visibility, day-dusk-night transitions, wet/dry tuning tables.
- Damage & repair: visual + performance tiers, repair cost/time, no paywall; pit/reset rules per mode.
- Deep tuning: dyno/test track, gear ratios, suspension, aero, tire compound, nitro tuning, presets, stat verification.
- Replay/photo/share: race replay, highlights, photo mode export, share cards, ghost share codes.
- Crews/clubs, ranked seasons, tournaments, friends, invites, notifications (opt-in), live-ops calendar, season pass, limited events.
- Monetization: rewarded ads optional, IAP catalog/pricing/restore, no loot-box/pay-to-win core block, age rating, parental controls, store policy compliance.
- Account/privacy/legal: guest + optional sign-in, account deletion, privacy/terms, consent, data export, anti-cheat, music/asset licensing log, trademark-safe naming.
- Accessibility/localization: colorblind, remappable controls, subtitles, reduced motion/flash, Arabic RTL + English first, expansion-ready strings, notch/safe-area, tablet/foldable, gamepad.
- FTUE/onboarding: first 60 seconds to driving, progressive tutorials, skip/replay, no account wall before first race.
- Analytics/crash/QA: funnel, race completion, FPS, crash-free, device matrix, automated smoke/regression, save migration/conflict tests, offline mode, download-size/addressables budget, battery/thermal, iOS build readiness.
- Store readiness: icon, screenshots/video from real gameplay, ASO ar/en, release notes, staged rollout, rollback, support/FAQ.
- Asset budgets: poly/texture/material limits per tier, naming, LOD distances, addressables groups, build-size ceiling, no unlicensed assets.
