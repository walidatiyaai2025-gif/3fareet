using System;
using System.Text;
using UnityEngine;

namespace Afareet.CareerRuntime
{
    /// <summary>Where a protected save payload was recovered from.</summary>
    public enum SaveSource
    {
        /// <summary>No usable payload (fresh install, or everything corrupt).</summary>
        None,
        /// <summary>Primary slot, checksum-valid envelope.</summary>
        Primary,
        /// <summary>Primary slot, pre-envelope legacy payload (migration).</summary>
        LegacyPrimary,
        /// <summary>Backup slot; the primary was missing/corrupt.</summary>
        Backup
    }

    /// <summary>Caller codec verdict for a checksum-valid payload.</summary>
    public enum SaveValidation
    {
        Ok,
        /// <summary>Codec rejects it as damaged: quarantine + backup.</summary>
        Corrupt,
        /// <summary>Codec rejects it as a newer build's save: preserve
        /// byte-for-byte, block writes, never quarantine.</summary>
        Preserve
    }

    public readonly struct SaveLoadResult
    {
        public string Payload { get; }
        public SaveSource Source { get; }
        /// <summary>Envelope version of the payload (0 = legacy raw).</summary>
        public int EnvelopeVersion { get; }
        /// <summary>True when a corrupt primary was quarantined and the
        /// backup (or nothing) had to stand in.</summary>
        public bool RecoveredFromCorruption { get; }

        public SaveLoadResult(string payload, SaveSource source,
            int envelopeVersion, bool recoveredFromCorruption)
        {
            Payload = payload;
            Source = source;
            EnvelopeVersion = envelopeVersion;
            RecoveredFromCorruption = recoveredFromCorruption;
        }

        public bool HasPayload => Payload != null;
    }

    /// <summary>
    /// Versioned, checksummed, backed-up wrapper around every PlayerPrefs
    /// save payload (profile / career / stages / modes).
    ///
    /// Envelope format (single line, payload verbatim after the header):
    ///   AFR1|v=&lt;envelopeVersion&gt;|crc=&lt;8 hex CRC-32 of payload UTF-8&gt;|&lt;payload&gt;
    ///
    /// Rules:
    /// - Legacy payloads (written before the envelope existed) are read
    ///   as-is and upgraded to the envelope on the next write. The codec
    ///   payload itself keeps its own version field; the envelope version
    ///   versions only this wrapper.
    /// - Before a primary is overwritten, the previous checksum-valid
    ///   primary is rotated into "&lt;key&gt;.bak". A corrupt primary is
    ///   never rotated over a good backup.
    /// - A primary whose checksum fails is quarantined verbatim to
    ///   "&lt;key&gt;.corrupt" (one slot, latest wins, for support/QA) and
    ///   the backup is used instead. If the backup is also unusable the
    ///   caller gets <see cref="SaveSource.None"/> with
    ///   RecoveredFromCorruption set, so it can block writes instead of
    ///   silently starting over on top of a damaged save.
    /// - An envelope from a NEWER build (v &gt; CurrentEnvelopeVersion) is
    ///   treated as unreadable-but-preserved: load reports None +
    ///   corruption-recovery so callers block writes, and nothing is
    ///   quarantined or overwritten.
    /// Pure envelope/CRC logic is static and EditMode-tested; the
    /// PlayerPrefs slots are the only Unity dependency.
    /// </summary>
    public static class SaveGuard
    {
        public const int CurrentEnvelopeVersion = 1;
        public const string EnvelopePrefix = "AFR1|";
        public const string BackupSuffix = ".bak";
        public const string QuarantineSuffix = ".corrupt";

        // ---- Envelope (pure) -------------------------------------------

        public static string Wrap(string payload) =>
            Wrap(payload, CurrentEnvelopeVersion);

        public static string Wrap(string payload, int envelopeVersion)
        {
            if (payload == null)
                throw new ArgumentNullException(nameof(payload));
            if (envelopeVersion < 1)
                throw new ArgumentOutOfRangeException(nameof(envelopeVersion));
            return EnvelopePrefix + "v=" + envelopeVersion +
                   "|crc=" + Crc32Hex(payload) + "|" + payload;
        }

        public static bool IsEnvelope(string stored) =>
            stored != null &&
            stored.StartsWith(EnvelopePrefix, StringComparison.Ordinal);

        /// <summary>
        /// Parses a stored value. Returns false only for a malformed /
        /// checksum-failing / future-version envelope. A non-envelope
        /// value is a legacy payload and passes through with version 0.
        /// </summary>
        public static bool TryUnwrap(string stored, out string payload,
            out int envelopeVersion, out bool futureVersion)
        {
            payload = null;
            envelopeVersion = 0;
            futureVersion = false;
            if (string.IsNullOrEmpty(stored))
                return false;
            if (!IsEnvelope(stored))
            {
                payload = stored; // legacy migration path
                return true;
            }

            // AFR1|v=<n>|crc=<8hex>|<payload>
            var rest = stored.Substring(EnvelopePrefix.Length);
            var firstBar = rest.IndexOf('|');
            if (firstBar < 0)
                return false;
            var versionField = rest.Substring(0, firstBar);
            rest = rest.Substring(firstBar + 1);
            var secondBar = rest.IndexOf('|');
            if (secondBar < 0)
                return false;
            var crcField = rest.Substring(0, secondBar);
            var body = rest.Substring(secondBar + 1);

            if (!versionField.StartsWith("v=", StringComparison.Ordinal) ||
                !int.TryParse(versionField.Substring(2), out envelopeVersion) ||
                envelopeVersion < 1)
                return false;
            if (envelopeVersion > CurrentEnvelopeVersion)
            {
                futureVersion = true;
                return false;
            }
            if (!crcField.StartsWith("crc=", StringComparison.Ordinal) ||
                !string.Equals(crcField.Substring(4), Crc32Hex(body),
                    StringComparison.OrdinalIgnoreCase))
                return false;

            payload = body;
            return true;
        }

        // ---- CRC-32 (IEEE, pure) ----------------------------------------

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }

        public static uint Crc32(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            var crc = 0xFFFFFFFFu;
            for (var i = 0; i < bytes.Length; i++)
                crc = CrcTable[(crc ^ bytes[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        public static string Crc32Hex(string text) =>
            Crc32(text).ToString("x8");

        // ---- PlayerPrefs slots ------------------------------------------

        /// <summary>
        /// Reads a protected save. <paramref name="validate"/> (optional)
        /// is the caller's codec check: a payload the codec rejects is
        /// treated like corruption (quarantine + backup), EXCEPT a
        /// future-version envelope, which is preserved untouched.
        /// </summary>
        public static SaveLoadResult Load(string key,
            Func<string, SaveValidation> validate = null)
        {
            var primary = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(primary))
            {
                // No primary: a lone backup (e.g. prefs partially cleared)
                // still counts as the player's progress.
                return LoadBackup(key, validate, recovered: false);
            }

            if (TryUnwrap(primary, out var payload, out var version,
                    out var future))
            {
                var verdict = validate == null
                    ? SaveValidation.Ok : SafeValidate(validate, payload);
                if (verdict == SaveValidation.Preserve)
                {
                    Debug.LogWarning(
                        $"AFAREET_SAVE_PRESERVED key={key} save=preserved");
                    return new SaveLoadResult(null, SaveSource.None,
                        version, recoveredFromCorruption: true);
                }
                if (verdict == SaveValidation.Ok)
                {
                    return new SaveLoadResult(payload,
                        version == 0 ? SaveSource.LegacyPrimary
                                     : SaveSource.Primary,
                        version, recoveredFromCorruption: false);
                }
                // Checksum fine but codec rejects it: fall through to
                // quarantine + backup below.
            }
            else if (future)
            {
                // Newer build's save: preserve byte-for-byte, block writes
                // via the recovery flag, never quarantine.
                Debug.LogWarning(
                    $"AFAREET_SAVE_FUTURE_VERSION key={key} save=preserved");
                return new SaveLoadResult(null, SaveSource.None,
                    CurrentEnvelopeVersion + 1,
                    recoveredFromCorruption: true);
            }

            // Corrupt primary: quarantine verbatim, then try the backup.
            PlayerPrefs.SetString(key + QuarantineSuffix, primary);
            PlayerPrefs.Save();
            Debug.LogWarning(
                $"AFAREET_SAVE_CORRUPT key={key} quarantined=true");
            return LoadBackup(key, validate, recovered: true);
        }

        private static SaveLoadResult LoadBackup(string key,
            Func<string, SaveValidation> validate, bool recovered)
        {
            var backup = PlayerPrefs.GetString(key + BackupSuffix,
                string.Empty);
            if (!string.IsNullOrEmpty(backup) &&
                TryUnwrap(backup, out var payload, out var version,
                    out _) &&
                (validate == null ||
                 SafeValidate(validate, payload) == SaveValidation.Ok))
            {
                if (recovered)
                    Debug.LogWarning(
                        $"AFAREET_SAVE_RECOVERED key={key} source=backup");
                return new SaveLoadResult(payload, SaveSource.Backup,
                    version, recovered);
            }
            return new SaveLoadResult(null, SaveSource.None, 0, recovered);
        }

        private static SaveValidation SafeValidate(
            Func<string, SaveValidation> validate, string payload)
        {
            try { return validate(payload); }
            catch { return SaveValidation.Corrupt; }
        }

        /// <summary>
        /// Writes a payload in the current envelope, rotating the previous
        /// valid primary into the backup slot first. Callers keep their
        /// own write-blocked logic for unreadable saves; this method never
        /// destroys the last known-good copy.
        /// </summary>
        public static void Store(string key, string payload)
        {
            if (payload == null)
                throw new ArgumentNullException(nameof(payload));

            var previous = PlayerPrefs.GetString(key, string.Empty);
            if (!string.IsNullOrEmpty(previous) &&
                TryUnwrap(previous, out _, out _, out _))
            {
                PlayerPrefs.SetString(key + BackupSuffix, previous);
            }
            PlayerPrefs.SetString(key, Wrap(payload));
            PlayerPrefs.Save();
        }

        /// <summary>Test/QA helper: removes primary, backup, quarantine.</summary>
        public static void DeleteAll(string key)
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey(key + BackupSuffix);
            PlayerPrefs.DeleteKey(key + QuarantineSuffix);
            PlayerPrefs.Save();
        }
    }
}
