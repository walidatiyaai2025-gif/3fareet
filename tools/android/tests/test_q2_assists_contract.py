"""Q2-HANDLING-001 assists/config policy contract (NFS section 3).

Static contract: assists are toggleable + persisted, traction has
levels, auto-accelerate and sensitivity sliders have a policy +
persistence home, and tuning is data-driven from ArcadeCarConfig.
Runtime behaviour is covered by Q2AssistsContractTests.cs (EditMode).
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
POLICY = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/VehicleHandlingPolicy.cs"
CONFIG = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/ArcadeCarConfig.cs"
ACTIVATION = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/Handling/HandlingActivation.cs"
CS_TESTS = REPO_ROOT / "unity_game/Assets/Afareet/Tests/EditMode/Vehicle/Q2AssistsContractTests.cs"


class Q2AssistsContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.policy = POLICY.read_text(encoding="utf-8")
        cls.config = CONFIG.read_text(encoding="utf-8")
        cls.activation = ACTIVATION.read_text(encoding="utf-8")

    def test_all_assists_have_persisted_keys_and_setters(self):
        for key in (
            "afareet.assists.steering.v1",
            "afareet.assists.brake.v1",
            "afareet.assists.traction.v1",
            "afareet.assists.auto_accelerate.v1",
            "afareet.assists.steering_sensitivity.v1",
            "afareet.assists.pedal_sensitivity.v1",
        ):
            self.assertIn(key, self.activation)
        for setter in (
            "SetSteeringAssistEnabled",
            "SetBrakeAssistEnabled",
            "SetTractionControlLevel",
            "SetAutoAccelerateEnabled",
            "SetSteeringSensitivity",
            "SetPedalSensitivity",
            "SetAssistsSettings",
        ):
            self.assertIn(setter, self.activation)
        self.assertIn("PlayerPrefs.Save()", self.activation)

    def test_traction_levels_and_policy_entry_points_exist(self):
        for level in ("Off = 0", "Low = 1", "Medium = 2", "High = 3"):
            self.assertIn(level, self.policy)
        for method in (
            "NormalizeAssists",
            "TractionStrengthForLevel",
            "ConditionSteerInput",
            "EffectiveBrakeDeceleration",
            "ResolveThrottleInput",
            "ApplySensitivity",
        ):
            self.assertIn(method, self.policy)

    def test_auto_accelerate_defaults_off_and_brake_wins(self):
        self.assertIn("AutoAccelerateEnabled", self.policy)
        # Default settings: auto-accelerate is the opt-in `false`.
        default_block = re.search(
            r"DriverAssistsSettings Default => new\((.*?)\);", self.policy, re.S
        )
        self.assertIsNotNone(default_block)
        self.assertIn("false", default_block.group(1))
        self.assertIn("if (brakeHeld)", self.policy)

    def test_tuning_is_data_driven_from_config(self):
        for field in (
            "steeringAssistStrength",
            "steeringAssistFullSlipMetersPerSecond",
            "brakeAssistBoost",
            "brakeAssistFullSlipMetersPerSecond",
            "tractionStrengthLow",
            "tractionStrengthHigh",
            "autoAccelerateThrottle",
        ):
            self.assertIn(field, self.config)
        self.assertIn("DriverAssistsTuning AssistsTuning", self.config)
        self.assertIn("AssistsTuningValid", self.config)
        # Medium traction reuses the pre-existing asset field.
        self.assertIn("tractionStrength,\n            tractionStrengthHigh", self.config)

    def test_editmode_tests_cover_persistence_and_policy(self):
        tests = CS_TESTS.read_text(encoding="utf-8")
        for name in (
            "AssistsRoundTripThroughPlayerPrefs",
            "CorruptStoredValuesFallBackSafely",
            "TractionLevelsScaleDriveLimitAndOffIsPassThrough",
            "AutoAccelerateHoldsThrottleButBrakeAndReverseWin",
            "ConfigAssistsTuningIsDataDrivenAndValidated",
        ):
            self.assertIn(name, tests)
        meta = Path(str(CS_TESTS) + ".meta").read_text(encoding="utf-8")
        self.assertRegex(meta, r"guid: [0-9a-f]{32}")


if __name__ == "__main__":
    unittest.main()
