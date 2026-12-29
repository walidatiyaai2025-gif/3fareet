"""Q2-HANDLING-001 nitro/spirit contract (NFS section 3).

Python mirror of NitroBoostPolicy meter/force curves plus source markers
pinning the C# hooks, so the contract is checkable without Unity.
Presentation (FOV/audio/flame/streak rendering) is owned by Q3/Q4/Q5;
here we only pin that the values exist and track boost blend.
"""

import math
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
HANDLING = VEHICLE / "Handling"

# Mirror of NitroBoostPolicy constants.
MAX_BONUS = 0.14
DRIFT_PER_SCORE = 0.00015
MAX_DRIFT = 0.10
NEAR_MISS_MIN, NEAR_MISS_MAX = 0.02, 0.07
CLEAN_MIN_S, CLEAN_FULL_S = 2.0, 8.0
CLEAN_MIN_RATIO, MAX_CLEAN = 0.35, 0.03
DRAFT_MIN_GAP, DRAFT_PEAK_GAP, DRAFT_MAX_GAP = 2.5, 8.0, 28.0
DRAFT_MAX_LATERAL, DRAFT_MIN_RATIO = 2.2, 0.30
MAX_DRAFT_REFILL, MAX_SLIPSTREAM_ACCEL = 0.055, 2.2
LOW_SPEED_SCALE, FULL_FORCE_RATIO = 0.65, 0.45
TAPER_START, TAPER_FLOOR = 0.88, 0.15
STREAK_THRESHOLD = 0.35


def clamp(v, lo, hi):
    if math.isnan(v):
        return lo
    return max(lo, min(hi, v))


def clamp01(v):
    return clamp(v, 0.0, 1.0)


def lerp(a, b, t):
    return a + (b - a) * clamp01(t)


def inverse_lerp(a, b, v):
    if abs(b - a) <= 0.0001:
        return 1.0 if v >= b else 0.0
    return clamp01((v - a) / (b - a))


def smooth01(t):
    x = clamp01(t)
    return x * x * (3.0 - 2.0 * x)


def drift_refill(score_rate):
    return clamp(score_rate * DRIFT_PER_SCORE, 0.0, MAX_DRIFT)


def clean_refill(speed, max_speed, seconds_since_contact, grounded):
    if not grounded or max_speed <= 0:
        return 0.0
    ratio = speed / max_speed
    if ratio < CLEAN_MIN_RATIO or seconds_since_contact < CLEAN_MIN_S:
        return 0.0
    streak = smooth01(inverse_lerp(CLEAN_MIN_S, CLEAN_FULL_S, seconds_since_contact))
    speed_scale = smooth01(inverse_lerp(CLEAN_MIN_RATIO, 1.0, ratio))
    return MAX_CLEAN * streak * speed_scale


def drafting_strength(gap, lateral, speed, max_speed):
    if max_speed <= 0 or gap < DRAFT_MIN_GAP or gap > DRAFT_MAX_GAP:
        return 0.0
    ratio = speed / max_speed
    if ratio < DRAFT_MIN_RATIO:
        return 0.0
    if gap <= DRAFT_PEAK_GAP:
        gap_scale = smooth01(inverse_lerp(DRAFT_MIN_GAP, DRAFT_PEAK_GAP, gap))
    else:
        gap_scale = 1.0 - smooth01(inverse_lerp(DRAFT_PEAK_GAP, DRAFT_MAX_GAP, gap))
    lateral_scale = 1.0 - smooth01(inverse_lerp(0.0, DRAFT_MAX_LATERAL, abs(lateral)))
    speed_scale = smooth01(inverse_lerp(DRAFT_MIN_RATIO, 1.0, ratio))
    return clamp01(gap_scale * lateral_scale * speed_scale)


def bonus_refill(drift_score_rate, clean, drafting):
    total = (
        drift_refill(drift_score_rate)
        + clamp(clean, 0.0, MAX_CLEAN)
        + MAX_DRAFT_REFILL * clamp01(drafting)
    )
    return clamp(total, 0.0, MAX_BONUS)


def force_scale(speed_ratio, top_speed_multiplier):
    scale = lerp(
        LOW_SPEED_SCALE, 1.0,
        smooth01(inverse_lerp(0.0, FULL_FORCE_RATIO, speed_ratio)),
    )
    boosted_top = max(top_speed_multiplier, 1.0)
    taper = lerp(
        1.0, TAPER_FLOOR,
        smooth01(inverse_lerp(TAPER_START * boosted_top, boosted_top, speed_ratio)),
    )
    return scale * taper


class Q2NitroContractTests(unittest.TestCase):
    def test_meter_sources_bounded_and_stack_capped(self):
        self.assertEqual(drift_refill(0.0), 0.0)
        self.assertLessEqual(drift_refill(100000.0), MAX_DRIFT)
        self.assertAlmostEqual(bonus_refill(100000.0, 100.0, 1.0), MAX_BONUS)
        self.assertEqual(bonus_refill(0.0, 0.0, 0.0), 0.0)
        self.assertGreater(
            lerp(NEAR_MISS_MIN, NEAR_MISS_MAX, 1.0),
            lerp(NEAR_MISS_MIN, NEAR_MISS_MAX, 0.0),
        )

    def test_clean_racing_gates(self):
        self.assertAlmostEqual(clean_refill(48, 48, 10, True), MAX_CLEAN)
        self.assertEqual(clean_refill(48, 48, 0.5, True), 0.0)
        self.assertEqual(clean_refill(9.6, 48, 10, True), 0.0)
        self.assertEqual(clean_refill(48, 48, 10, False), 0.0)
        self.assertGreater(clean_refill(48, 48, 8, True),
                           clean_refill(48, 48, 3, True))

    def test_drafting_wake_window(self):
        self.assertAlmostEqual(drafting_strength(8, 0, 48, 48), 1.0)
        self.assertEqual(drafting_strength(1, 0, 48, 48), 0.0)
        self.assertEqual(drafting_strength(60, 0, 48, 48), 0.0)
        self.assertEqual(drafting_strength(8, 5, 48, 48), 0.0)
        self.assertEqual(drafting_strength(8, 0, 4.8, 48), 0.0)
        self.assertAlmostEqual(
            MAX_SLIPSTREAM_ACCEL * drafting_strength(8, 0, 48, 48),
            MAX_SLIPSTREAM_ACCEL,
        )

    def test_force_curve_real_then_tapers(self):
        self.assertAlmostEqual(force_scale(0.0, 1.2), LOW_SPEED_SCALE)
        self.assertAlmostEqual(force_scale(0.6, 1.2), 1.0)
        self.assertAlmostEqual(force_scale(1.2, 1.2), TAPER_FLOOR)
        self.assertGreater(force_scale(0.6, 1.2), force_scale(1.2, 1.2) * 2)

    def test_light_streak_hook_lags_blend(self):
        streak = lambda blend: smooth01(inverse_lerp(STREAK_THRESHOLD, 1.0, blend))
        self.assertEqual(streak(0.0), 0.0)
        self.assertEqual(streak(STREAK_THRESHOLD), 0.0)
        self.assertAlmostEqual(streak(1.0), 1.0)

    def test_csharp_contract_markers(self):
        nitro = (HANDLING / "NitroBoostPolicy.cs").read_text(encoding="utf-8")
        for marker in (
            "AudioIntensity", "AudioPitchScale", "LightStreakIntensity",
            "FovDeltaDegrees", "ExhaustIntensity",
            "GrantNearMiss", "GrantInstantRefill",
            "CleanRacingRefillPerSecond", "DraftingStrength",
            "DraftingRefillPerSecond",
            "SlipstreamAccelerationMetersPerSecondSquared",
            "BonusRefillPerSecond", "NitroMeterSources",
            "MaxBonusRefillPerSecond", "NearMissCooldownSeconds",
            "TopSpeedForceTaperStartRatio",
        ):
            self.assertIn(marker, nitro)

        spirit = (VEHICLE / "VehicleSpiritPolicy.cs").read_text(encoding="utf-8")
        for marker in (
            "StepNitroEnergyWithBonus", "CleanRacingRefillPerSecond",
            "DraftingStrength", "NitroBoostPolicy.",
        ):
            self.assertIn(marker, spirit)

        modifier = (VEHICLE / "ArcadeDriveModifier.cs").read_text(encoding="utf-8")
        for marker in ("NitroForceMultiplier", "WithNitroForceMultiplier", "Compose"):
            self.assertIn(marker, modifier)


if __name__ == "__main__":
    unittest.main()
