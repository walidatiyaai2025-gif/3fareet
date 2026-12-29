"""Q2-HANDLING-001 source contract: weight/suspension/grip gap fixes stay
in their policy files, data-driven, with EditMode coverage present."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
AFAREET = ROOT / "unity_game/Assets/Afareet"
WEIGHT = AFAREET / "Scripts/Vehicle/Handling/WeightTransferPolicy.cs"
MATH = AFAREET / "Scripts/Vehicle/Handling/HandlingMath.cs"
SUSPENSION = AFAREET / "Scripts/Vehicle/WheelSuspensionMath.cs"
GROUNDING = AFAREET / "Scripts/Vehicle/VehicleGroundingPresentationPolicy.cs"
TESTS = AFAREET / "Tests/EditMode/Vehicle/Handling/Q2WeightGripContractTests.cs"


def read(path):
    return path.read_text(encoding="utf-8")


class Q2WeightGripContractTests(unittest.TestCase):
    def test_corner_share_multiplicative_never_negative(self):
        source = read(WEIGHT)
        self.assertIn("return axle * side;", source)
        self.assertNotIn("0.25f + ((axle - 0.5f)", source)

    def test_nonfinite_acceleration_is_neutral_not_pinned(self):
        self.assertIn("HandlingMath.FiniteOr(longitudinalAcceleration, 0f)", read(WEIGHT))
        self.assertIn("FiniteOrZero(lateralAccelerationMetersPerSecondSquared)", read(GROUNDING))

    def test_grip_curve_combined_slip_and_spin_guard_are_data_driven(self):
        source = read(MATH)
        for symbol in ("TireGripCurveScale(", "CombinedSlipScale(",
                       "GrossOverInputSpinSeverity01(", "SoftClamp("):
            self.assertIn(symbol, source)
        # Shape/thresholds arrive as parameters, not baked constants.
        self.assertIn("float residualGripFraction", source)
        self.assertIn("float grossUtilization", source)
        self.assertIn("Math.Min(demand, slip)", source)

    def test_suspension_travel_rebound_bump_stop(self):
        source = read(SUSPENSION)
        for symbol in ("WheelSuspensionTravelSettings", "SuspensionForceNewtons(",
                       "StaticCompressionMeters(", "ReboundDamperScale",
                       "BumpStopStartFraction"):
            self.assertIn(symbol, source)
        self.assertIn("Mathf.Max(0f, total)", source)

    def test_body_smoothing_asymmetric(self):
        self.assertIn("SmoothAsymmetric(", read(GROUNDING))

    def test_editmode_contract_tests_exist_with_meta(self):
        source = read(TESTS)
        for name in ("CombinedBrakeAndCorner_CornersNeverNegative_MarginalsExact",
                     "TireGripCurve_PeaksThenFallsGraduallyToResidualFloor",
                     "SpinSeverity_ZeroUntilGrossOverInputOnBothSignals",
                     "SuspensionForce_CompressionReboundBumpStopAndFloor",
                     "BodySmoothing_ReboundSlowerThanCompression_NaNSafe"):
            self.assertIn(name, source)
        meta = read(Path(str(TESTS) + ".meta"))
        self.assertIn("guid:", meta)


if __name__ == "__main__":
    unittest.main()
