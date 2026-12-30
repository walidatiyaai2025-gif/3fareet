import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
POLICY = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Traffic/CairoTrafficPolicy.cs"
PASS = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Traffic/CairoTrafficPass.cs"
BUILDER = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Traffic/TrafficVehicleMeshBuilder.cs"


def const(source, name):
    match = re.search(rf"{name} = ([0-9.]+)f?;", source)
    assert match, name
    return float(match.group(1))


class CairoTrafficContractTests(unittest.TestCase):
    def test_lanes_inside_road_and_parked_beyond_rail(self):
        source = POLICY.read_text(encoding="utf-8")
        self.assertLess(const(source, "LaneLateral"), const(source, "RoadHalfWidth"))
        self.assertGreater(const(source, "ParkedLateral"), const(source, "RailLateral"))

    def test_pool_and_tier_bounds_are_bounded(self):
        source = POLICY.read_text(encoding="utf-8")
        self.assertLessEqual(const(source, "TrafficPoolSize"), 12)
        self.assertLessEqual(const(source, "ParkedCarCount"), 16)
        self.assertLess(const(source, "FullTierDistance"), const(source, "HiddenTierDistance"))
        self.assertGreater(
            const(source, "RespawnLeadDistance"), const(source, "FullTierDistance")
        )

    def test_traffic_layer_stays_out_of_race_and_other_workers(self):
        for path in (POLICY, PASS, BUILDER):
            source = path.read_text(encoding="utf-8")
            for forbidden in ("RaceRanking", "AiRacer", "ChaseCamera", "ArcadeCarController"):
                self.assertNotIn(forbidden, source, f"{path.name} must not touch {forbidden}")

    def test_ambient_cars_are_visual_only_and_self_installing(self):
        source = PASS.read_text(encoding="utf-8")
        self.assertIn("RuntimeInitializeOnLoadMethod", source)
        self.assertIn("AFAREET_U3D_TRF001_TRAFFIC_ACTIVE", source)
        self.assertIn("verified=false", source)
        self.assertNotIn("AddComponent<BoxCollider>", source)
        self.assertNotIn("AddComponent<Rigidbody>", source)
        self.assertNotIn("AddComponent<Light>", source)


if __name__ == "__main__":
    unittest.main()
