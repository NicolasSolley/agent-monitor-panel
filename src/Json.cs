using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

internal static class PanelJson {
    // Settings and desktop meter files use public fields. Derived display
    // properties aren't persisted, and older files can still contain them.
    public static readonly JsonSerializerOptions Fields = new JsonSerializerOptions {
        IncludeFields = true,
        IgnoreReadOnlyProperties = true,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        MaxDepth = 100
    };

    // Session records are untrusted, often incomplete JSONL. Keep the original
    // depth and size limits, and return only ordinary data, never runtime types.
    public static Obj Decode(string text) {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 1_100_000) return null;
        try {
            if (text[0] == '\uFEFF') text = text.Substring(1);
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 55 });
            return doc.RootElement.ValueKind == JsonValueKind.Object ? (Obj)Read(doc.RootElement) : null;
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException) {
            return null;
        }
    }

    // Keep the reader's Dictionary<string, object> and object[] contracts
    // without retaining JsonElements or a transcript's underlying buffer.
    static object Read(JsonElement value) {
        switch (value.ValueKind) {
            case JsonValueKind.Object:
                var fields = new Obj(StringComparer.Ordinal);
                foreach (var field in value.EnumerateObject()) fields[field.Name] = Read(field.Value);
                return fields;
            case JsonValueKind.Array:
                var items = new object[value.GetArrayLength()];
                int index = 0;
                foreach (var item in value.EnumerateArray()) items[index++] = Read(item);
                return items;
            case JsonValueKind.String: return value.GetString();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.Null: return null;
            case JsonValueKind.Number:
                if (value.TryGetInt32(out int small)) return small;
                if (value.TryGetInt64(out long integer)) return integer;
                if (value.TryGetDecimal(out decimal precise) && value.GetRawText().AsSpan().IndexOfAny('e', 'E') < 0)
                    return precise;
                if (value.TryGetDouble(out double number) && double.IsFinite(number)) return number;
                throw new JsonException("Number outside the supported range.");
            default: throw new JsonException();
        }
    }
}
