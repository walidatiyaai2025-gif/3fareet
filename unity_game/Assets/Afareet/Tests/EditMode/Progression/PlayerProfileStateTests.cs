using System;
using System.Collections.Generic;
using Afareet.Progression;
using NUnit.Framework;

namespace Afareet.Tests.Progression
{
    public sealed class PlayerProfileStateTests
    {
        private readonly PlayerProfileService service = new PlayerProfileService();

        [Test]
        public void EmptyProfile_OwnsAndEquipsStarterWithZeroBalances()
        {
            var profile = PlayerProfileState.Empty();

            Assert.That(profile.Coins, Is.EqualTo(0));
            Assert.That(profile.Spirit, Is.EqualTo(0));
            Assert.That(profile.OwnsVehicle(PlayerProfileState.DefaultStarterVehicleId), Is.True);
            Assert.That(profile.EquippedVehicleId,
                Is.EqualTo(PlayerProfileState.DefaultStarterVehicleId));
        }

        [Test]
        public void ClaimCareerNodeRewards_RequiresCompletedNode()
        {
            var definition = BossDefinition();
            var result = service.ClaimCareerNodeRewards(
                PlayerProfileState.Empty(), definition, CareerProgress.Empty());

            Assert.That(result.Status, Is.EqualTo(RewardClaimStatus.NodeNotCompleted));
            Assert.That(result.Profile.Coins, Is.EqualTo(0));
            Assert.That(result.Profile.OwnsVehicle("djinn_spirit"), Is.False);
        }

        [Test]
        public void ClaimCareerNodeRewards_GrantsCoinsSpiritAndBossVehicleOnce()
        {
            var definition = BossDefinition();
            var progress = CompletedProgress(definition.Node.Id);

            var first = service.ClaimCareerNodeRewards(
                PlayerProfileState.Empty(), definition, progress);
            Assert.That(first.Status, Is.EqualTo(RewardClaimStatus.Granted));
            Assert.That(first.CoinsGranted, Is.EqualTo(650));
            Assert.That(first.SpiritGranted, Is.EqualTo(9));
            Assert.That(first.VehicleUnlockedId, Is.EqualTo("djinn_spirit"));
            Assert.That(first.Profile.OwnsVehicle("djinn_spirit"), Is.True);

            var replay = service.ClaimCareerNodeRewards(first.Profile, definition, progress);
            Assert.That(replay.Status, Is.EqualTo(RewardClaimStatus.AlreadyClaimed));
            Assert.That(replay.Profile, Is.SameAs(first.Profile));
            Assert.That(replay.Profile.Coins, Is.EqualTo(650));
        }

        [Test]
        public void ClaimCareerNodeRewards_MultiplierAppliesToCoinsOnly()
        {
            var definition = BossDefinition();
            var progress = CompletedProgress(definition.Node.Id);

            var result = service.ClaimCareerNodeRewards(
                PlayerProfileState.Empty(), definition, progress, rewardMultiplier: 2d);

            Assert.That(result.CoinsGranted, Is.EqualTo(1300));
            Assert.That(result.SpiritGranted, Is.EqualTo(9));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.ClaimCareerNodeRewards(
                    PlayerProfileState.Empty(), definition, progress, rewardMultiplier: 5.01d));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.ClaimCareerNodeRewards(
                    PlayerProfileState.Empty(), definition, progress, rewardMultiplier: double.NaN));
        }

        [Test]
        public void GrantRaceReward_IsIdempotentPerSettlementAndCapsBalances()
        {
            var rich = new PlayerProfileState(
                PlayerProfileState.CurrentVersion,
                PlayerProfileState.MaxCoins - 10,
                PlayerProfileState.MaxSpirit,
                new[] { PlayerProfileState.DefaultStarterVehicleId },
                PlayerProfileState.DefaultStarterVehicleId,
                Array.Empty<string>());

            var first = service.GrantRaceReward(rich, "race:settle-0001", 500, 25);
            Assert.That(first.Status, Is.EqualTo(RewardClaimStatus.Granted));
            Assert.That(first.CoinsGranted, Is.EqualTo(10));
            Assert.That(first.SpiritGranted, Is.EqualTo(0));
            Assert.That(first.WasCapped, Is.True);
            Assert.That(first.Profile.Coins, Is.EqualTo(PlayerProfileState.MaxCoins));

            var duplicate = service.GrantRaceReward(first.Profile, "race:settle-0001", 500, 25);
            Assert.That(duplicate.Status, Is.EqualTo(RewardClaimStatus.AlreadyClaimed));
            Assert.That(duplicate.Profile, Is.SameAs(first.Profile));
            Assert.Throws<ArgumentException>(() =>
                service.GrantRaceReward(rich, "bad claim id!", 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.GrantRaceReward(rich, "race:settle-0002", -1, 0));
        }

        [Test]
        public void EquipVehicle_OnlyOwnedVehiclesCanBeEquipped()
        {
            var profile = PlayerProfileState.Empty();

            var notOwned = service.EquipVehicle(profile, "djinn_spirit");
            Assert.That(notOwned.Status, Is.EqualTo(GarageEquipStatus.NotOwned));
            Assert.That(notOwned.Profile, Is.SameAs(profile));

            var definition = BossDefinition();
            var claimed = service.ClaimCareerNodeRewards(
                profile, definition, CompletedProgress(definition.Node.Id));
            var equipped = service.EquipVehicle(claimed.Profile, "djinn_spirit");
            Assert.That(equipped.Status, Is.EqualTo(GarageEquipStatus.Equipped));
            Assert.That(equipped.Profile.EquippedVehicleId, Is.EqualTo("djinn_spirit"));

            var again = service.EquipVehicle(equipped.Profile, "djinn_spirit");
            Assert.That(again.Status, Is.EqualTo(GarageEquipStatus.AlreadyEquipped));
        }

        [Test]
        public void SpendCoins_NeverGoesNegative()
        {
            var profile = service.GrantRaceReward(
                PlayerProfileState.Empty(), "race:settle-0003", 300, 0).Profile;

            var spent = service.SpendCoins(profile, 120);
            Assert.That(spent.Status, Is.EqualTo(WalletSpendStatus.Spent));
            Assert.That(spent.Profile.Coins, Is.EqualTo(180));

            var tooMuch = service.SpendCoins(spent.Profile, 181);
            Assert.That(tooMuch.Status, Is.EqualTo(WalletSpendStatus.InsufficientFunds));
            Assert.That(tooMuch.Profile, Is.SameAs(spent.Profile));
        }

        [Test]
        public void ResolveEquippedVehicleId_FallsBackDeterministically()
        {
            var definition = BossDefinition();
            var claimed = service.ClaimCareerNodeRewards(
                PlayerProfileState.Empty(), definition, CompletedProgress(definition.Node.Id));
            var equipped = service.EquipVehicle(claimed.Profile, "djinn_spirit").Profile;

            Assert.That(
                service.ResolveEquippedVehicleId(equipped, new[] { "djinn_spirit", "hero_starter" }),
                Is.EqualTo("djinn_spirit"));
            Assert.That(
                service.ResolveEquippedVehicleId(equipped, new[] { "hero_starter" }),
                Is.EqualTo("hero_starter"));
            Assert.That(
                service.ResolveEquippedVehicleId(equipped, new[] { "unknown_car" }),
                Is.Null);
        }

        [Test]
        public void SaveCodec_RoundTripsProfileDeterministically()
        {
            var codec = new PlayerProfileSaveCodec();
            var definition = BossDefinition();
            var claimed = service.ClaimCareerNodeRewards(
                PlayerProfileState.Empty(), definition, CompletedProgress(definition.Node.Id));
            var equipped = service.EquipVehicle(claimed.Profile, "djinn_spirit").Profile;

            var encoded = codec.Encode(equipped);
            var decoded = codec.Decode(encoded);

            Assert.That(decoded.Coins, Is.EqualTo(equipped.Coins));
            Assert.That(decoded.Spirit, Is.EqualTo(equipped.Spirit));
            Assert.That(decoded.OwnedVehicleIds, Is.EqualTo(equipped.OwnedVehicleIds));
            Assert.That(decoded.EquippedVehicleId, Is.EqualTo("djinn_spirit"));
            Assert.That(decoded.ClaimedRewardIds, Is.EqualTo(equipped.ClaimedRewardIds));
            Assert.That(codec.Encode(decoded), Is.EqualTo(encoded));
        }

        [Test]
        public void SaveCodec_AbsentOrLegacySaveMigratesToStarterProfile()
        {
            var codec = new PlayerProfileSaveCodec();

            Assert.That(codec.Decode(null).EquippedVehicleId,
                Is.EqualTo(PlayerProfileState.DefaultStarterVehicleId));
            Assert.That(codec.Decode("").Coins, Is.EqualTo(0));

            var legacy = codec.Decode("{\"coins\":250}");
            Assert.That(legacy.Coins, Is.EqualTo(250));
            Assert.That(legacy.OwnsVehicle(PlayerProfileState.DefaultStarterVehicleId), Is.True);
        }

        [Test]
        public void SaveCodec_SanitizesTamperedValuesAndRejectsNewerVersion()
        {
            var codec = new PlayerProfileSaveCodec();
            var decoded = codec.Decode(
                "{\"version\":1,\"coins\":999999999,\"spirit\":-5," +
                "\"ownedVehicleIds\":[\"hero_starter\",\"BAD ID!\",\"hero_starter\"]," +
                "\"equippedVehicleId\":\"djinn_spirit\"," +
                "\"claimedRewardIds\":[\"career:c01_boss:first-clear\",\"no good\"]}");

            Assert.That(decoded.Coins, Is.EqualTo(PlayerProfileState.MaxCoins));
            Assert.That(decoded.Spirit, Is.EqualTo(0));
            Assert.That(decoded.OwnedVehicleIds, Is.EqualTo(new[] { "hero_starter" }));
            Assert.That(decoded.EquippedVehicleId, Is.EqualTo("hero_starter"));
            Assert.That(decoded.ClaimedRewardIds,
                Is.EqualTo(new[] { "career:c01_boss:first-clear" }));

            Assert.Throws<FormatException>(() => codec.Decode("{\"version\":99}"));
            Assert.Throws<FormatException>(() => codec.Decode("not json"));
        }

        [Test]
        public void Constructor_RejectsInvalidState()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerProfileState(
                99, 0, 0, new[] { "hero_starter" }, "hero_starter", Array.Empty<string>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerProfileState(
                PlayerProfileState.CurrentVersion, -1, 0,
                new[] { "hero_starter" }, "hero_starter", Array.Empty<string>()));
            Assert.Throws<ArgumentException>(() => new PlayerProfileState(
                PlayerProfileState.CurrentVersion, 0, 0,
                new[] { "hero_starter" }, "djinn_spirit", Array.Empty<string>()));
            Assert.Throws<ArgumentException>(() => new PlayerProfileState(
                PlayerProfileState.CurrentVersion, 0, 0,
                Array.Empty<string>(), "hero_starter", Array.Empty<string>()));
        }

        private static CareerNodeDefinition BossDefinition()
        {
            var definitions = ChapterOneCareerEventContent.CreateDefinitions();
            for (var index = 0; index < definitions.Count; index++)
            {
                if (definitions[index].Node.Mode == CareerRaceMode.Boss)
                    return definitions[index];
            }
            throw new InvalidOperationException("Chapter one boss definition missing.");
        }

        private static CareerProgress CompletedProgress(string nodeId)
        {
            return new CareerProgressionService().CompleteNode(
                CareerProgress.Empty(), nodeId, 3);
        }
    }
}
