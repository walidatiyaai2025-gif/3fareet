"""Q5 mix/music/haptics contract (NFS instructions s11).

Static source audit only -- never proves audibility, motor feel or
the merged-manifest VIBRATE permission on a device, and does not
pass Gate Q5. Locks: music ducking (event + engine sidechain),
persisted audio/haptics settings, near-miss/horn/countdown/UI
routed to SoundBank clips with synth beeps built only on a real
clip miss, and tiered/toggleable rumble/scrape/nitro/landing/
countdown haptics.
"""

import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
CORE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Core"
AUDIO = REPO_ROOT / "unity_game/Assets/Afareet/Resources/Audio"
EDITMODE = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Q5MixHapticsContractTests.cs"
)


def read(path):
    if not path.is_file():
        raise AssertionError(f"Q5 audit: expected file missing: {path}")
    return path.read_text(encoding="utf-8")


class Q5MixHapticsContractTests(unittest.TestCase):
    def test_music_ducking_event_and_engine_sidechain(self):
        policy = read(VEHICLE / "AudioMixPolicy.cs")
        for marker in ("StepDuck", "MusicGainLayered", "EngineDuck",
                       "CountdownDuck01", "ValidateQ5MixContract",
                       "public static HornMix Horn("):
            self.assertIn(marker, policy)
        settings = read(VEHICLE / "AudioSettings.cs")
        for marker in ("RequestMusicDuck", "CurrentDuckTarget",
                       "SetEngineDuck", "SetMusicIntensityTarget"):
            self.assertIn(marker, settings)
        # Duck hold is clamped: no session-long duck from a bad hold.
        self.assertIn("Mathf.Clamp(holdSeconds, 0f, 2f)", settings)
        lifecycle = read(CORE / "CairoMusicLifecycle.cs")
        self.assertIn("AudioMixPolicy.StepDuck", lifecycle)
        self.assertIn("AudioSettings.EngineDuck01", lifecycle)
        self.assertIn("AudioMixPolicy.CountdownDuck01", lifecycle)

    def test_persisted_settings(self):
        settings = read(VEHICLE / "AudioSettings.cs")
        for key in ("afareet.audio.master", "afareet.audio.music",
                    "afareet.audio.sfx", "afareet.audio.muted",
                    "afareet.audio.ambience"):
            self.assertIn(key, settings)
        self.assertIn("PlayerPrefs.Save()", settings)
        self.assertIn("public static void Reload()", settings)
        haptics = read(VEHICLE / "HapticsSettings.cs")
        for marker in ("afareet.haptics.enabled",
                       "afareet.haptics.intensity",
                       "public static void Reload()",
                       "public static void SetTier("):
            self.assertIn(marker, haptics)

    def test_no_synth_beep_behind_present_clips(self):
        lifecycle = read(CORE / "CairoMusicLifecycle.cs")
        # Bank music present -> synth layers are not even created:
        # the bank branch returns before MusicLayer construction.
        self.assertLess(lifecycle.index("bankMusic = SoundBank.Has"),
                        lifecycle.index("ProceduralAudioSynth.MusicLayer"))
        # One-shot fallbacks are lazy factories, never eager calls
        # passed into ClipOr.
        for eager in ("ClipOr(bankId", "CountdownBeep())",
                      "GoTone())", "UiClick())",
                      "CheckpointStinger())"):
            self.assertNotIn(eager, lifecycle)
        self.assertIn("BankOrSynth", lifecycle)
        # Invalid countdown step stays silent (no invented beep).
        self.assertIn("if (bankId == null) return;", lifecycle)
        director = read(CORE / "RaceAudioDirector.cs")
        for eager in ("ClipOr(SoundBank.Id.NearMiss",
                      "ClipOr(SoundBank.Id.CrowdLoop"):
            self.assertNotIn(eager, director)
        # Clips the fallback guards actually ship on disk.
        for clip in ("gameplay/near_miss", "ambience/car_horn",
                     "music/countdown_3", "music/countdown_2",
                     "music/countdown_1", "music/countdown_go",
                     "music/main_menu", "music/garage",
                     "music/final_lap", "ui/click", "ui/hover",
                     "ui/back", "ui/confirm", "ui/error"):
            self.assertTrue((AUDIO / f"{clip}.wav").is_file(), clip)

    def test_near_miss_horn_countdown_ui_wiring(self):
        director = read(CORE / "RaceAudioDirector.cs")
        self.assertIn("AudioMixPolicy.PassBy", director)
        self.assertIn("SoundBank.Id.NearMiss", director)
        self.assertIn("AudioMixPolicy.Horn(", director)
        self.assertIn("SoundBank.Id.CarHorn", director)
        # Whoosh gated to racing; stale longitudinal history cleared.
        self.assertIn("if (racing) UpdatePassBys();", director)
        self.assertIn("rivalLongitudinal.Clear()", director)
        lifecycle = read(CORE / "CairoMusicLifecycle.cs")
        self.assertIn("SoundEventPolicy.CountdownId", lifecycle)
        self.assertIn("TryConsumeUiSound", lifecycle)
        # Unknown/non-UI ids cannot mask wiring bugs as a click.
        self.assertIn('!soundId.StartsWith("ui/")', lifecycle)

    def test_haptics_tiered_toggleable_section11_events(self):
        policy = read(VEHICLE / "HapticsPolicy.cs")
        for marker in ("SurfaceRumble", "WallScrape", "NitroPulse",
                       "Landing", "CountdownTick", "CountdownGo",
                       "enum HapticTier", "TierForIntensity",
                       "IntensityForTier", "ReducedMotionScale",
                       "PerceptionFloorAmplitude"):
            self.assertIn(marker, policy)
        driver = read(VEHICLE / "HapticsDriver.cs")
        for marker in ("HapticsSettings.Enabled",
                       "HapticsSettings.Intensity",
                       "HapticsSettings.ReducedMotion",
                       "AudioSettings.IsPaused",
                       "android.permission.VIBRATE"):
            self.assertIn(marker, driver)
        relay = read(VEHICLE / "HapticsPass.cs")
        for marker in ("Haptics.SurfaceRumble", "Haptics.WallScrape",
                       "Haptics.NitroPulse", "Haptics.Landing",
                       "Haptics.NearMiss", "car.AcceptsPlayerInput"):
            self.assertIn(marker, relay)
        # Only the player's relay may cancel a live pattern.
        self.assertIn("if (IsPlayer) Haptics.Cancel();", relay)

    def test_vibrate_manifest_readonly_check(self):
        # No custom AndroidManifest ships in the repo (Unity
        # generates it), so VIBRATE can only be verified in the
        # built APK's merged manifest. If a manifest ever lands in
        # the repo, it must declare the permission.
        manifests = [
            p for p in (REPO_ROOT / "unity_game").rglob("AndroidManifest.xml")
            if ".git" not in p.parts
        ]
        for manifest in manifests:
            self.assertIn("android.permission.VIBRATE",
                          read(manifest), str(manifest))
        # The requirement is documented at the driver either way.
        self.assertIn("merged manifest",
                      read(VEHICLE / "HapticsDriver.cs"))

    def test_editmode_contract_tests_present(self):
        tests = read(EDITMODE)
        for marker in ("Q5MixContractHolds",
                       "MusicDuckingLowersButNeverSilences",
                       "HornOnlyFromClosingRivalInLaneBehind",
                       "HapticTiersMapOntoPersistedIntensity",
                       "Section11HapticsExistAndScaleWithTier",
                       "NonFiniteHapticsInputIsSilenceNotFullBuzz"):
            self.assertIn(marker, tests)
        self.assertTrue(Path(str(EDITMODE) + ".meta").is_file())


if __name__ == "__main__":
    unittest.main()
