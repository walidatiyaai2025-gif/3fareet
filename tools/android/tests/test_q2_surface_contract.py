"""Q2 surfaces source contract (NFS section 3): asphalt/wet/shoulder/
dirt/sand grip + sound/vibration/spray hooks, Q1 shoulder not sand-bogged,
hot-path allocation-free, NaN-safe. Static audit only; Q2 acceptance is
owner-judged real-device video, never this test."""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
AFAREET = ROOT / "unity_game/Assets/Afareet"
POLICY = AFAREET / "Scripts/Vehicle/Handling/SurfaceGripPolicy.cs"
SENSOR = AFAREET / "Scripts/Vehicle/ArcadeGroundSurfaceSensor.cs"
MARKER = AFAREET / "Scripts/Vehicle/ArcadeSurfaceMarker.cs"
TESTS = AFAREET / "Tests/EditMode/Vehicle/Handling/Q2SurfaceContractTests.cs"


def read(path):
    return path.read_text(encoding="utf-8")


def response(source, surface):
    m = re.search(
        r"case HandlingSurface\.%s:.*?new SurfaceResponse\(([^)]*)\)" % surface,
        source, re.S)
    assert m, surface
    return [float(v.rstrip("f")) for v in m.group(1).split(",")]


class Q2SurfaceContractTests(unittest.TestCase):
    def test_shoulder_and_dirt_appended_not_renumbered(self):
        s = read(POLICY)
        for decl in ("Asphalt = 0", "WetAsphalt = 1", "Sand = 2", "Gravel = 3",
                     "BoostPad = 4", "Slippery = 5", "Shoulder = 6", "Dirt = 7"):
            self.assertIn(decl, s)

    def test_grip_and_drag_ordering(self):
        s = read(POLICY)
        grip = {n: response(s, n)[0] for n in
                ("Asphalt", "Shoulder", "Gravel", "WetAsphalt", "Dirt", "Sand", "Slippery")}
        order = ["Asphalt", "Shoulder", "Gravel", "WetAsphalt", "Dirt", "Sand", "Slippery"]
        self.assertEqual([grip[n] for n in order],
                         sorted((grip[n] for n in order), reverse=True))
        drag = {n: response(s, n)[5] for n in ("Asphalt", "Shoulder", "Gravel", "Dirt", "Sand")}
        # Q1 shoulder: penalised vs asphalt, nowhere near sand bog.
        self.assertGreater(drag["Shoulder"], drag["Asphalt"])
        self.assertLess(drag["Shoulder"], drag["Sand"] * 0.5)
        self.assertLess(drag["Gravel"], drag["Dirt"])
        self.assertLess(drag["Dirt"], drag["Sand"])

    def test_distinct_presentation_hooks(self):
        s = read(POLICY)
        keys = re.findall(r'"(driving/surface_[a-z]+)"', s)
        self.assertEqual(len(keys), len(set(keys)), keys)
        self.assertGreaterEqual(len(keys), 8)
        for token in ("SurfacePresentation", "PresentationFor", "PresentationAtSpeed",
                      "SurfaceSprayKind.Water", "SurfaceSprayKind.Dust",
                      "SurfaceSprayKind.Sand", "VibrationIntensity01"):
            self.assertIn(token, s)

    def test_name_classification_specific_before_substring(self):
        s = read(SENSOR)
        body = s[s.index('Contains(objectName, "boost")'):]
        # offroad/shoulder/wet checks precede the bare "road" asphalt check
        road = body.index('"road"')
        for token in ('"offroad"', '"shoulder"', '"wet"', '"dirt"', '"gravel"'):
            self.assertLess(body.index(token), road, token)
        self.assertIn("CurrentHandlingSurface", s)

    def test_marker_override_syncs_legacy_and_validates(self):
        s = read(MARKER)
        for token in ("ConfigureHandling", "ToArcadeSurface", "IsKnownSurface",
                      "Revision", "OnValidate"):
            self.assertIn(token, s)

    def test_hot_path_no_alloc_classification_cached(self):
        s = read(SENSOR)
        self.assertIn("Physics.RaycastNonAlloc", s)
        probe = re.sub(r"//.*", "", s[s.index("public void ProbeNow"):s.index("private void ClassifyInto")])
        self.assertNotIn("GetComponentInParent", probe)
        self.assertNotIn("new ", probe.replace("new RaycastHit", ""))
        self.assertIn("classifiedMarker.Revision", probe)
        policy = read(POLICY)
        self.assertNotIn("Enum.IsDefined(", re.sub(r"//.*", "", policy))

    def test_nan_hardening(self):
        s = read(POLICY)
        self.assertIn("FiniteOr(speedMetersPerSecond, 0f)", s)
        self.assertIn("float.IsNaN(deltaTime)", s)
        self.assertIn("FiniteOr(from.GripMultiplier, 1f)", s)
        sensor = read(SENSOR)
        self.assertIn("!IsFinite(originOffset)", sensor)
        self.assertIn("!IsFinite(distance)", sensor)

    def test_editmode_coverage_present(self):
        s = read(TESTS)
        for token in ("Shoulder_PunishesWithoutSandBog", "DistinctSoundVibrationSpray",
                      "NameClassification_SpecificBeatsSubstring",
                      "NonFiniteInputs_NeverPoison"):
            self.assertIn(token, s)


if __name__ == "__main__":
    unittest.main()
