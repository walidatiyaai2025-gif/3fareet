"""Q5-AUDIO-001 contract: engine/SFX presentation (NFS instructions s11).

Static source audit only -- this never proves audibility, loop seams or
mix balance on a device, and it does not pass Gate Q5. It locks the
section-11 coverage end-state:

  RPM-layered engine coloured per car class, gear shifts (up + down,
  cooldown-gated), skid/drift loop, nitro loop + burst, scrape,
  near-miss whoosh, traffic/rival horn, countdown and UI events --
  all routed to the original generated SoundBank clips on disk, with
  no placeholder beeps added in the Q5-owned files.

Call sites in shared files (RaceAudioDirector, AfareetBootstrap,
CairoMusicLifecycle, UI overlays) are asserted read-only here; this
task does not edit them.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
CORE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Core"
UI = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/UI"
AUDIO = REPO_ROOT / "unity_game/Assets/Afareet/Resources/Audio"

ENGINE = VEHICLE / "VehicleEngineAudioPresentation.cs"
DRIVING = VEHICLE / "VehicleDrivingSfxPresentation.cs"
POLICY = VEHICLE / "SoundEventPolicy.cs"
EDITMODE = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Q5EngineAudioContractTests.cs"
)


def read(path):
    if not path.is_file():
        raise AssertionError(f"Q5 audit: expected file missing: {path}")
    return path.read_text(encoding="utf-8")


class Q5EngineAudioContractTests(unittest.TestCase):
    def test_engine_layers_and_per_class_voice(self):
        engine = read(ENGINE)
        policy = read(POLICY)
        for layer in ("EngineIdle", "EngineLow", "EngineMid", "EngineHigh",
                      "EngineLoad", "EngineNitro", "WindLow", "WindHigh"):
            self.assertIn(f"SoundBank.Id.{layer}", engine)
        # Per-class colouring: player profile + rival cycle, bounded
        # scales re-normalised inside the shared engine gain budget.
        self.assertIn("EngineVoiceForClass", policy)
        self.assertIn("RivalEngineClass", policy)
        self.assertIn("CurrentVoice()", engine)
        self.assertIn("adapter.Profile.Class", engine)
        self.assertIn("MaxEngineGainSum", engine)
        pitches = [float(v) for v in
                   re.findall(r"PitchScale = ([\d.]+)f, IdleGainScale", policy)]
        self.assertEqual(len(pitches), 6, pitches) # +Hyper voice (Q2/Q5)
        self.assertEqual(len(set(pitches)), 6, pitches)
        for pitch in pitches:
            self.assertTrue(0.82 <= pitch <= 1.18, pitch)
        for car_class in ("Street", "Sport", "Super", "Muscle", "DriftTuned", "Hyper"):
            self.assertIn(f"CarClass.{car_class}", policy)

    def test_gear_shifts_up_down_cooldown_gated(self):
        engine = read(ENGINE)
        policy = read(POLICY)
        self.assertIn("SoundEventPolicy.Shift(", engine)
        self.assertIn("ShiftCooldownSeconds", policy)
        self.assertIn("IsUpshift", policy)
        self.assertIn("SoundBank.Id.GearShift", engine)
        self.assertIn("SoundBank.Id.Backfire", engine)
        self.assertIn("ShouldBackfire", engine)
        # Stale shift/backfire edges cannot fire after pause/cull.
        self.assertIn("SyncEdgeState()", engine)

    def test_skid_nitro_scrape_presentation(self):
        driving = read(DRIVING)
        policy = read(POLICY)
        for sound_id in ("SkidDrift", "Handbrake", "NitroLoop",
                         "NitroBoost", "Scrape"):
            self.assertIn(f"SoundBank.Id.{sound_id}", driving)
        self.assertIn("AudioMixPolicy.SkidGain", driving)
        self.assertIn("car.IsGrounded", driving)  # no airborne skid
        self.assertIn("TangentialSlideSpeed", policy)
        self.assertIn("GetContact(0)", driving)
        self.assertIn("NitroBurstReady", policy)
        self.assertIn("RequestMusicDuck", driving)
        # Culled rivals cannot bypass the voice budget with crashes.
        self.assertIn("voicesCulled) return", driving)
        self.assertIn("SyncEdgeState()", driving)
        self.assertIn("OnCollisionStay", driving)

    def test_near_miss_horn_countdown_ui_call_sites(self):
        # Shared-file call sites, asserted read-only (not edited here).
        director = read(CORE / "RaceAudioDirector.cs")
        self.assertIn("SoundBank.Id.NearMiss", director)
        self.assertIn("AudioMixPolicy.PassBy", director)
        self.assertIn("SoundBank.Id.CarHorn", director)

        bootstrap = read(CORE / "AfareetBootstrap.cs")
        self.assertIn("PlayCountdownStep", bootstrap)
        self.assertIn("SoundEventPolicy.CountdownStep", bootstrap)
        self.assertIn("SoundBank.Id.UiPause", bootstrap)
        self.assertIn("SoundBank.Id.UiResume", bootstrap)

        lifecycle = read(CORE / "CairoMusicLifecycle.cs")
        self.assertIn("SoundEventPolicy.CountdownId", lifecycle)
        self.assertIn("PlayUiSound", lifecycle)

        ui_sources = "".join(
            read(path) for path in (
                UI / "Menu/MainMenuOverlay.cs",
                UI / "ProductionRaceFlowOverlay.cs",
                UI / "StageSelectOverlay.cs",
            ))
        for sound_id in ("UiHover", "UiBack", "UiConfirm", "UiError",
                         "UiPurchase", "UiEquip"):
            self.assertIn(f"SoundBank.Id.{sound_id}", ui_sources)
        self.assertIn("RequestUiClick", ui_sources)

    def test_section11_clips_exist_on_disk(self):
        # Every section-11 event routes to a real generated clip in
        # Resources/Audio (original synthesis, docs/audio/), so no
        # event depends on a placeholder tone at runtime.
        for clip in (
            "engine/idle", "engine/low", "engine/mid", "engine/high",
            "engine/load", "engine/nitro", "engine/gear_shift",
            "engine/backfire", "driving/skid_drift", "driving/handbrake",
            "driving/nitro_loop", "driving/nitro_boost",
            "driving/wind_low", "driving/wind_high", "impact/scrape",
            "gameplay/near_miss", "ambience/car_horn",
            "music/countdown_3", "music/countdown_2",
            "music/countdown_1", "music/countdown_go",
            "ui/click", "ui/hover", "ui/back", "ui/confirm",
            "ui/error", "ui/purchase", "ui/equip", "ui/pause",
            "ui/resume",
        ):
            self.assertTrue((AUDIO / f"{clip}.wav").is_file(), clip)

    def test_no_placeholder_beeps_in_q5_owned_files(self):
        for path in (ENGINE, DRIVING, POLICY):
            src = read(path)
            for banned in ("CountdownBeep", "GoTone", "UiClick()",
                           "http://", "https://", ".mp3", ".ogg"):
                self.assertNotIn(banned, src, f"{banned} in {path.name}")

    def test_editmode_contract_tests_present(self):
        tests = read(EDITMODE)
        for marker in ("EveryClassHasADistinctBoundedEngineVoice",
                       "UpshiftNeedsThrottleAndCooldown",
                       "DownshiftBlipsSofterAndReverseNeverShifts",
                       "ScrapeFollowsTangentialSlideOnly",
                       "NitroBurstRearmCooldown"):
            self.assertIn(marker, tests)
        self.assertTrue(Path(str(EDITMODE) + ".meta").is_file())


if __name__ == "__main__":
    unittest.main()
