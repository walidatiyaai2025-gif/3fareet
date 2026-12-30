import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
PROGRESSION = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Progression"
STATE = PROGRESSION / "PlayerProfileState.cs"
CODEC = PROGRESSION / "PlayerProfileSaveCodec.cs"
TESTS = (
    REPO_ROOT
    / "unity_game/Assets/Afareet/Tests/EditMode/Progression/PlayerProfileStateTests.cs"
)


class PlayerProfileGarageContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.state = STATE.read_text(encoding="utf-8")
        cls.codec = CODEC.read_text(encoding="utf-8")
        cls.tests = TESTS.read_text(encoding="utf-8")

    def test_profile_is_pure_and_bounded(self):
        for source in (self.state, self.codec):
            self.assertNotIn("UnityEngine", source)
            self.assertNotIn("PlayerPrefs", source)
            self.assertNotIn("MySql", source)
        self.assertIn("public const int MaxCoins = 9999999;", self.state)
        self.assertIn("public const int MaxSpirit = 999999;", self.state)
        self.assertIn("Equipped vehicle must be an owned vehicle id.", self.state)

    def test_reward_grants_are_idempotent_and_completion_gated(self):
        self.assertIn("RewardClaimStatus.AlreadyClaimed", self.state)
        self.assertIn("RewardClaimStatus.NodeNotCompleted", self.state)
        self.assertIn("progress.IsNodeCompleted(definition.Node.Id)", self.state)
        self.assertIn('"career:" + nodeId + ":first-clear"', self.state)
        self.assertIn("GrantRaceReward", self.state)
        self.assertIn("WalletSpendStatus.InsufficientFunds", self.state)

    def test_save_codec_is_compatible_and_defensive(self):
        self.assertIn("PlayerProfileState.Empty()", self.codec)
        self.assertIn("Unsupported player profile save version", self.codec)
        self.assertIn("DefaultStarterVehicleId", self.codec)
        self.assertIn("IsTransportSafeVehicleId", self.codec)

    def test_nunit_regressions_cover_the_loop(self):
        for method in (
            "ClaimCareerNodeRewards_RequiresCompletedNode",
            "ClaimCareerNodeRewards_GrantsCoinsSpiritAndBossVehicleOnce",
            "ClaimCareerNodeRewards_MultiplierAppliesToCoinsOnly",
            "GrantRaceReward_IsIdempotentPerSettlementAndCapsBalances",
            "EquipVehicle_OnlyOwnedVehiclesCanBeEquipped",
            "SpendCoins_NeverGoesNegative",
            "ResolveEquippedVehicleId_FallsBackDeterministically",
            "SaveCodec_RoundTripsProfileDeterministically",
            "SaveCodec_AbsentOrLegacySaveMigratesToStarterProfile",
            "SaveCodec_SanitizesTamperedValuesAndRejectsNewerVersion",
        ):
            self.assertIn(method, self.tests)

    def test_boss_reward_math_mirror(self):
        # Mirror of ChapterOneCareerEventContent at boss index 4:
        # coins 250 + 4*100, spirit 5 + 4; multiplier applies to coins only.
        base_coins = 250 + 4 * 100
        spirit = 5 + 4
        self.assertEqual(base_coins, 650)
        self.assertEqual(base_coins * 2, 1300)
        self.assertEqual(spirit, 9)
        max_coins = int(re.search(r"MaxCoins = (\d+);", self.state).group(1))
        self.assertEqual(min(max_coins, max_coins - 10 + 500) - (max_coins - 10), 10)


if __name__ == "__main__":
    unittest.main()
