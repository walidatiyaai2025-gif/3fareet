"""Q2 AI racing-line contract (NFS brief ss7/ss13, core only).

Static source audit of the four Q2-owned files. This never proves device
behaviour and never claims Q1/Q2 passed (owner-judged real-device video
only). It locks:

  - apex lines on the Q1 track: usable width = asphalt half (7 m hero /
    9 m Ring Road) minus 1.6 m edge margin; shoulder (2.5 m) and
    guardrail face (9.5/11.5 m) are never manoeuvre targets
  - distance-based (not sample-count) entry/apex/exit curvature windows,
    lateral-slope limit, duplicate-waypoint handling, curvature ceiling
  - same-physics planning budgets shared between the baked line and the
    legacy lookahead planner; speed/bias caps inside player physics
  - personality/blocking/nitro caps in the decision policy, and a
    closure-free (zero-alloc) Decide hot path
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
RACE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Race"
BUILDER = RACE / "AI/RacingLineBuilder.cs"
DECISION = RACE / "AI/AiDecisionPolicy.cs"
CORNER = RACE / "CornerSpeedPolicy.cs"
LOOKAHEAD = RACE / "RacingLineLookahead.cs"


def read(path):
    return path.read_text(encoding="utf-8")


def const_value(source, name):
    match = re.search(rf"{name}\s*=\s*([0-9]*\.?[0-9]+)f?\s*;", source)
    return float(match.group(1)) if match else None


class Q2AiLineContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.builder = read(BUILDER)
        cls.decision = read(DECISION)
        cls.corner = read(CORNER)
        cls.lookahead = read(LOOKAHEAD)

    def test_q1_width_standard_constants(self):
        self.assertEqual(const_value(self.builder, "Q1AsphaltHalfWidthMeters"), 7.0)
        self.assertEqual(const_value(self.builder, "Q1WideAsphaltHalfWidthMeters"), 9.0)
        self.assertEqual(const_value(self.builder, "Q1ShoulderWidthMeters"), 2.5)
        self.assertEqual(const_value(self.builder, "EdgeMarginMeters"), 1.6)
        # Guardrail face is derived, not a magic number: 7 + 2.5 = 9.5.
        self.assertIn("Q1AsphaltHalfWidthMeters + Q1ShoulderWidthMeters", self.builder)
        # Input half width capped at widest Q1 asphalt (guardrail offset
        # passed by mistake cannot plan a line on the shoulder).
        self.assertIn("AiMath.Clamp(roadHalfWidthMeters, 3f, MaxRoadHalfWidthMeters)",
                      self.builder)
        self.assertNotIn("roadHalfWidthMeters, 3f, 14f", self.builder)

    def test_aim_point_and_decision_usable_width_capped(self):
        self.assertIn("-UsableHalfWidthMeters, UsableHalfWidthMeters", self.builder)
        self.assertIn("AiDecisionPolicy.MaxUsableHalfWidthMeters", self.decision)
        self.assertIn("RacingLineBuilder.Q1WideAsphaltHalfWidthMeters", self.decision)
        self.assertNotIn("usableHalfWidthMeters, 0.5f, 14f", self.decision)

    def test_distance_based_windows_not_sample_counts(self):
        for token in ("ApexWindowMeters", "EntryExitWindowNearMeters",
                      "EntryExitWindowFarMeters", "AverageCurvatureWindow",
                      "AverageCurvatureNear", "LimitLateralSlope",
                      "MaxLateralSlopeMetersPerMeter", "DistinctNeighbour",
                      "MaxCurvaturePerMeter"):
            self.assertIn(token, self.builder)
        # Old fixed sample-count windows are gone.
        self.assertNotIn("i + 3, i + 6", self.builder)
        self.assertNotIn("i - 6, i - 3", self.builder)

    def test_same_physics_budgets_shared_and_capped(self):
        self.assertEqual(const_value(self.corner, "LateralAccelMetersPerSecond2"), 11.0)
        self.assertEqual(const_value(self.corner, "BrakingDecelMetersPerSecond2"), 7.5)
        self.assertIn("CornerSpeedPolicy.LateralAccelMetersPerSecond2", self.builder)
        self.assertIn("CornerSpeedPolicy.BrakingDecelMetersPerSecond2", self.builder)
        # Rival max target stays under player top speed 172.8 km/h.
        cap = const_value(self.builder, "MaxTargetSpeedCapKph")
        self.assertIsNotNone(cap)
        self.assertLess(cap, 172.8)
        self.assertIn("MaxCornerSpeedBias", self.builder)

    def test_corner_speed_radius_aware_and_sanitised(self):
        for token in ("CircumradiusMeters", "TargetSpeedKphForRadius",
                      "BrakingAllowanceKph", "BrakeFor"):
            self.assertIn(token, self.corner)
        # Runtime severity/speed clamped, not thrown on the hot path.
        self.assertIn("Mathf.Clamp01(Sanitize(severity01, 1f))", self.corner)

    def test_lookahead_distance_window_and_radius_braking(self):
        self.assertIn("lookaheadMeters", self.lookahead)
        self.assertIn("CircumradiusMeters", self.lookahead)
        self.assertIn("BrakingAllowanceKph", self.lookahead)
        self.assertIn("distanceMeters / 35f", self.lookahead)
        # Pace (catch-up) scaling capped both ways.
        self.assertEqual(const_value(self.lookahead, "MaxPaceScale"), 1.1)

    def test_decision_block_nitro_traffic_caps(self):
        for token in ("MaxBlockDisplacementMeters", "MinBlockGapMeters",
                      "MinOvertakeNitroGapMeters", "MaxNitroCornerSeverity01"):
            self.assertIn(token, self.decision)
        # Boxed-in traffic holds own lateral, never steers at traffic.
        self.assertIn("ClampLateral(usable, perception.OwnLateralMeters)",
                      self.decision)

    def test_decide_hot_path_has_no_capturing_local_functions(self):
        # Capturing local functions allocate a closure per Decide call
        # (per rival per FixedUpdate); helpers must be static.
        self.assertNotRegex(self.decision, r"(?<!static )float ClampLateral\(float lateral\)")
        self.assertNotRegex(self.decision, r"(?<!static )bool SideWorks\(float side\)")
        self.assertIn("private static bool SideWorks(", self.decision)
        self.assertIn("private static float ClampLateral(float usable", self.decision)
        # No LINQ / collection allocation in the four hot files.
        for source in (self.decision, self.corner, self.lookahead):
            self.assertNotIn("System.Linq", source)
            self.assertNotIn("new List<", source)


if __name__ == "__main__":
    unittest.main()
