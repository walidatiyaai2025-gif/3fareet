# 3Fareet — Store Assets Checklist & Listing Draft

Status: **draft / checklist only.** Nothing here has been submitted to any
store. Every claim below must be re-checked against the exact build that
ships; do not publish a feature line for a build that does not contain it.
No third-party game names, assets, or music are referenced anywhere in the
listing copy — all content is original to 3Fareet.

## Asset checklist

| Asset | Spec to prepare | Status |
|---|---|---|
| App icon (source) | 1024×1024 PNG, no alpha, no rounded corners baked in | Source exists: `unity_game/Assets/Afareet/Branding/afareet_app_icon.png` — verify size/alpha before submission |
| Play Store icon | 512×512 PNG (32-bit, alpha allowed) | To export from source |
| Feature graphic (Play) | 1024×500 PNG/JPG, title-safe margins, no essential text at edges | **To create** (original night-Cairo key art + logo) |
| Phone screenshots | Min 2, recommend 6–8; 16:9 or 9:16, min side 320px, max 3840px | **To capture on device** from the release candidate — never mockups presented as gameplay |
| Tablet screenshots | 7" and 10" sets if tablet support is claimed | Only if actually tested on tablet |
| Promo video (optional) | 30–60s real gameplay capture | Optional; real capture only |
| iOS icon set | 1024×1024 + generated sizes | Only when an iOS build exists |

Screenshot shot list (capture in this order, Arabic UI first for the
primary listing, English set second):

1. Main menu with stage/mode cards visible.
2. Nile Corniche at speed, nitro active.
3. Downtown drift with smoke/score visible.
4. Giza stage wide shot.
5. Garage / paint shop.
6. Results screen with stars and rewards.
7. Achievements or leaderboard screen.
8. Ring Road night traffic.

Rules: screenshots must come from the submitted build on a real device;
no editor captures, no added effects, no text overlays that promise
features the build lacks.

## Listing draft — English

**Title (≤30 chars):** `3Fareet: Cairo Night Racing`

**Short description (≤80 chars):**
`Original arcade night racing on Egypt's streets. Drift, boost, win cups.`

**Full description (draft):**

> Race through the night streets of Egypt in 3Fareet, an original arcade
> racer built around speed, drifting, and spirit-charged nitro.
>
> - 5 stages: Cairo Night, Nile Corniche, Downtown, Giza, and the Ring Road
> - 5 race modes: Sprint, Circuit, Time Trial, Drift, and Elimination
> - 3 championship cups plus a daily event
> - Garage upgrades (engine, tires, nitro, visual) and paint shop
> - Tilt + touch steering, with sensitivity and accessibility options
> - Local achievements and per-stage leaderboards
> - Arabic and English, switchable in settings
> - Original cars, streets, music, and sound — made for this game
>
> No account needed. Progress, achievements, and leaderboards are stored
> on your device.

Feature lines must be trimmed to whatever the submitted build actually
contains (e.g. remove the daily event line if it is disabled).

## Listing draft — العربية

**العنوان:** `عفاريت الأسفلت: سباقات القاهرة`

**الوصف المختصر:**
`سباقات ليلية أصلية في شوارع مصر. دريفت، نيترو، وبطولات كؤوس.`

**الوصف الكامل (مسودة):**

> سابق في شوارع مصر بالليل في «عفاريت الأسفلت»، لعبة سباقات أركيد أصلية
> مبنية على السرعة والدريفت ونيترو العفريت.
>
> - ٥ مراحل: القاهرة ليلاً، كورنيش النيل، وسط البلد، الجيزة، والدائري
> - ٥ أنماط سباق: سباق سريع، حلبة، ضد الوقت، دريفت، وإقصاء
> - ٣ بطولات كؤوس وحدث يومي
> - تطويرات جراج (محرك، كاوتش، نيترو، شكل) ومحل دهان
> - توجيه بالإمالة واللمس مع خيارات حساسية وإتاحة
> - إنجازات محلية ولوحات متصدرين لكل مرحلة
> - عربي وإنجليزي، التبديل من الإعدادات
> - عربيات وشوارع وموسيقى وأصوات أصلية اتعملت للعبة دي
>
> من غير حساب. تقدمك وإنجازاتك ولوحات المتصدرين محفوظة على جهازك.

## Privacy notes (for the store data-safety / privacy forms)

Current build behaviour, to re-verify at submission time:

- **No account, no login, no network leaderboard.** Achievements,
  leaderboards, settings, tutorial state, and career progress are stored
  locally on the device (PlayerPrefs) and never transmitted.
- **Player name** entered for leaderboards stays on the device; it is not
  shared with other players.
- **No ads / analytics SDK** is integrated in the Unity client at the time
  of writing. If ads or analytics are added before release, this section
  and both store forms must be updated *before* that build ships, and the
  "stored on your device" line above must be revised.
- **Permissions:** gyroscope/motion is used for tilt steering; vibration
  for haptics. No location, contacts, camera, or microphone access.
- **Age rating:** arcade racing with fictional cars; no gambling, no
  user-generated content sharing, no chat. Complete the store
  questionnaires against the final build rather than copying this note.

## Pre-submission gates

1. Release candidate built and played on a real device (see
   `docs/SMOKE_TEST_CHECKLIST.md`); `docs/releases/LAST_VERIFIED_APK.md`
   updated only after that.
2. Icon/feature graphic/screenshots exported at the specs above and
   checked at small sizes for legibility.
3. Listing text re-checked line-by-line against the submitted build.
4. Privacy/data-safety forms match the submitted build's actual SDKs and
   permissions.

## Generated assets (procedural, original)

`tools/store/generate_store_assets.py` (Pillow, deterministic) draws
original night-Cairo key art from primitives — no third-party art,
logos, or cars — into `docs/store/assets/`:

| File | Spec | Use |
|---|---|---|
| `icon_1024.png` | 1024×1024, no alpha | Source / iOS-size icon |
| `icon_512.png` | 512×512 | Play Store icon |
| `feature_graphic_1024x500.png` | 1024×500 | Play feature graphic |
| `adaptive_foreground_432.png` | 432×432 RGBA | Android adaptive icon foreground |
| `adaptive_background_432.png` | 432×432 | Android adaptive icon background |

Regenerate with `python3 tools/store/generate_store_assets.py`
(Arabic title is drawn only when Pillow has libraqm shaping).
This is draft key art to unblock store setup; it does not replace
`unity_game/Assets/Afareet/Branding/afareet_app_icon.png` in the game
until approved, and screenshots must still be real device captures.

## Crash reports (data-safety update)

The client captures crash/error reports **locally only**
(`CrashReporter`, `persistentDataPath/crash_reports/`): app/Unity
version, platform, device model, OS, GPU, timestamps, breadcrumbs, log
tail. No player name, save data, or identifiers; **no network upload
exists in the build**. Sharing is gated behind an explicit opt-in
toggle (default off) that has not shipped with an endpoint yet. If an
uploader ships, update this section and both store data-safety forms
in the same release, and declare "crash logs / diagnostics" as
collected only with that consent.
