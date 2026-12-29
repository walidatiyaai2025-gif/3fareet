# UAUD-001/002/003 Professional Audio Mix Slice

## State
- UAUD-001 (engine RPM/speed layers): IN REVIEW
- UAUD-002 (drift/nitro/collision SFX): IN REVIEW
- UAUD-003 (music integration and pause lifecycle): IN REVIEW
- Base: `agent/p1-remediation-convergence` @ `6d448456143ed987a45833158ff3979b6c868dc1`
- Branch: `feature/UAUD-001-003-professional-audio-mix`
- Artifact status: neither Built nor Device Verified. No APK produced.

## Audit findings addressed
- Engine pitch/gain tracked raw speed only: no RPM, gears, throttle load,
  idle rev, reverse cap, or shift transient.
- Drift/nitro gains were binary switches; collision was a single fixed
  clip with no scrape layer and no music ducking.
- `CairoMusicLifecycle.SetGamePaused` had no callers and engine/SFX never
  paused; app-pause and game-pause could fight each other.
- No persisted master/music/SFX volume settings or mute.
- Four cars x five sources had no voice budget, priority, or distance
  culling; rival cars were as loud in the mix as the player.
- Procedural loops used non-integer partials (loop-point click risk) and
  sine "noise" for drift/nitro.

## Implemented (audio files only)
- `AudioMixPolicy` (pure, no UnityEngine): 6-gear RPM/load engine model,
  bounded 3-layer gains (sum <= 0.52), intensity drift/nitro gains,
  severity impact + duck request, fast-attack/slow-release duck envelope,
  settings-aware music gain, source priority and rival culling range.
- `AudioSettings`: PlayerPrefs-persisted master/music/SFX/mute
  (`afareet.audio.*`), one pause truth (game pause OR app pause OR frozen
  timeScale), and the music-duck request channel.
- Engine presentation: low/mid/high layers, gear-shift pitch dip,
  integer-harmonic click-free loops with soft saturation, rival voice
  culling beyond 55 m with distance priority.
- Driving SFX: seeded filtered-noise seamless drift/nitro loops,
  intensity-scaled gains, impact crunch + wall scrape, ducking requests.
- Music lifecycle: fade-in, settings + ducking applied per frame, shared
  pause truth, and procedural countdown/GO, finish win/lose and UI click
  one-shots (`PlayCountdown`, `PlayFinish`, `PlayUiClick`) for race/UI
  callers. All audio is original generated material; no samples.

## Scope guard
No changes to vehicle physics/controller, camera, world, race, UI,
bootstrap, ProjectSettings, Packages, or art assets. Settings UI wiring
(sliders calling `AudioSettings` setters) and countdown/finish call sites
are integration steps for the UI/race owners; the audio API is ready.

## Validation truth
Python contract tests + formula mirror and static checks only in this
session. Unity 6000.5.8f1 import/compile, EditMode execution
(`AudioMixPolicyTests`, 11 tests written) and physical-device listening
were NOT executed here; no task is VERIFIED.

## Remaining QA (Codex / real device)
1. Unity import/compile exact head, zero C# errors; run EditMode tests.
2. Listening pass: idle/rev, gear shifts, top speed, reverse, drift
   intensity, nitro, scrape, light vs heavy impact, music duck recovery.
3. Pause menu + app background/foreground: music, engine and SFX all
   silence and resume together; no stuck or doubled music player.
4. Settings sliders wired to `AudioSettings`; values persist across
   relaunch; mute silences everything.
5. Four-car race: rival attenuation/culling and overall loudness/no
   clipping on device speakers and headphones.
6. Replace procedural clips with approved authored assets later without
   changing the policy/settings contract.
