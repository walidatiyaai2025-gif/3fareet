"""Q2-HANDLING-001 drift/handbrake/airborne contract.

Static + numeric checks only: these never prove handling feel or a Q2
gate PASS (owner-judged real-device video does). They pin the policy
surface the C# EditMode tests exercise so initiation/chain/compression
hooks cannot silently disappear.
"""

import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
HANDLING = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/Handling"
DRIFT = (HANDLING / "DriftModelPolicy.cs").read_text(encoding="utf-8")
HANDBRAKE = (HANDLING / "HandbrakePolicy.cs").read_text(encoding="utf-8")
AIRBORNE = (HANDLING / "AirbornePolicy.cs").read_text(encoding="utf-8")
TESTS = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Vehicle/Handling/Q2DriftContractTests.cs"
).read_text(encoding="utf-8")


def const(source: str, name: str) -> float:
    match = re.search(rf"const float {name} = ([0-9.]+)f;", source)
    assert match, name
    return float(match.group(1))


class Q2DriftContractTests(unittest.TestCase):
    def test_dedicated_initiation_paths_exist(self):
        for token in (
            "DriftInitiation.Handbrake",
            "DriftInitiation.BrakeTap",
            "DriftInitiation.SharpSteer",
            "SharpSteerFlickRatePerSecond",
            "BrakeTapThreshold",
            "float brakeInput",
            "EntryGraceSeconds",
        ):
            self.assertIn(token, DRIFT)
        # Flick initiation must be reachable under the 0.60 touch cap.
        self.assertLess(const(DRIFT, "SharpSteerInitiationSteer"), 0.60)
        self.assertLess(
            const(DRIFT, "HandbrakeInitiationSteer"),
            const(DRIFT, "SharpSteerInitiationSteer"),
        )

    def test_score_chain_and_sweet_spot(self):
        for token in (
            "ChainWindowSeconds",
            "BankedScoreThisStep",
            "ChainMultiplierFor",
            "SweetSpotScrubScale",
        ):
            self.assertIn(token, DRIFT)
        self.assertLess(
            const(DRIFT, "SweetSpotScrubScale"), const(DRIFT, "OffTargetScrubScale")
        )
        # Chain multiplier is capped.
        self.assertGreater(const(DRIFT, "MaxChainMultiplier"), 1.0)
        self.assertLessEqual(const(DRIFT, "MaxChainMultiplier"), 3.0)

    def test_handbrake_envelope(self):
        for token in (
            "DriftInitiationStrength",
            "IsParkingHold",
            "KickFullSpeedMetersPerSecond",
            "KickSteerExpo",
        ):
            self.assertIn(token, HANDBRAKE)
        self.assertGreater(
            const(HANDBRAKE, "KickFullSpeedMetersPerSecond"),
            const(HANDBRAKE, "ParkingHoldSpeedMetersPerSecond"),
        )

    def test_airborne_compression_and_grace_hop(self):
        for token in (
            "LandingCompressionFor",
            "SuspensionCompression",
            "SmoothLandingGripFloor",
            "Kerb hop: fully settled immediately",
        ):
            self.assertIn(token, AIRBORNE)
        self.assertGreater(
            const(AIRBORNE, "SmoothLandingGripFloor"),
            const(AIRBORNE, "HardLandingGripFloor"),
        )
        self.assertGreater(
            const(AIRBORNE, "HardLandingGripFloor"),
            const(AIRBORNE, "CrashLandingGripFloor"),
        )
        self.assertGreater(
            const(AIRBORNE, "CrashLandingSettleSeconds"),
            const(AIRBORNE, "LandingSettleSeconds"),
        )

    def test_editmode_contract_tests_cover_paths(self):
        for token in (
            "HandbrakePull_InitiatesFromGripWithoutPreSlip",
            "BrakeTap_Initiates_HeldBrakeDoesNot",
            "SharpSteerFlick_Initiates_GradualCorneringStaysGrip",
            "ScoreChain_BanksThenMultipliesNextDrift",
            "SweetSpotScrub_TargetAngleOnThrottleBleedsLeast",
            "Landing_CompressionScalesAndDecays_GripFloorOnTouchdown",
            "GraceHop_KeepsFullGrip",
        ):
            self.assertIn(token, TESTS)


if __name__ == "__main__":
    unittest.main()
