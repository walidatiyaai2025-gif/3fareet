"""Q3-CAMERA-001 contract: chase rig (Gate Q3, NFS instructions section 4).

Static source audit only -- this never proves device behaviour or gate PASS.
Locks the rig end-state in the two files Q3 owns (ChaseCamera.cs,
ChaseCameraRigPolicy.cs):

  Chase Near/Far + hood/bumper views, cycle + persisted, no photo mode
  speed pull-back on chase views only (attached mounts never swim)
  FOV 62 -> 78 at top speed/nitro (policy ladder; config values are the
      integrator's edit -- this audit checks the asset stays monotonic and
      within the ladder, and that ChaseCamera reads FOV from config)
  exact critically-damped follow with target-velocity feedforward
  corner look-ahead from steering + lateral velocity
  drift lateral offset against slip, blended and clamped
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
CHASE = VEHICLE / "ChaseCamera.cs"
POLICY = VEHICLE / "ChaseCameraRigPolicy.cs"
CONFIG_ASSET = (
    REPO_ROOT / "unity_game/Assets/Afareet/Resources/Config/ChaseCameraConfig.asset"
)
EDITMODE_TESTS = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Q3CameraRigContractTests.cs"
)


def read(path: Path) -> str:
    if not path.is_file():
        raise AssertionError(
            f"Q3 audit: expected source file missing: {path.relative_to(REPO_ROOT)}"
        )
    return path.read_text(encoding="utf-8")


def const_float(source: str, name: str) -> float:
    match = re.search(rf"\b{name}\s*=\s*(-?[\d.]+)f?\s*;", source)
    if not match:
        raise AssertionError(f"Q3 audit: constant {name} not found")
    return float(match.group(1))


def tuning_default(source: str, field: str) -> float:
    match = re.search(rf"{field}:\s*(-?[\d.]+)f", source)
    if not match:
        raise AssertionError(f"Q3 audit: tuning default {field} not found")
    return float(match.group(1))


class Q3CameraRigContractTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.chase = read(CHASE)
        cls.policy = read(POLICY)

    def test_view_modes_near_far_hood_bumper_no_photo_mode(self):
        for mode in ("ChaseNear", "ChaseFar", "Hood", "Bumper"):
            self.assertIn(mode, self.policy)
            self.assertIn(mode, self.chase)
        self.assertIn("NextMode", self.policy)
        self.assertIn("CycleViewMode", self.chase)
        self.assertIn("KeyCode.C", self.chase)
        self.assertIn("PlayerPrefs", self.chase, "view mode must persist")
        for source in (self.chase, self.policy):
            self.assertNotIn("PhotoMode", source, "Q3 must not add photo mode")
            self.assertNotIn("FreeCamera", source)

    def test_mode_offsets(self):
        # Far derives from the config offset; hood/bumper are tuning mounts.
        self.assertIn("FarExtraDistanceMeters", self.policy)
        self.assertGreater(tuning_default(self.policy, "farExtraDistanceMeters"), 1.5)
        hood = re.search(
            r"hoodOffset:\s*new Vector3\(([^)]*)\)", self.policy)
        bumper = re.search(
            r"bumperOffset:\s*new Vector3\(([^)]*)\)", self.policy)
        self.assertIsNotNone(hood, "hood mount missing from tuning table")
        self.assertIsNotNone(bumper, "bumper mount missing from tuning table")
        hood_y, hood_z = [float(v.strip().rstrip("f"))
                          for v in hood.group(1).split(",")][1:]
        bumper_y, bumper_z = [float(v.strip().rstrip("f"))
                              for v in bumper.group(1).split(",")][1:]
        # Hero car: hood top ~0.82-0.88 m, nose z +2.14, roof 1.49 m.
        self.assertTrue(0.9 <= hood_y <= 1.3, hood_y)
        self.assertTrue(0.3 <= hood_z <= 1.6, hood_z)
        self.assertGreater(bumper_z, 2.14, "bumper mount must clear the nose")
        self.assertTrue(0.3 <= bumper_y <= 0.9, bumper_y)

    def test_speed_pull_back_chase_only(self):
        self.assertIn("ResolveOffset", self.chase)
        self.assertIn("config.highSpeedExtraDistance", self.chase)
        self.assertIn("config.highSpeedExtraHeight", self.chase)
        # Pull-back/drift offset are guarded to non-attached views.
        self.assertRegex(self.chase, r"if \(!attached\)")

    def test_fov_ladder_62_to_78_config_driven(self):
        self.assertEqual(const_float(self.policy, "NfsNormalFieldOfView"), 62.0)
        self.assertEqual(const_float(self.policy, "NfsTopSpeedFieldOfView"), 78.0)
        for field in ("config.normalFieldOfView", "config.highSpeedFieldOfView",
                      "config.nitroFieldOfView"):
            self.assertIn(field, self.chase,
                          "FOV ladder must stay config-driven for the integrator")
        self.assertIn("NitroActive", self.chase)

        asset = read(CONFIG_ASSET)
        values = {}
        for name in ("normalFieldOfView", "highSpeedFieldOfView",
                     "nitroFieldOfView", "speedReferenceKph"):
            match = re.search(rf"^\s*{name}:\s*(-?[\d.]+)", asset, re.M)
            self.assertIsNotNone(match, f"{name} missing from config asset")
            values[name] = float(match.group(1))
        self.assertEqual(values["normalFieldOfView"], 62.0)
        self.assertLessEqual(values["normalFieldOfView"],
                             values["highSpeedFieldOfView"])
        self.assertLessEqual(values["highSpeedFieldOfView"],
                             values["nitroFieldOfView"])
        self.assertLessEqual(values["nitroFieldOfView"], 78.0,
                             "nitro FOV must not exceed the NFS 78 ceiling")

    def test_critically_damped_follow_with_feedforward(self):
        self.assertIn("CriticallyDampedStep", self.policy)
        # Analytic zeta=1 step: decay + temp term, relative-velocity form.
        self.assertIn("Mathf.Exp(-omega * deltaTime)", self.policy)
        self.assertIn("relativeVelocity", self.policy)
        # Feedforward exactness: offset vs target at step start, otherwise
        # the spring still trails ~speed/omega behind a moving target.
        self.assertIn("target - targetVelocity * deltaTime", self.policy)
        # ChaseCamera feeds target velocity into position and look springs
        # and keeps rig state internally (no transform read-back feedback).
        self.assertGreaterEqual(self.chase.count("CriticallyDampedStep"), 3)
        self.assertIn("targetCar.Velocity", self.chase)
        self.assertIn("rigPosition", self.chase)
        self.assertNotIn("Vector3.Lerp(\n                transform.position",
                         self.chase)
        self.assertNotIn("Quaternion.Slerp", self.chase)

    def test_corner_look_ahead_steering_and_velocity(self):
        self.assertIn("ResolveLookAheadLateral", self.policy)
        self.assertIn("ResolveLookAheadMeters", self.policy)
        self.assertIn("CurrentSteerInput", self.chase)
        self.assertIn("LateralSlip", self.chase)
        self.assertGreater(tuning_default(self.policy, "steerLookAheadMeters"), 0)
        self.assertGreater(
            tuning_default(self.policy, "velocityLookAheadSeconds"), 0)
        self.assertGreater(
            tuning_default(self.policy, "speedLookAheadExtraMeters"), 0)

    def test_drift_lateral_offset(self):
        self.assertIn("ResolveDriftLateralOffset", self.policy)
        self.assertIn("IsDrifting", self.chase)
        self.assertIn("driftBlend", self.chase, "drift offset must blend, not pop")
        max_offset = tuning_default(self.policy, "driftLateralMaxMeters")
        self.assertTrue(0.5 <= max_offset <= 2.0, max_offset)

    def test_editmode_contract_tests_exist(self):
        tests = read(EDITMODE_TESTS)
        for name in ("ViewModesCycleNearFarHoodBumper",
                     "FieldOfViewLadderIs62To78AtTopSpeedAndNitro",
                     "CriticallyDampedFollowHasNoSteadyStateLagAtTopSpeed",
                     "CornerLookAheadUsesSteeringAndVelocity",
                     "DriftLateralOffsetShiftsAgainstSlipAndClamps"):
            self.assertIn(name, tests)


if __name__ == "__main__":
    unittest.main()
