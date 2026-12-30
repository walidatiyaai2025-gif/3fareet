# Afareet Asphalt — Audio Pipeline

## Prototype music identity
The prototype music direction is **Rap / Trap × Egyptian Shaabi / Mahraganat** with Cairo-night racing energy.

Core palette:
- punchy rap/trap kick + snare + hats;
- controlled 808 low end;
- darbuka/tabla/shaabi percussion;
- short original oriental motifs;
- no named-artist imitation and no third-party copyrighted vocals/lyrics.

## Runtime folders
- `assets/audio/embedded/` — connector-safe encoded preview assets used by prototype runtime.
- `assets/audio/music/` — music metadata and later mastered runtime files.
- future: `assets/audio/sfx/engine/`, `drift/`, `nitro/`, `impact/`, `ui/`.

## Naming
Use lowercase snake_case and semantic version-neutral names, for example:
- `cairo_rap_shaabi_race_theme_01.mp3`
- `engine_prototype_idle_loop_01.ogg`
- `drift_skid_asphalt_loop_01.ogg`
- `nitro_spirit_activation_01.wav`

## First APK implementation
`AUD-MUS-001` is the owner-provided source transformed into a Rap×Shaabi prototype direction. For the first APK a short MP3 preview is Base64-encoded as a tracked text asset, decoded in memory, and looped with `flame_audio`.

This is a packaging workaround for the prototype only. Before production replace it with a normal mastered audio binary and validate loop points, loudness, memory footprint, and Android device playback.

## Mix rules
- BGM must leave headroom for engine, drift and Nitro SFX.
- Prototype BGM runtime volume starts at `0.52`.
- Engine is the primary gameplay feedback layer once available.
- Nitro activation must cut through the mix without clipping.
- Avoid excessive sub-bass on low-tier phone speakers.

## P0 SFX backlog
1. Engine idle/low/high loop or layered RPM set.
2. Tire skid/drift loop with intensity response.
3. Nitro Spirit activation signature.

Then add crash impacts, countdown, finish sting, and UI click/confirm/back.

## AI generation briefs
### Engine
Original fictional compact sedan engine, arcade racing game, seamless RPM layers, clean mechanical midrange, no recognizable branded vehicle recording, dry source suitable for realtime mixing.

### Drift
Dry asphalt tire skid, seamless loop, three intensity layers, aggressive arcade character, minimal ambience, no music.

### Nitro Spirit
Original supernatural Egyptian-fantasy nitro activation: fast pressure rise, magical breath, metallic shimmer, short darbuka-like transient, powerful sub hit, 0.8–1.2 s, no voice or lyrics.

## Validation gate
An audio asset becomes `VERIFIED` only after:
- rights/source recorded;
- naming/path recorded;
- build succeeds;
- playback works on a real Android device;
- no clipping or obvious loop click;
- BGM/SFX balance passes gameplay smoke test.

## AAA audio wave (procedural, in-code)

All runtime audio is synthesized in code — there are no binary WAV/MP3
assets to regenerate or license-check. The generator is the source:

- `unity_game/Assets/Afareet/Scripts/Vehicle/ProceduralAudioSynth.cs` —
  every clip recipe (deterministic seeded synthesis, 22.05 kHz).
- `unity_game/Assets/Afareet/Scripts/Vehicle/AudioMixPolicy.cs` — pure
  mix mathematics (RPM/load layers, wind, skid/scrape, pass-by, music
  intensity, ambience, ducking), EditMode-tested.
- Presentation: `VehicleEngineAudioPresentation` (6 engine layers +
  wind), `VehicleDrivingSfxPresentation` (skid/nitro/scrape/thuds),
  `CairoMusicLifecycle` (3 phase-aligned music layers + stingers),
  `RaceAudioDirector` (stage ambience, crowd, checkpoint stingers,
  music intensity, rival pass-by whoosh).

### Provenance

Original synthesis only: harmonic stacks, filtered seeded noise, and an
original Rap × Shaabi-flavoured motif. No recorded samples, no
third-party or copyrighted music, no artist imitation. To "regenerate"
an asset, edit its recipe in `ProceduralAudioSynth.cs`; clips rebuild
lazily at runtime and are cached. Loops are seamless by construction
(integer-Hz partials; noise loops render extra continuation that is
crossfaded into the head and trimmed).

### Mix architecture

- Engine: idle/low/mid/high/load/nitro layers crossfaded by RPM **and**
  throttle load (load layer is silent on coast); gear-shift pitch dip.
- Wind rush by speed (player/listener only); tire skid for drift, hard
  braking and loaded cornering; continuous scrape by slide severity;
  soft/hard collision thuds by impact severity.
- Music: calm → race → final-push layers (identical tempo/key/length,
  started on one DSP tick) driven by race state/progress; event ducking
  (impact/nitro/countdown/checkpoint/finish/pass-by) plus a continuous
  engine sidechain so music sits under gameplay.
- Ambience per stage: Nile Corniche water + birds, Downtown traffic +
  distant horns, Giza desert wind + gusts, Ring Road highway wash +
  passing traffic; crowd murmur swelling in the final sector/results.
  Ambience is masked by speed but never fully silenced.
- Rival pass-by whoosh with stereo pan sweep on close fast crossings.
- Settings: persisted master/music/SFX/ambience volumes + mute
  (`AudioSettings`); one shared pause truth for all layers.

### Voice budget

Player: 6 engine + wind + skid/nitro/scrape loops. Each rival: 5 engine
+ skid/nitro/scrape, culled beyond 55 m with distance priority. Music
3 layers, ambience bed+detail (×2 during stage crossfade), crowd,
3 whoosh voices, one-shots. Far rivals are paused, not just quiet.

### Honest limits / tuning gate

Nobody has heard this mix on a device yet. Gains, layer balance, ambience
levels and stinger prominence are policy numbers chosen for bounded
headroom, not ear-tuned values. Before calling audio verified: build,
listen on a real Android device (phone speaker **and** headphones),
check loop seams, countdown/finish balance against engine at top speed,
and adjust `AudioMixPolicy` constants — that file is the single tuning
surface, and its EditMode tests pin the contract bounds.
