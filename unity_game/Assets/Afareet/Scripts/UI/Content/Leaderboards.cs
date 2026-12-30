using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Afareet.UI.Content
{
    /// <summary>One local leaderboard row. Value is seconds (lower wins)
    /// or drift points (higher wins) depending on the board.</summary>
    public struct LeaderboardEntry
    {
        public string Name;
        public float Value;
        public long UnixSeconds;
    }

    /// <summary>
    /// Pure local-leaderboard logic: top-<see cref="MaxEntries"/> per
    /// stage+mode, sorted by value direction, with a fail-soft codec.
    /// Drift boards rank high-to-low; every other mode ranks by time.
    /// </summary>
    public static class LeaderboardPolicy
    {
        public const int MaxEntries = 10;
        public const int MaxNameLength = 14;
        public const string DefaultName = "CHAMPION";

        public static bool HigherIsBetter(string modeKey) =>
            string.Equals(modeKey, "drift", StringComparison.Ordinal);

        /// <summary>
        /// Trim, strip codec separators/control chars, cap length.
        /// Arabic and Latin names both survive; blank becomes the default.
        /// </summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return DefaultName;
            var chars = new List<char>(raw.Length);
            foreach (var c in raw.Trim())
            {
                if (c == '|' || c == ';' || c == ',' || char.IsControl(c))
                    continue;
                chars.Add(c);
                if (chars.Count >= MaxNameLength)
                    break;
            }
            var name = new string(chars.ToArray()).Trim();
            return name.Length == 0 ? DefaultName : name;
        }

        /// <summary>
        /// Insert an entry, keep the board sorted and capped.
        /// Returns the 1-based rank, or -1 when the entry did not make
        /// the board (or the value is not a real result).
        /// </summary>
        public static int Insert(
            List<LeaderboardEntry> board,
            LeaderboardEntry entry,
            bool higherIsBetter)
        {
            if (board == null || float.IsNaN(entry.Value) ||
                float.IsInfinity(entry.Value) || entry.Value <= 0f)
                return -1;
            entry.Name = SanitizeName(entry.Name);
            board.Add(entry);
            Sort(board, higherIsBetter);
            var rank = board.IndexOf(entry) + 1;
            if (board.Count > MaxEntries)
                board.RemoveRange(MaxEntries, board.Count - MaxEntries);
            return rank <= MaxEntries ? rank : -1;
        }

        public static void Sort(List<LeaderboardEntry> board, bool higherIsBetter)
        {
            board.Sort((a, b) =>
            {
                var byValue = higherIsBetter
                    ? b.Value.CompareTo(a.Value)
                    : a.Value.CompareTo(b.Value);
                // Earlier result wins a tie, deterministically.
                return byValue != 0
                    ? byValue
                    : a.UnixSeconds.CompareTo(b.UnixSeconds);
            });
        }

        public static bool IsPersonalBest(
            IReadOnlyList<LeaderboardEntry> board,
            float value,
            bool higherIsBetter)
        {
            if (board == null || board.Count == 0 || value <= 0f)
                return value > 0f;
            return higherIsBetter ? value > board[0].Value : value < board[0].Value;
        }

        // Codec: v1;name,value,unix;name,value,unix...
        public static string Encode(IReadOnlyList<LeaderboardEntry> board)
        {
            var inv = CultureInfo.InvariantCulture;
            var parts = new List<string> { "v1" };
            if (board != null)
            {
                foreach (var entry in board)
                {
                    parts.Add(
                        SanitizeName(entry.Name) + "," +
                        entry.Value.ToString("F2", inv) + "," +
                        entry.UnixSeconds.ToString(inv));
                }
            }
            return string.Join(";", parts);
        }

        public static List<LeaderboardEntry> Decode(
            string encoded, bool higherIsBetter)
        {
            var board = new List<LeaderboardEntry>();
            if (string.IsNullOrEmpty(encoded))
                return board;
            var parts = encoded.Split(';');
            if (parts.Length == 0 || parts[0] != "v1")
                return board;
            var inv = CultureInfo.InvariantCulture;
            for (var i = 1; i < parts.Length; i++)
            {
                var fields = parts[i].Split(',');
                if (fields.Length != 3)
                    continue;
                if (!float.TryParse(fields[1], NumberStyles.Float, inv, out var value) ||
                    value <= 0f || float.IsNaN(value))
                    continue;
                long.TryParse(fields[2], NumberStyles.Integer, inv, out var unix);
                board.Add(new LeaderboardEntry
                {
                    Name = SanitizeName(fields[0]),
                    Value = value,
                    UnixSeconds = unix
                });
            }
            Sort(board, higherIsBetter);
            if (board.Count > MaxEntries)
                board.RemoveRange(MaxEntries, board.Count - MaxEntries);
            return board;
        }

        public static string FormatValue(float value, bool higherIsBetter)
        {
            if (higherIsBetter)
                return Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);
            var minutes = Mathf.FloorToInt(value / 60f);
            var seconds = value - minutes * 60f;
            return minutes > 0
                ? minutes.ToString(CultureInfo.InvariantCulture) + ":" +
                  seconds.ToString("00.0", CultureInfo.InvariantCulture)
                : seconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";
        }
    }

    /// <summary>
    /// PlayerPrefs-backed boards, one key per stage+mode, plus the
    /// player's display name and the last recorded result (so the results
    /// panel can show rank without recomputing — merge point for the
    /// polish/HUD worker). Local only; nothing leaves the device.
    /// </summary>
    public static class LeaderboardStore
    {
        public const string PlayerNameKey = "afareet.leaderboard.player_name";

        public static string PlayerName =>
            LeaderboardPolicy.SanitizeName(
                PlayerPrefs.GetString(PlayerNameKey, LeaderboardPolicy.DefaultName));

        public static void SetPlayerName(string name)
        {
            PlayerPrefs.SetString(
                PlayerNameKey, LeaderboardPolicy.SanitizeName(name));
            PlayerPrefs.Save();
        }

        public static string BoardKey(string stageId, string modeKey) =>
            "afareet.leaderboard.v1." +
            (string.IsNullOrEmpty(stageId) ? "unknown" : stageId) + "." +
            (string.IsNullOrEmpty(modeKey) ? "sprint" : modeKey);

        public static List<LeaderboardEntry> Board(string stageId, string modeKey) =>
            LeaderboardPolicy.Decode(
                PlayerPrefs.GetString(BoardKey(stageId, modeKey), string.Empty),
                LeaderboardPolicy.HigherIsBetter(modeKey));

        /// <summary>Last result recorded this session, for results UI.</summary>
        public static int LastRank { get; private set; } = -1;
        public static bool LastWasPersonalBest { get; private set; }
        public static string LastStageId { get; private set; } = string.Empty;
        public static string LastModeKey { get; private set; } = string.Empty;
        public static float LastValue { get; private set; }

        /// <summary>
        /// Record a finished race. Returns 1-based rank or -1.
        /// value = finish seconds, or drift points on drift boards.
        /// </summary>
        public static int RecordResult(
            string stageId, string modeKey, float value, long unixSeconds)
        {
            var higher = LeaderboardPolicy.HigherIsBetter(modeKey);
            var board = Board(stageId, modeKey);
            var wasBest = LeaderboardPolicy.IsPersonalBest(board, value, higher);
            var rank = LeaderboardPolicy.Insert(board, new LeaderboardEntry
            {
                Name = PlayerName,
                Value = value,
                UnixSeconds = unixSeconds
            }, higher);
            PlayerPrefs.SetString(
                BoardKey(stageId, modeKey), LeaderboardPolicy.Encode(board));
            PlayerPrefs.Save();
            LastRank = rank;
            LastWasPersonalBest = wasBest && rank > 0;
            LastStageId = stageId ?? string.Empty;
            LastModeKey = modeKey ?? string.Empty;
            LastValue = value;
            return rank;
        }
    }
}
