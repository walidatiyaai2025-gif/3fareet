import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
UI = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/UI"


def read(name):
    return (UI / name).read_text(encoding="utf-8")


class RaceHudLayoutContractTests(unittest.TestCase):
    def test_single_telemetry_owner(self):
        # ProductionRaceHud owns pos/time/speed/spirit; PrototypeHud must not
        # draw a second copy over the touch row.
        prototype = read("PrototypeHud.cs")
        self.assertNotIn("SPIRIT NITRO", prototype)
        self.assertNotIn("race.Position", prototype)
        self.assertIn("DrawTouchControls();", prototype)

    def test_pause_and_bottom_panels_use_layout_policy(self):
        flow = read("ProductionRaceFlowOverlay.cs")
        hud = read("ProductionRaceHud.cs")
        self.assertIn("RaceHudLayoutPolicy.PauseButtonTopOffset", flow)
        self.assertIn("RaceHudLayoutPolicy.BottomPanelBottom", hud)
        self.assertIn("RaceHudLayoutPolicy.TelemetryVisible(race.Phase, race.IsPaused)", hud)

    def test_safe_area_and_localization_hardening(self):
        for name in ("ProductionRaceHud.cs", "ProductionRaceFlowOverlay.cs"):
            source = read(name)
            self.assertIn("RaceHudLayoutPolicy.SafeAreaAnchors", source)
            self.assertIn("resizeTextForBestFit = true", source)
        hud = read("ProductionRaceHud.cs")
        self.assertIn('RuntimeLocalization.Text("position")', hud)
        self.assertIn('RuntimeLocalization.Text("spirit")', hud)
        self.assertIn("spiritFill.fillOrigin = RuntimeLocalization.IsRtl ? 1 : 0;", hud)
        # Duplicate-boot guard, matching the flow overlay.
        self.assertIn("FindFirstObjectByType<ProductionRaceHud>() != null", hud)

    def test_both_steer_buttons_cancel(self):
        prototype = read("PrototypeHud.cs")
        self.assertIn("RaceHudLayoutPolicy.ResolveSteerDirection(leftTouchHeld, rightTouchHeld)", prototype)
        self.assertIn("leftTouchHeld = true", prototype)
        self.assertIn("rightTouchHeld = true", prototype)


if __name__ == "__main__":
    unittest.main()
