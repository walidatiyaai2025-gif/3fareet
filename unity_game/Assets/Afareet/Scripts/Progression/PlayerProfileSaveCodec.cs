using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Afareet.Progression
{
    /// <summary>
    /// Save codec for <see cref="PlayerProfileState"/>, mirroring the
    /// defensive posture of <see cref="CareerSaveCodec"/>:
    /// - Absent/empty saves (first launch, or a legacy install that only has
    ///   career progress) decode to a starter profile instead of failing.
    /// - A missing/zero version migrates forward, keeping any balances found.
    /// - A newer-than-supported version fails closed with
    ///   <see cref="FormatException"/> so an old build never wipes a newer save.
    /// - Tampered values are sanitized: balances clamp into range, invalid
    ///   ids are dropped, duplicates collapse, and an equipped vehicle that
    ///   is not owned falls back to an owned one.
    /// </summary>
    public sealed class PlayerProfileSaveCodec
    {
        public string Encode(PlayerProfileState profile)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (profile.Version != PlayerProfileState.CurrentVersion)
                throw new ArgumentOutOfRangeException(nameof(profile),
                    "Only the current player profile version can be encoded.");

            var builder = new StringBuilder(192);
            builder.Append("{\"version\":");
            builder.Append(PlayerProfileState.CurrentVersion.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"coins\":");
            builder.Append(profile.Coins.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"spirit\":");
            builder.Append(profile.Spirit.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"ownedVehicleIds\":");
            AppendStringArray(builder, profile.OwnedVehicleIds);
            builder.Append(",\"equippedVehicleId\":");
            AppendJsonString(builder, profile.EquippedVehicleId);
            builder.Append(",\"claimedRewardIds\":");
            AppendStringArray(builder, profile.ClaimedRewardIds);
            builder.Append('}');
            return builder.ToString();
        }

        public PlayerProfileState Decode(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return PlayerProfileState.Empty();

            var root = new JsonParser(source).ParseRootObject();
            var version = ReadOptionalInt(root, "version");
            if (version.HasValue && version.Value > PlayerProfileState.CurrentVersion)
                throw new FormatException($"Unsupported player profile save version: {version.Value}.");
            if (version.HasValue && version.Value < 0)
                throw new FormatException($"Unsupported player profile save version: {version.Value}.");

            var coins = Clamp(ReadOptionalInt(root, "coins") ?? 0, PlayerProfileState.MaxCoins);
            var spirit = Clamp(ReadOptionalInt(root, "spirit") ?? 0, PlayerProfileState.MaxSpirit);

            var owned = new List<string>();
            foreach (var id in ReadStringArray(root, "ownedVehicleIds"))
            {
                if (PlayerProfilePolicy.IsTransportSafeVehicleId(id) && !owned.Contains(id))
                    owned.Add(id);
            }
            if (owned.Count == 0)
                owned.Add(PlayerProfileState.DefaultStarterVehicleId);

            var equipped = ReadOptionalString(root, "equippedVehicleId");
            if (!PlayerProfilePolicy.IsTransportSafeVehicleId(equipped) || !owned.Contains(equipped))
            {
                equipped = owned.Contains(PlayerProfileState.DefaultStarterVehicleId)
                    ? PlayerProfileState.DefaultStarterVehicleId
                    : owned[0];
            }

            var claimed = new List<string>();
            foreach (var id in ReadStringArray(root, "claimedRewardIds"))
            {
                if (PlayerProfilePolicy.IsValidClaimId(id) && !claimed.Contains(id))
                    claimed.Add(id);
            }

            return new PlayerProfileState(
                PlayerProfileState.CurrentVersion,
                coins,
                spirit,
                owned,
                equipped,
                claimed);
        }

        private static int Clamp(int value, int max)
        {
            if (value < 0)
                return 0;
            return value > max ? max : value;
        }

        private static int? ReadOptionalInt(Dictionary<string, JsonValue> root, string key)
        {
            JsonValue value;
            if (!root.TryGetValue(key, out value) || value.Kind == JsonValueKind.Null)
                return null;
            if (value.Kind != JsonValueKind.Number)
                throw new FormatException($"Player profile save field '{key}' must be an integer.");

            long parsed;
            if (!long.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                throw new FormatException($"Player profile save field '{key}' must be an integer.");
            if (parsed > int.MaxValue)
                return int.MaxValue;
            if (parsed < int.MinValue)
                return int.MinValue;
            return (int)parsed;
        }

        private static string ReadOptionalString(Dictionary<string, JsonValue> root, string key)
        {
            JsonValue value;
            if (!root.TryGetValue(key, out value) || value.Kind == JsonValueKind.Null)
                return null;
            if (value.Kind != JsonValueKind.String)
                throw new FormatException($"Player profile save field '{key}' must be a string.");
            return value.Text;
        }

        private static IReadOnlyList<string> ReadStringArray(
            Dictionary<string, JsonValue> root, string key)
        {
            JsonValue value;
            if (!root.TryGetValue(key, out value) || value.Kind == JsonValueKind.Null)
                return Array.Empty<string>();
            if (value.Kind != JsonValueKind.Array)
                throw new FormatException($"Player profile save field '{key}' must be an array.");

            var result = new List<string>();
            for (var index = 0; index < value.Items.Count; index++)
            {
                var item = value.Items[index];
                if (item.Kind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.Text))
                    result.Add(item.Text);
            }
            return result;
        }

        private static void AppendStringArray(StringBuilder builder, IReadOnlyList<string> values)
        {
            builder.Append('[');
            for (var index = 0; index < values.Count; index++)
            {
                if (index > 0)
                    builder.Append(',');
                AppendJsonString(builder, values[index]);
            }
            builder.Append(']');
        }

        private static void AppendJsonString(StringBuilder builder, string value)
        {
            builder.Append('"');
            for (var index = 0; index < value.Length; index++)
            {
                var character = value[index];
                switch (character)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (character < 0x20)
                        {
                            builder.Append("\\u");
                            builder.Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(character);
                        }
                        break;
                }
            }
            builder.Append('"');
        }

        private enum JsonValueKind
        {
            Null = 0,
            Boolean = 1,
            Number = 2,
            String = 3,
            Array = 4,
            Object = 5
        }

        private sealed class JsonValue
        {
            public JsonValueKind Kind { get; }
            public string Text { get; }
            public IReadOnlyList<JsonValue> Items { get; }
            public Dictionary<string, JsonValue> Object { get; }

            private JsonValue(
                JsonValueKind kind,
                string text,
                IReadOnlyList<JsonValue> items,
                Dictionary<string, JsonValue> obj)
            {
                Kind = kind;
                Text = text;
                Items = items;
                Object = obj;
            }

            public static JsonValue Null() => new JsonValue(JsonValueKind.Null, null, null, null);
            public static JsonValue Bool(bool value) =>
                new JsonValue(JsonValueKind.Boolean, value ? "true" : "false", null, null);
            public static JsonValue Number(string text) =>
                new JsonValue(JsonValueKind.Number, text, null, null);
            public static JsonValue String(string text) =>
                new JsonValue(JsonValueKind.String, text, null, null);
            public static JsonValue Array(IReadOnlyList<JsonValue> items) =>
                new JsonValue(JsonValueKind.Array, null, items, null);
            public static JsonValue Obj(Dictionary<string, JsonValue> obj) =>
                new JsonValue(JsonValueKind.Object, null, null, obj);
        }

        private sealed class JsonParser
        {
            private readonly string source;
            private int index;

            public JsonParser(string source)
            {
                this.source = source;
            }

            public Dictionary<string, JsonValue> ParseRootObject()
            {
                SkipWhitespace();
                var value = ParseValue();
                SkipWhitespace();
                if (index != source.Length)
                    throw Error("trailing content after root value");
                if (value.Kind != JsonValueKind.Object)
                    throw Error("root value must be an object");
                return value.Object;
            }

            private JsonValue ParseValue()
            {
                SkipWhitespace();
                if (index >= source.Length)
                    throw Error("unexpected end of input");
                var character = source[index];
                switch (character)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return JsonValue.String(ParseString());
                    case 't': ExpectLiteral("true"); return JsonValue.Bool(true);
                    case 'f': ExpectLiteral("false"); return JsonValue.Bool(false);
                    case 'n': ExpectLiteral("null"); return JsonValue.Null();
                    default: return ParseNumber();
                }
            }

            private JsonValue ParseObject()
            {
                var obj = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
                index++; // '{'
                SkipWhitespace();
                if (Consume('}'))
                    return JsonValue.Obj(obj);
                while (true)
                {
                    SkipWhitespace();
                    if (index >= source.Length || source[index] != '"')
                        throw Error("object key must be a string");
                    var key = ParseString();
                    SkipWhitespace();
                    if (!Consume(':'))
                        throw Error("expected ':' after object key");
                    obj[key] = ParseValue();
                    SkipWhitespace();
                    if (Consume('}'))
                        return JsonValue.Obj(obj);
                    if (!Consume(','))
                        throw Error("expected ',' or '}' in object");
                }
            }

            private JsonValue ParseArray()
            {
                var items = new List<JsonValue>();
                index++; // '['
                SkipWhitespace();
                if (Consume(']'))
                    return JsonValue.Array(items.AsReadOnly());
                while (true)
                {
                    items.Add(ParseValue());
                    SkipWhitespace();
                    if (Consume(']'))
                        return JsonValue.Array(items.AsReadOnly());
                    if (!Consume(','))
                        throw Error("expected ',' or ']' in array");
                }
            }

            private string ParseString()
            {
                index++; // opening quote
                var builder = new StringBuilder();
                while (index < source.Length)
                {
                    var character = source[index++];
                    if (character == '"')
                        return builder.ToString();
                    if (character != '\\')
                    {
                        builder.Append(character);
                        continue;
                    }
                    if (index >= source.Length)
                        break;
                    var escape = source[index++];
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (index + 4 > source.Length)
                                throw Error("truncated unicode escape");
                            var hex = source.Substring(index, 4);
                            int code;
                            if (!int.TryParse(hex, NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture, out code))
                                throw Error("invalid unicode escape");
                            builder.Append((char)code);
                            index += 4;
                            break;
                        default:
                            throw Error("unsupported escape sequence");
                    }
                }
                throw Error("unterminated string");
            }

            private JsonValue ParseNumber()
            {
                var start = index;
                if (index < source.Length && source[index] == '-')
                    index++;
                var digits = 0;
                while (index < source.Length && source[index] >= '0' && source[index] <= '9')
                {
                    index++;
                    digits++;
                }
                if (digits == 0)
                    throw Error("invalid number");
                // Fractional/exponent numbers are rejected for integer save
                // fields by the readers; keep the raw text for that check.
                if (index < source.Length &&
                    (source[index] == '.' || source[index] == 'e' || source[index] == 'E'))
                {
                    while (index < source.Length &&
                           (char.IsDigit(source[index]) || source[index] == '.' ||
                            source[index] == 'e' || source[index] == 'E' ||
                            source[index] == '+' || source[index] == '-'))
                        index++;
                }
                return JsonValue.Number(source.Substring(start, index - start));
            }

            private void ExpectLiteral(string literal)
            {
                if (index + literal.Length > source.Length ||
                    string.CompareOrdinal(source, index, literal, 0, literal.Length) != 0)
                    throw Error($"expected '{literal}'");
                index += literal.Length;
            }

            private bool Consume(char expected)
            {
                if (index < source.Length && source[index] == expected)
                {
                    index++;
                    return true;
                }
                return false;
            }

            private void SkipWhitespace()
            {
                while (index < source.Length && char.IsWhiteSpace(source[index]))
                    index++;
            }

            private FormatException Error(string message)
            {
                return new FormatException(
                    $"Invalid player profile save at position {index}: {message}.");
            }
        }
    }
}
