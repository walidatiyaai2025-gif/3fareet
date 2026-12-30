using Afareet.CareerRuntime;
using NUnit.Framework;
using UnityEngine;

namespace Afareet.Tests.CareerRuntime
{
    public sealed class SaveGuardTests
    {
        private const string Key = "afareet.test.saveguard";

        [SetUp]
        public void SetUp() => SaveGuard.DeleteAll(Key);

        [TearDown]
        public void TearDown() => SaveGuard.DeleteAll(Key);

        [Test]
        public void Crc32MatchesKnownVector()
        {
            // Standard CRC-32 check value for "123456789".
            Assert.That(SaveGuard.Crc32Hex("123456789"),
                Is.EqualTo("cbf43926"));
            Assert.That(SaveGuard.Crc32Hex(string.Empty),
                Is.EqualTo("00000000"));
        }

        [Test]
        public void EnvelopeRoundTripsPayloadWithBarsAndArabic()
        {
            const string payload = "{\"name\":\"عفريت|الأسفلت\",\"v\":1}";
            var wrapped = SaveGuard.Wrap(payload);
            Assert.That(SaveGuard.IsEnvelope(wrapped), Is.True);
            Assert.That(SaveGuard.TryUnwrap(wrapped, out var back,
                out var version, out var future), Is.True);
            Assert.That(back, Is.EqualTo(payload));
            Assert.That(version, Is.EqualTo(SaveGuard.CurrentEnvelopeVersion));
            Assert.That(future, Is.False);
        }

        [Test]
        public void LegacyRawPayloadPassesThroughAsVersionZero()
        {
            Assert.That(SaveGuard.TryUnwrap("{\"version\":1}",
                out var payload, out var version, out _), Is.True);
            Assert.That(payload, Is.EqualTo("{\"version\":1}"));
            Assert.That(version, Is.EqualTo(0));
        }

        [Test]
        public void TamperedPayloadFailsChecksum()
        {
            var wrapped = SaveGuard.Wrap("coins=100");
            var tampered = wrapped.Replace("coins=100", "coins=999");
            Assert.That(SaveGuard.TryUnwrap(tampered, out _, out _,
                out var future), Is.False);
            Assert.That(future, Is.False);
        }

        [Test]
        public void FutureEnvelopeIsFlaggedNotCorrupt()
        {
            var wrapped = SaveGuard.Wrap("payload",
                SaveGuard.CurrentEnvelopeVersion + 1);
            Assert.That(SaveGuard.TryUnwrap(wrapped, out _, out _,
                out var future), Is.False);
            Assert.That(future, Is.True);
        }

        [Test]
        public void StoreRotatesPreviousValidPrimaryToBackup()
        {
            SaveGuard.Store(Key, "first");
            SaveGuard.Store(Key, "second");
            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.Payload, Is.EqualTo("second"));
            Assert.That(loaded.Source, Is.EqualTo(SaveSource.Primary));
            Assert.That(SaveGuard.TryUnwrap(
                PlayerPrefs.GetString(Key + SaveGuard.BackupSuffix),
                out var backup, out _, out _), Is.True);
            Assert.That(backup, Is.EqualTo("first"));
        }

        [Test]
        public void CorruptPrimaryRecoversFromBackupAndQuarantines()
        {
            SaveGuard.Store(Key, "good-progress");
            SaveGuard.Store(Key, "newer-progress");
            PlayerPrefs.SetString(Key,
                SaveGuard.Wrap("newer-progress").Replace(
                    "newer", "hacked"));
            PlayerPrefs.Save();

            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.Payload, Is.EqualTo("good-progress"));
            Assert.That(loaded.Source, Is.EqualTo(SaveSource.Backup));
            Assert.That(loaded.RecoveredFromCorruption, Is.True);
            Assert.That(PlayerPrefs.HasKey(Key + SaveGuard.QuarantineSuffix),
                Is.True);
        }

        [Test]
        public void CorruptPrimaryAndBackupReportsUnrecoverable()
        {
            PlayerPrefs.SetString(Key, "AFR1|v=1|crc=deadbeef|x");
            PlayerPrefs.SetString(Key + SaveGuard.BackupSuffix,
                "AFR1|v=1|crc=deadbeef|y");
            PlayerPrefs.Save();

            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.HasPayload, Is.False);
            Assert.That(loaded.RecoveredFromCorruption, Is.True);
        }

        [Test]
        public void FreshInstallIsNoneWithoutRecoveryFlag()
        {
            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.HasPayload, Is.False);
            Assert.That(loaded.Source, Is.EqualTo(SaveSource.None));
            Assert.That(loaded.RecoveredFromCorruption, Is.False);
        }

        [Test]
        public void FutureSaveIsPreservedByteForByte()
        {
            var future = SaveGuard.Wrap("{\"version\":99}",
                SaveGuard.CurrentEnvelopeVersion + 1);
            PlayerPrefs.SetString(Key, future);
            PlayerPrefs.Save();

            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.HasPayload, Is.False);
            Assert.That(loaded.RecoveredFromCorruption, Is.True);
            Assert.That(PlayerPrefs.GetString(Key), Is.EqualTo(future));
            Assert.That(
                PlayerPrefs.HasKey(Key + SaveGuard.QuarantineSuffix),
                Is.False);
        }

        [Test]
        public void CodecPreserveVerdictBlocksWithoutQuarantine()
        {
            SaveGuard.Store(Key, "{\"version\":99}");
            var loaded = SaveGuard.Load(Key,
                _ => SaveValidation.Preserve);
            Assert.That(loaded.HasPayload, Is.False);
            Assert.That(loaded.RecoveredFromCorruption, Is.True);
            Assert.That(
                PlayerPrefs.HasKey(Key + SaveGuard.QuarantineSuffix),
                Is.False);
        }

        [Test]
        public void CodecCorruptVerdictFallsBackToBackup()
        {
            SaveGuard.Store(Key, "older");
            SaveGuard.Store(Key, "broken");
            var loaded = SaveGuard.Load(Key, payload =>
                payload == "broken" ? SaveValidation.Corrupt
                                    : SaveValidation.Ok);
            Assert.That(loaded.Payload, Is.EqualTo("older"));
            Assert.That(loaded.Source, Is.EqualTo(SaveSource.Backup));
        }

        [Test]
        public void LegacyPrimaryMigratesOnNextStore()
        {
            PlayerPrefs.SetString(Key, "{\"version\":1,\"coins\":5}");
            PlayerPrefs.Save();
            var loaded = SaveGuard.Load(Key);
            Assert.That(loaded.Source, Is.EqualTo(SaveSource.LegacyPrimary));

            SaveGuard.Store(Key, loaded.Payload);
            Assert.That(SaveGuard.IsEnvelope(PlayerPrefs.GetString(Key)),
                Is.True);
        }
    }
}
