# 3Fareet Sound Wiring (event -> SoundBank coverage)

Every generated clip (67, `docs/audio/SOUND_MANIFEST.md`) is wired to a
real event. Pattern: presenters take `SoundBank.ClipOr(id, synthFallback)`
into their existing spatial/pause-managed sources, so a missing clip
falls back to `ProceduralAudioSynth` and nothing ever double-plays.
One-shots without a presenter use `SoundBank.Play(id)`. Volumes respect
`AudioSettings` (master/music/SFX/ambience/mute) via `SoundBank.GainFor`
plus per-category `TrimFor`. Pause truth is unchanged: music/engine/
SFX/ambience/surface loops pause through their owners (bank-owned loops
through `SoundBank.SetLoopsPaused` + host application-pause mirror);
pool/UI one-shots never pause, so pause/resume/back feedback sounds
while paused. Pure decisions live in `SoundEventPolicy` (EditMode-tested).

| Event | Sound id(s) | Hook |
|---|---|---|
| Menu music | `music/main_menu` | CairoMusicLifecycle context crossfade |
| Garage/paint music | `music/garage` | MainMenuOverlay Go -> AudioSettings.MusicContext |
| Stage race music (5) | `music/race_*` | CairoMusicLifecycle, stage crossfade, phase gain |
| Final-lap layer | `music/final_lap` | intensity > 0.75 while racing |
| Countdown 3/2/1/GO | `music/countdown_3/2/1/go` | Bootstrap -> PlayCountdownStep |
| Victory / defeat | `music/victory` / `music/defeat` (+`ambience/crowd_cheer` on win) | PlayFinish |
| Stage ambience (5) | `ambience/nile/downtown/desert_wind/highway/city_night` | RaceAudioDirector beds (synth detail layer stays) |
| Crowd bed | `ambience/crowd_loop` | RaceAudioDirector |
| Engine idle/low/mid/high/load/nitro | `engine/*` loops | VehicleEngineAudioPresentation RPM/load/nitro crossfade |
| Gear shift | `engine/gear_shift` | gear-up edge (player) |
| Backfire | `engine/backfire` | hard throttle lift at speed (player) |
| Wind low/high | `driving/wind_low/high` | speed blend (player) |
| Drift skid loop | `driving/skid_drift` | VehicleDrivingSfxPresentation |
| Handbrake | `driving/handbrake` | drift-input edge at speed |
| Nitro boost + sustain | `driving/nitro_boost`, `driving/nitro_loop` | nitro activation / active |
| Surface sand/gravel/wet | `driving/surface_*` | RaceAudioDirector player surface loop (OffRoad=sand on Giza, gravel else; Slippery=wet) |
| Kerb / bump | `driving/kerb_bump`, `driving/bump_single` | low-speed contact < 3.5 m/s |
| Crash light/medium/heavy | `impact/crash_*` | impact-speed tiers |
| Metal / glass layers | `impact/metal_crunch`, `impact/glass` | medium+ / heavy crashes |
| Wall scrape | `impact/scrape` | collision-stay loop |
| Checkpoint | `gameplay/checkpoint` | checkpoint accepted, pitch by progress |
| Near-miss | `gameplay/near_miss` | rival pass-by whoosh (pan sweep) |
| Overtake | `gameplay/overtake` | position improves; rival eliminated |
| Power-up pickup | `gameplay/powerup_pickup` | boost-pad surface edge (player) |
| Power-up use | `gameplay/powerup_use` | rival AI power-up activation (throttled) |
| Elimination warning | `gameplay/elimination_warning` | final 5 s beeps + player eliminated |
| Drift tick | `gameplay/drift_tick` | drifting, pitch rises with chain |
| Wrong way | `gameplay/wrong_way` | wrong-way state, repeats 1.2 s |
| Coins / stars / unlock | `gameplay/coin_reward`, `star_reward`, `unlock_fanfare` | race settlement; stage purchase |
| Traffic horn | `ambience/car_horn` | faster rival tailgating player (sparse) |
| UI click/hover/back/confirm/error/purchase/equip | `ui/*` | AudioSettings UI-sound queue (specific sound replaces generic click) |
| Pause / resume | `ui/pause`, `ui/resume` | Bootstrap PauseChanged (single source) |

Unused clips: none. Notes: player has no power-up input yet (AI-only
runtime), so pickup maps to boost pads and use to rival activation;
hover is mouse-only (touch has no hover); rival surface loops are
player-only by design (voice budget). Not Unity-compiled or heard on
device yet — ear check trims (`SoundBank.TrimFor`), music vs SFX
balance and loop seams on a real build.
