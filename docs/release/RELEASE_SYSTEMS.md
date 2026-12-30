# 3Fareet — Release Systems (worker2)

Systems that make a release build reproducible and a shipped save
survivable. Everything here is original content; no third-party assets,
names, or music. Verification level is stated per system — nothing here
has been Unity-compiled or device-tested yet (no Unity in the authoring
environment); the Python gates below were run and passed.

## 1. Audio generation automation

- Generator (existing): `tools/audio/generate_sounds.py` — 67 sounds,
  deterministic, fixed seeds.
- Automation entry point: `tools/release/ensure_audio.py`
  - `--check` regenerates into a temp dir and byte-compares with the
    tree (CI gate; exit 1 on missing/extra/drifted).
  - `--write` regenerates in place (dev pre-build step).
  - `--list` prints the expected set with hashes.
- CI: `.github/workflows/release-systems-check.yml` runs `--check` +
  the localization audit on relevant paths. No Unity license, no
  secrets, no binary upload.
- Unity backstop: `AudioGenerationBuildGate`
  (`Assets/Afareet/Editor/`) fails any player build whose Audio folder
  does not hold exactly 67 WAVs with `.meta` files, with the regenerate
  command in the error. It does not shell out to Python from Unity.
- The WAVs stay tracked for now so a plain checkout builds; because
  `--check` proves byte-identity, untracking them later is safe once
  every build path runs `--write` first (snippet in the workflow file).
- Verified: `ensure_audio.py --check` → "67 sounds byte-identical".

## 2. EditMode test run prep

- `tools/release/run_editmode_tests.sh` / `.ps1` — finds Unity
  (`UNITY_PATH`, else Unity Hub, preferring the pinned
  `ProjectVersion.txt` editor), runs
  `-batchmode -runTests -testPlatform EditMode`, writes results XML +
  log to `artifacts/editmode/`, prints a parsed summary, exits with the
  test result (2 = no editor found). `--filter <regex>`, `--list`.
- `tools/release/list_editmode_tests.py` — source inventory, no Unity
  needed. Current: **698 test methods, 87 files, 10 assemblies**
  (see `EDITMODE_TESTS.md`).
- `tools/release/parse_test_results.py` — NUnit XML → totals + failures.
- CI snippet (game-ci test runner, needs existing license secrets) is
  documented at the bottom of `release-systems-check.yml`; it was not
  added to the licensed workflows from this slice.
- Not verified: an actual Unity test run. First run on a licensed
  machine is the gate; expect possible pre-existing failures unrelated
  to this slice — triage against the inventory, don't delete tests.

## 3. Localization audit (EN/AR)

- `tools/release/audit_localization.py` — parity, duplicates, blanks,
  every literal key call site, dynamically built keys (achievements
  `ach_<id>[_desc]`, `quality_desc_<tier>`, tutorial, controls,
  settings rows, menu buttons), `MenuUiKit.L` pairs, LoadingTips pools.
- Audit result at authoring: RuntimeLocalization 49/49 keys,
  ContentLocalization 89/89, 14 achievements ×2, 41 `MenuUiKit.L`
  pairs, tips 10/10 — **no gaps found**.
- Gaps fixed anyway (the guard rails were missing, not the strings):
  `RuntimeLocalization` gained `EnglishKeys`/`ArabicKeys`/
  `ValidateParity` (Content already had them) and now falls back to
  English instead of rendering the raw key if Arabic is ever missing.
  New release keys in both languages: `crash_sharing`,
  `crash_sharing_hint`, `save_recovered`, `privacy`.
- Unity guard: `LocalizationParityTests` (EditMode, UI assembly).
- Known limit: the audit parses dictionary literals; strings built by
  concatenation outside `MenuUiKit.L`/tables (e.g. interpolated HUD
  numbers) are covered only by the pair check.

## 4. Save migration protection

- `SaveGuard` (`Scripts/CareerRuntime/SaveGuard.cs`): every save
  payload is wrapped in a versioned, CRC-32-checksummed envelope
  `AFR1|v=1|crc=<hex>|<payload>`.
  - Legacy raw payloads read as-is, upgraded on next write (migration).
  - Before overwrite, the previous valid primary rotates to
    `<key>.bak`; a corrupt primary never overwrites a good backup.
  - Checksum/codec corruption → primary quarantined verbatim to
    `<key>.corrupt`, backup stands in, `RecoveredFromCorruption` set.
  - Newer-build saves (future envelope, or codec "Unsupported
    version") are preserved byte-for-byte and block writes — the
    existing store behaviour, now enforced at the envelope layer too.
  - Both slots unusable → `Source=None` + recovery flag, so stores
    block writes instead of silently restarting the player.
- Wired into all four stores: profile + career
  (`PlayerProfileStore`), stages (`StageCareerStore`), modes/garage
  (`CareerModesStore`). Achievements/leaderboards/settings PlayerPrefs
  are small tolerant values and were left unwrapped (follow-up if
  desired; same `SaveGuard.Load/Store` calls).
- Tests: `SaveGuardTests` (13 tests: CRC vector, round-trip, tamper,
  future version, rotation, quarantine, codec verdicts, migration).
- Limit: PlayerPrefs itself is the storage; this protects against
  corruption/truncation/version skew, not against a rooted device or
  prefs-file deletion (uninstall still wipes progress — no cloud save).

## 5. Crash hooks (opt-in, local only)

- `CrashReporter` (`Scripts/Core/CrashReporter.cs`): hooks
  `Application.logMessageReceivedThreaded`, rings of last 200 log lines
  + 50 breadcrumbs, writes a JSON report on exception/assert to
  `persistentDataPath/crash_reports/` (max 10 kept).
- Report fields are an allow-list: app/Unity version, platform, device
  model, OS, GPU, timestamps, breadcrumbs, log tail. **No player name,
  no save data, no identifiers.**
- **No network upload exists.** Sharing is behind
  `CrashReporter.SharingOptedIn` (PlayerPrefs, default OFF); a future
  uploader must check `CanShare`, and the settings toggle + privacy
  text must ship in the same change. Until then QA pulls reports via
  adb. `AfareetLog.Error` already drops a breadcrumb.
- Merge points for more breadcrumbs (not wired, to avoid touching
  gameplay files in parallel): race start/finish, stage select, save
  recovery — call `CrashReporter.AddBreadcrumb(category, message)`
  from Core/UI code (CareerRuntime cannot reference Core).
- Tests: `CrashReporterTests` (ring order, opt-in default, JSON
  allow-list/escaping, path-traversal refusal in `MarkShared`).

## 6. Store icon / assets

- `tools/store/generate_store_assets.py` (Pillow) draws original
  night-Cairo key art from primitives: skyline + pyramid silhouettes,
  neon-edged asphalt, spirit flame, bilingual title (Arabic only when
  libraqm shaping is available).
- Generated into `docs/store/assets/`: `icon_1024.png`,
  `icon_512.png`, `feature_graphic_1024x500.png`,
  `adaptive_foreground_432.png`, `adaptive_background_432.png`.
  Deterministic on the same Pillow version.
- This is procedural draft key art, legible at small sizes, meant to
  unblock store setup; replace with final art if/when commissioned —
  keep the same filenames/specs. It does not replace the in-game
  `Branding/afareet_app_icon.png` until Walid approves the swap.
- Listing copy + data-safety notes live in
  `docs/store/STORE_ASSETS.md` (updated with the generated assets and
  the crash-report opt-in). Screenshots must still be real device
  captures, never generated.

## Merge points (for the integrator)

- New files only, except five small edits: `PlayerProfileStore.cs`,
  `StageCareerStore.cs`, `CareerModesStore.cs` (SaveGuard wiring),
  `AfareetLog.cs` (one breadcrumb call), `RuntimeLocalization.cs`
  (parity API + 4 keys + fallback), `docs/store/STORE_ASSETS.md`
  (appended section). No graphics/rendering files touched.
- `AudioGenerationBuildGate.callbackOrder = -2000` runs before the
  production-art gates; if a build intentionally ships without audio,
  it must opt out explicitly — there is no silent bypass.
- If the sound count ever changes, update `EXPECTED_COUNT` in
  `ensure_audio.py` and `ExpectedSoundCount` in the gate together.
