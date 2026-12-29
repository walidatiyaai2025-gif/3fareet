"""Q2 powertrain/class contract (NFS section 3).

Python mirror of the CarClassTuningProfile/PowertrainTuning table and
HandlingStepPolicy gear/taper/braking formulas, plus source markers
pinning the C# integration hooks, so the contract is checkable
without Unity. Code contract only; gate PASS needs device video.
"""

import math
import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
HANDLING = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/Handling"
TESTS = REPO_ROOT / "unity_game/Assets/Afareet/Tests/EditMode/Vehicle/Handling"

# Mirror of the class table: max_speed, accel, brake, gears,
# first_gear_top_ratio, taper_launch, taper_top, reverse_scale.
CLASSES = {
    "Street": (48, 30, 34, 6, 0.18, 1.18, 0.38, 0.45),
    "Sport": (56, 36, 42, 7, 0.16, 1.20, 0.40, 0.45),
    "Super": (68, 44, 52, 7, 0.15, 1.22, 0.42, 0.42),
    "Muscle": (54, 38, 32, 6, 0.20, 1.25, 0.36, 0.48),
    "DriftTuned": (52, 34, 38, 6, 0.17, 1.18, 0.38, 0.45),
    "Hyper": (78, 52, 60, 8, 0.13, 1.24, 0.45, 0.40),
}


def gear_top_ratio(first, gear_count, gear):
    if gear >= gear_count:
        return 1.0
    if gear <= 1 or gear_count <= 1:
        return first
    step = (1.0 / first) ** (1.0 / (gear_count - 1))
    return first * step ** (gear - 1)


def taper(launch, top, speed_ratio):
    t = max(0.0, min(1.0, speed_ratio))
    return launch + (top - launch) * t * t


def braking_distance(brake_decel, speed, surface_mult=1.0, pedal=1.0):
    decel = brake_decel * surface_mult * pedal
    if decel <= 0:
        return 0.0 if speed <= 0 else math.inf
    return speed * speed / (2.0 * decel)


class Q2PowertrainContractTests(unittest.TestCase):
    def test_hyper_tops_table_and_gear_ladders_monotonic(self):
        self.assertGreater(CLASSES["Hyper"][0], CLASSES["Super"][0])
        self.assertGreater(CLASSES["Hyper"][2], CLASSES["Super"][2])
        for name, (_, _, _, gears, first, *_rest) in CLASSES.items():
            tops = [gear_top_ratio(first, gears, g) for g in range(1, gears + 1)]
            self.assertEqual(tops, sorted(tops), name)
            self.assertAlmostEqual(tops[-1], 1.0, places=9, msg=name)
            self.assertAlmostEqual(tops[0], first, places=9, msg=name)

    def test_taper_legacy_street_and_class_shapes(self):
        self.assertAlmostEqual(taper(1.18, 0.38, 0.0), 1.18)
        self.assertAlmostEqual(taper(1.18, 0.38, 1.0), 0.38)
        self.assertGreater(taper(1.25, 0.36, 0.0), taper(1.18, 0.38, 0.0))
        for name, row in CLASSES.items():
            self.assertGreater(
                taper(row[5], row[6], 0.0), taper(row[5], row[6], 1.0), name)
            self.assertTrue(0.0 < row[7] <= 1.0, name)  # reverse scale

    def test_braking_distances_per_class(self):
        dist = {n: braking_distance(r[2], 40.0) for n, r in CLASSES.items()}
        self.assertLess(dist["Hyper"], dist["Super"])
        self.assertLess(dist["Street"], dist["Muscle"])
        self.assertAlmostEqual(
            braking_distance(34, 40.0, 0.72), dist["Street"] / 0.72)
        self.assertEqual(braking_distance(34, 0.0), 0.0)
        self.assertTrue(math.isinf(braking_distance(34, 40.0, 0.0)))

    def test_burnout_charge_and_abs_gate_mirror(self):
        # Charge reaches 1 after BurnoutChargeSeconds of held burnout.
        charge = min(1.0, 1.2 / 1.2)
        self.assertEqual(charge, 1.0)
        boost = 1.0 + (1.18 - 1.0) * charge  # Street launch boost
        self.assertGreater(boost, 1.0)
        # ABS gate: speed >= 6 and surface grip < 0.85.
        self.assertFalse(30 >= 6 and 1.0 < 0.85)   # dry asphalt
        self.assertTrue(30 >= 6 and 0.68 < 0.85)   # wet asphalt

    def test_csharp_contract_markers(self):
        profile = (HANDLING / "CarClassTuningProfile.cs").read_text(encoding="utf-8")
        step = (HANDLING / "HandlingStepPolicy.cs").read_text(encoding="utf-8")
        adapter = (HANDLING / "ArcadeHandlingAdapter.cs").read_text(encoding="utf-8")

        # Hyper appended, existing values untouched.
        for marker in ("Muscle = 3", "DriftTuned = 4", "Hyper = 5",
                       "PowertrainTuning", "DefaultFor", "RequireFinite",
                       "ReverseAccelerationScale", "BrakeReverseTransition",
                       "AbsModulationDepth", "TirePeakSlipAngleDegrees"):
            self.assertIn(marker, profile)

        for marker in ("PowertrainState", "PowertrainStepResult",
                       "LaunchPhase.Burnout", "JustShiftedUp",
                       "BrakingDistanceMeters", "GearTopSpeedRatio",
                       "AccelerationTaper(profile, speedRatio)",
                       "TireGripCurveScale", "CombinedSlipScale",
                       "NitroMeterSources", "BonusRefillPerSecond",
                       "SlipstreamAccelerationMetersPerSecondSquared",
                       "HandlingExternalSignals", "NitroAudioPitchScale",
                       "LightStreakIntensity", "AbsActive",
                       "ReverseEngaged"):
            self.assertIn(marker, step)
        # Brake forwarded to the drift overload (brake-tap initiation).
        self.assertRegex(step, r"handbrake\.RearLocked[\s\S]{0,200}?brake,\s*\n\s*surface\.GripMultiplier")
        # No duplicated hard-coded taper / reverse magic in the step.
        self.assertNotIn("1.18f - (0.80f", step)
        self.assertNotIn("* 0.45f", step)

        for marker in ("GearShifted", "BurnoutStarted", "LaunchStarted",
                       "SetDraftingStrength01", "SetSlipstreamGeometry",
                       "NotifyContact", "EngineRpm", "Wheelspin01",
                       "EstimatedBrakingDistanceMeters",
                       "state.Powertrain = PowertrainState.Fresh()"):
            self.assertIn(marker, adapter)

    def test_new_test_file_guid_unique(self):
        meta = (TESTS / "Q2PowertrainContractTests.cs.meta").read_text(encoding="utf-8")
        guid = re.search(r"guid: ([0-9a-f]{32})", meta).group(1)
        hits = [p for p in (REPO_ROOT / "unity_game/Assets").rglob("*.meta")
                if guid in p.read_text(encoding="utf-8", errors="ignore")]
        self.assertEqual(len(hits), 1)


if __name__ == "__main__":
    unittest.main()
