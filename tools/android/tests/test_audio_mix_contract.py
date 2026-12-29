import math
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
CORE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Core"


def clamp01(v):
    return max(0.0, min(1.0, v))


def engine(speed_kph, throttle, nitro, is_player):
    """Python mirror of AudioMixPolicy.Engine."""
    gear_tops = [45, 75, 110, 150, 190, 240]
    abs_speed = abs(speed_kph)
    gear = next((i + 1 for i, top in enumerate(gear_tops) if abs_speed <= top), 6)
    band_low = 0 if gear <= 1 else gear_tops[gear - 2] * 0.72
    band_high = gear_tops[gear - 1]
    band01 = clamp01((abs_speed - band_low) / max(1.0, band_high - band_low))
    if abs_speed < 2:
        rpm = 0.16 + throttle * 0.42
    else:
        rpm = 0.34 + band01 * 0.62 + (throttle - 0.35) * 0.07
    if nitro:
        rpm += 0.05
    rpm = max(0.10, min(0.55 if speed_kph < -0.5 else 1.0, rpm))
    speed01 = clamp01(abs_speed / 220)
    load = clamp01(throttle * (0.45 + 0.55 * (1 - speed01)) + (0.25 if nitro else 0))
    budget = 1.0 if is_player else 0.55
    t = clamp01((rpm - 0.45) / 0.55)
    smooth = t * t * (3 - 2 * t)
    low = (0.22 * (1 - rpm * 0.55) + load * 0.035) * budget
    mid = (0.15 * math.sin(math.pi * clamp01(rpm)) + load * 0.02) * budget
    high = (0.20 * smooth + load * 0.03) * budget
    total = low + mid + high
    if total > 0.52:
        low, mid, high = (g * 0.52 / total for g in (low, mid, high))
    return gear, rpm, low + mid + high


class AudioMixContractTests(unittest.TestCase):
    def test_engine_budget_and_rpm_hold_across_range(self):
        for speed in range(-30, 261, 10):
            for throttle in (0.0, 0.25, 0.5, 0.75, 1.0):
                gear, rpm, gain = engine(speed, throttle, throttle > 0.9, True)
                self.assertTrue(1 <= gear <= 6)
                self.assertTrue(0.10 <= rpm <= 1.0)
                self.assertLessEqual(gain, 0.52 + 1e-9)

    def test_rpm_drops_on_upshift_and_reverse_is_capped(self):
        self.assertLess(engine(47, 1, False, True)[1], engine(44, 1, False, True)[1])
        self.assertLessEqual(engine(-60, 1, False, True)[1], 0.55)

    def test_policy_and_settings_contract_markers(self):
        policy = (VEHICLE / "AudioMixPolicy.cs").read_text(encoding="utf-8")
        settings = (VEHICLE / "AudioSettings.cs").read_text(encoding="utf-8")
        for marker in ("MaxEngineGainSum", "StepDuck", "SourcePriority", "ValidateContract"):
            self.assertIn(marker, policy)
        for key in ("afareet.audio.master", "afareet.audio.music", "afareet.audio.sfx", "afareet.audio.muted"):
            self.assertIn(key, settings)
        self.assertIn("Time.timeScale <= 0.0001f", settings)
        self.assertIn("RequestMusicDuck", settings)

    def test_presentation_wiring_and_pause_truth(self):
        engine_src = (VEHICLE / "VehicleEngineAudioPresentation.cs").read_text(encoding="utf-8")
        sfx_src = (VEHICLE / "VehicleDrivingSfxPresentation.cs").read_text(encoding="utf-8")
        music_src = (CORE / "CairoMusicLifecycle.cs").read_text(encoding="utf-8")
        for src in (engine_src, sfx_src, music_src):
            self.assertIn("AudioSettings.IsPaused", src)
            self.assertIn("AudioSettings.SfxGain", src) if src is not music_src else None
        self.assertIn("midSource", engine_src)
        self.assertIn("shiftDipRemaining", engine_src)
        self.assertIn("OnCollisionStay", sfx_src)
        self.assertIn("PlayCountdown", music_src)
        self.assertIn("PlayFinish", music_src)
        self.assertIn("StepDuck", music_src)

    def test_no_copyrighted_or_external_audio_references(self):
        for path in (
            VEHICLE / "AudioMixPolicy.cs",
            VEHICLE / "AudioSettings.cs",
            VEHICLE / "VehicleEngineAudioPresentation.cs",
            VEHICLE / "VehicleDrivingSfxPresentation.cs",
            CORE / "CairoMusicLifecycle.cs",
        ):
            src = path.read_text(encoding="utf-8").lower()
            for banned in ("resources.load", "www.", "http://", "https://", ".mp3", ".wav", ".ogg"):
                self.assertNotIn(banned, src, f"{banned} in {path.name}")


if __name__ == "__main__":
    unittest.main()
