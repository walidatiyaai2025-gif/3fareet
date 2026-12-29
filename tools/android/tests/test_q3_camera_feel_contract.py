"""Q3-CAMERA-001 static contract: camera feel/obstruction/accessibility.

Mirrors the composed-FOV stack and pins the source-level guarantees the
EditMode Q3CameraFeelContractTests assert in Unity. Static evidence only;
Q3 PASS still needs owner-judged real-device video.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
VEHICLE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
CONFIG_ASSET = (
    REPO_ROOT / "unity_game/Assets/Afareet/Resources/Config/ChaseCameraConfig.asset"
)


def read(name):
    return (VEHICLE / name).read_text(encoding="utf-8")


def clamp_composed(fov):
    return min(fov, 78.0)


class Q3CameraFeelContractTests(unittest.TestCase):
    def test_worst_case_fov_stack_caps_at_78(self):
        # Nitro baseline + presentation + impact + nitro punch.
        composed = 74.0
        for kick in (3.0, 3.2, 3.5):
            composed = clamp_composed(composed + kick)
        self.assertEqual(composed, 78.0)
        self.assertEqual(clamp_composed(50.0), 50.0)  # never raises

    def test_all_offset_passes_share_the_ceiling(self):
        for name in (
            "CameraFeelPass.cs",
            "CameraPresentationPulse.cs",
            "CameraImpactAccessibilityPass.cs",
        ):
            src = read(name)
            self.assertIn("ChaseCameraConfig.ClampComposedFieldOfView", src, name)
            # The old independent 82/84/86 clamps and 55 floor are gone.
            self.assertNotRegex(src, r"Clamp\([^)]*,\s*(82|84|86)f\)", name)
            self.assertNotIn("55f, 8", src, name)
        config = read("ChaseCameraConfig.cs")
        self.assertIn("MaxComposedFieldOfView = 78f", config)

    def test_config_asset_inside_ceiling_and_gantry_clearance(self):
        asset = CONFIG_ASSET.read_text(encoding="utf-8")
        values = {
            k: float(v)
            for k, v in re.findall(r"^  (\w+): ([\d.]+)$", asset, re.M)
        }
        self.assertLessEqual(values["nitroFieldOfView"], 78.0)
        offset_y = float(re.search(r"offset: \{x: [\d.]+, y: ([\d.]+),", asset).group(1))
        rig_height = offset_y + values["highSpeedExtraHeight"]
        # Cap 4.2 + probe 0.28 + shake 0.08 stays under the 5.0 m soffit.
        self.assertLessEqual(rig_height, 4.2)
        self.assertLess(4.2 + 0.28 + 0.08, 5.0)

    def test_config_validation_rejects_ceiling_gantry_and_nonfinite(self):
        config = read("ChaseCameraConfig.cs")
        for marker in (
            "nitroFieldOfView > MaxComposedFieldOfView",
            "offset.y + highSpeedExtraHeight > MaxRigHeightMeters",
            "IsFinite",
            "LowestGantrySoffitMeters = 5f",
        ):
            self.assertIn(marker, config)

    def test_reduced_motion_gates_every_feel_effect(self):
        feel = read("CameraFeelPass.cs")
        # Flash/trauma gated at the impact source, landing suppressed,
        # punch/trauma cleared rather than decayed.
        self.assertIn("if (ReducedMotion) return;", feel)
        self.assertIn("trauma = reducedMotion ? 0f", feel)
        self.assertIn("UpdateLanding(dt, reducedMotion)", feel)
        pulse = read("CameraPresentationPulse.cs")
        self.assertIn("CameraImpactAccessibilityPass.ReducedMotion", pulse)
        self.assertIn("presentationOffset = 0f;", pulse)
        impact = read("CameraImpactAccessibilityPass.cs")
        self.assertIn("ImpactKick(speed, ReducedMotion)", impact)

    def test_obstruction_ignores_vehicles_and_uses_wide_buffer(self):
        obstruction = read("CameraObstructionPass.cs")
        self.assertIn("GetComponentInParent<ArcadeCarController>()", obstruction)
        self.assertIn("new RaycastHit[32]", obstruction)
        self.assertIn("SurfacePadding = .24f", obstruction)
        self.assertIn("QueryTriggerInteraction.Ignore", obstruction)
        self.assertIn("DefaultExecutionOrder(1000)", obstruction)

    def test_shake_caps_and_nitro_hooks(self):
        feel = read("CameraFeelPass.cs")
        self.assertIn("MaxShakeLateralMeters = 0.11f", feel)
        self.assertIn("MaxShakeRollDegrees = 1f", feel)
        self.assertIn("BurstSpeedLines(0.55f)", feel)  # nitro rising edge
        self.assertIn("DefaultExecutionOrder(960)", feel)

    def test_execution_order_chain(self):
        self.assertIn("DefaultExecutionOrder(940)", read("CameraPresentationPulse.cs"))
        self.assertIn(
            "DefaultExecutionOrder(950)", read("CameraImpactAccessibilityPass.cs")
        )


if __name__ == "__main__":
    unittest.main()
