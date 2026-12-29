"""Q2-HANDLING-001 contract: collisions/recovery (NFS instructions s3).

Static source audit only -- never proves device behaviour. Locks the
collision/recovery invariants: wall scrape loses 5-10% with a sparks
hook, head-on never stops (retention floor), car-car shove is
relative-velocity with a capped other-car delta, traffic is forgiving,
stuck/flip auto-recovery within 2 s, wrong-way indicator hook.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
SLIDE = VEHICLE / "CollisionSlidePolicy.cs"
IMPACT = VEHICLE / "Handling/ImpactClassificationPolicy.cs"
CRASH = VEHICLE / "CrashResponsePass.cs"
RECOVERY = VEHICLE / "VehicleRecoveryPolicy.cs"
TRACKER = VEHICLE / "LastCheckpointTracker.cs"


def read(path):
    assert path.is_file(), f"missing {path.relative_to(REPO_ROOT)}"
    return path.read_text(encoding="utf-8")


def const_float(source, name):
    match = re.search(rf"const\s+float\s+{name}\s*=\s*([0-9.]+)f", source)
    assert match, f"constant {name} not found"
    return float(match.group(1))


class Q2CollisionContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.slide = read(SLIDE)
        cls.impact = read(IMPACT)
        cls.crash = read(CRASH)
        cls.recovery = read(RECOVERY)
        cls.tracker = read(TRACKER)

    def test_scrape_band_is_five_to_ten_percent(self):
        self.assertAlmostEqual(const_float(self.slide, "ScrapeMinSpeedRetention"), 0.90)
        self.assertAlmostEqual(const_float(self.slide, "ScrapeMaxSpeedRetention"), 0.95)
        self.assertIn("ShouldEmitSparks", self.impact)
        self.assertIn("event Action<float, Vector3> Scraped", self.crash)

    def test_head_on_never_stops(self):
        self.assertGreaterEqual(
            const_float(self.slide, "MinimumRetainedSpeedRatio"), 0.3)
        # Classification floor must not undercut the slide floor.
        self.assertIn("Math.Max(baseRetention - extra, 0.38f)", self.impact)
        self.assertIn("MaxPostImpactYawRadiansPerSecond", self.crash)

    def test_car_car_shove_relative_and_capped(self):
        self.assertIn("ResolveVehicleImpact", self.slide)
        self.assertIn("relativeNormalSpeed", self.slide)
        self.assertLessEqual(
            const_float(self.slide, "RivalMaxShoveDeltaMetersPerSecond"), 8)
        # Exactly one relay of a pair resolves the shove.
        self.assertIn("OwnsVehicleResolution", self.crash)

    def test_traffic_forgiving(self):
        self.assertIn("ImpactTargetKind.TrafficVehicle", self.impact)
        self.assertLess(
            const_float(self.slide, "TrafficSelfImpulseShare"),
            const_float(self.slide, "RivalSelfImpulseShare"))

    def test_recovery_within_two_seconds_including_flip(self):
        self.assertLessEqual(
            const_float(self.recovery, "StuckSecondsBeforeAutoRecovery"), 2.0)
        self.assertLessEqual(
            const_float(self.recovery, "FlipSecondsBeforeAutoRecovery"), 2.0)
        self.assertIn("AdvanceFlipTimer", self.crash)
        self.assertIn("SafeRecoveryRotation", self.tracker)

    def test_wrong_way_hook(self):
        self.assertIn("IsWrongWay", self.recovery)
        self.assertIn("WrongWayChanged", self.tracker)


if __name__ == "__main__":
    unittest.main()
