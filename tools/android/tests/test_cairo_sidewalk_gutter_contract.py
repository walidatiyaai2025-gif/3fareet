"""U3D-ROAD-002 / U3D-WLD-002 contract: sidewalk/gutter vertical separation.

Cross-checks the CairoSidewalkGutterPolicy constants in C# against the tracked
authored road/curb OBJ bounds, so the procedural ribbon can never silently
drift into (or away from) the authored geometry it must sit against. Also
locks the ownership boundary: the pass is world-only and self-installing.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
PASS = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/World/CairoSidewalkGutterPass.cs"
SOURCE_ROOT = (
    REPO_ROOT
    / "docs/assets/02_tracks_environments/cairo_street_kit/source"
)
ROAD_OBJ = SOURCE_ROOT / "SM_Track_CairoRoad_A.obj"
CURB_OBJ = SOURCE_ROOT / "SM_Track_CairoCurb_A.obj"
# Q1: CairoAuthoredStreetKit places curbs at +/-(roadWidth/2 + .34) so the
# innermost curb geometry sits exactly on the 7 m drivable edge.
CURB_PLACEMENT_OFFSET = 7.34


def obj_bounds(path: Path):
    xs, ys = [], []
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.startswith("v "):
            fields = line.split()
            xs.append(float(fields[1]))
            ys.append(float(fields[2]))
    if not xs:
        raise AssertionError(f"OBJ has no vertices: {path}")
    return min(xs), max(xs), min(ys), max(ys)


def policy_constant(source: str, name: str) -> float:
    match = re.search(rf"const float {name} = (-?[\d.]+)f;", source)
    if not match:
        raise AssertionError(f"Policy constant not found: {name}")
    return float(match.group(1))


class CairoSidewalkGutterContractTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = PASS.read_text(encoding="utf-8")
        cls.road = obj_bounds(ROAD_OBJ)
        cls.curb = obj_bounds(CURB_OBJ)

    def test_policy_bounds_match_authored_obj_geometry(self):
        road_min_x, road_max_x, road_min_y, _ = self.road
        curb_min_x, curb_max_x, _, curb_max_y = self.curb
        self.assertAlmostEqual(
            policy_constant(self.source, "RoadHalfWidth"), road_max_x, places=3)
        self.assertAlmostEqual(
            policy_constant(self.source, "RoadEdgeHeight"), road_min_y, places=3)
        self.assertAlmostEqual(
            policy_constant(self.source, "CurbInnerOffset"),
            CURB_PLACEMENT_OFFSET + curb_min_x, places=2)
        self.assertAlmostEqual(
            policy_constant(self.source, "CurbOuterOffset"),
            CURB_PLACEMENT_OFFSET + curb_max_x, places=2)
        self.assertAlmostEqual(
            policy_constant(self.source, "CurbTopHeight"), curb_max_y, places=3)
        self.assertLess(road_min_x, 0)

    def test_vertical_separation_ordering(self):
        gutter = policy_constant(self.source, "GutterBottomHeight")
        road_edge = policy_constant(self.source, "RoadEdgeHeight")
        sidewalk = policy_constant(self.source, "SidewalkHeight")
        tactile = policy_constant(self.source, "TactileHeight")
        curb_top = policy_constant(self.source, "CurbTopHeight")
        self.assertLess(gutter, road_edge, "gutter must be recessed")
        self.assertLess(road_edge, sidewalk)
        self.assertLess(sidewalk, tactile)
        self.assertLess(tactile, curb_top, "curb silhouette must stay highest")

    def test_sidewalk_starts_outside_curb_and_props_stand_on_slab(self):
        self.assertGreaterEqual(
            policy_constant(self.source, "SidewalkInnerOffset"),
            policy_constant(self.source, "CurbOuterOffset"))
        tactile_outer = policy_constant(self.source, "TactileOuterOffset")
        bollard = policy_constant(self.source, "BollardOffset")
        planter = policy_constant(self.source, "PlanterOffset")
        outer = policy_constant(self.source, "SidewalkOuterOffset")
        self.assertLess(tactile_outer, bollard)
        self.assertLess(bollard, planter)
        self.assertLess(planter, outer)

    def test_q1_corridor_is_clear(self):
        # Q1-TRACK-001: flat shoulder to the 9.5 m guardrail face; every
        # standing prop fully behind it.
        self.assertAlmostEqual(
            policy_constant(self.source, "GuardrailInnerOffset"), 9.5, places=3)
        self.assertGreaterEqual(
            policy_constant(self.source, "BollardOffset"), 9.5)
        self.assertGreaterEqual(
            policy_constant(self.source, "PlanterOffset"), 9.5)
        self.assertGreaterEqual(
            policy_constant(self.source, "SidewalkInnerOffset"), 9.5)
        self.assertGreaterEqual(
            policy_constant(self.source, "CurbInnerOffset"), 7.0)

    def test_pass_is_world_only_and_self_installing(self):
        self.assertIn("RuntimeInitializeOnLoadMethod", self.source)
        self.assertIn("AFAREET_U3D_ROAD002_SIDEWALK_GUTTER_ACTIVE", self.source)
        self.assertIn("verified=false", self.source)
        for forbidden in ("Afareet.Vehicle", "Afareet.Race", "Afareet.UI",
                          "Camera.main", "ProjectSettings"):
            self.assertNotIn(forbidden, self.source)

    def test_ribbon_winding_is_side_aware(self):
        # Both street sides must face up; the mirrored side needs the
        # opposite triangle order, guarded by an explicit side check.
        self.assertIn("if (side > 0f)", self.source)
        self.assertIn("RecalculateNormals", self.source)


if __name__ == "__main__":
    unittest.main()
