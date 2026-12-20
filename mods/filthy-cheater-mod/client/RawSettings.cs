using System.Globalization;
using System.Text.Json;

namespace FilthyCheater.Client;

/// <summary>Reads LECE's raw setting values (bool, number, string or JsonElement, keys case-insensitive).</summary>
internal static class RawSettings
{
    public static bool Bool(IReadOnlyDictionary<string, object?> raw, string key, bool defaultValue)
    {
        if (!TryGet(raw, key, out object? val) || val is null) return defaultValue;
        return val switch
        {
            bool b => b,
            JsonElement je when je.ValueKind is JsonValueKind.True or JsonValueKind.False => je.GetBoolean(),
            string str when bool.TryParse(str, out bool parsed) => parsed,
            int i => i != 0,
            long l => l != 0,
            _ => defaultValue,
        };
    }

    /// <summary>Trimmed text; blank gives <paramref name="defaultValue"/>.</summary>
    public static string String(IReadOnlyDictionary<string, object?> raw, string key, string defaultValue)
    {
        if (!TryGet(raw, key, out object? val) || val is null) return defaultValue;
        string? text = val switch
        {
            string str => str,
            JsonElement je when je.ValueKind == JsonValueKind.String => je.GetString(),
            _ => val.ToString(),
        };
        return string.IsNullOrWhiteSpace(text) ? defaultValue : text.Trim();
    }

    public static int Int(IReadOnlyDictionary<string, object?> raw, string key, int defaultValue)
    {
        if (!TryGet(raw, key, out object? val) || val is null) return defaultValue;
        return val switch
        {
            int i => i,
            long l => (int)l,
            double d => (int)Math.Round(d),
            float f => (int)MathF.Round(f),
            JsonElement je when je.ValueKind == JsonValueKind.Number && je.TryGetDouble(out double d) => (int)Math.Round(d),
            string str when int.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) => p,
            _ => defaultValue,
        };
    }

    /// <summary>A multi-choice value as names (JSON array, list, or comma-separated text); null when it is not set.</summary>
    public static IReadOnlyList<string>? List(IReadOnlyDictionary<string, object?> raw, string key)
    {
        if (!TryGet(raw, key, out object? val) || val is null) return null;
        const StringSplitOptions Clean = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        return val switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } je =>
                [.. je.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!)],
            JsonElement { ValueKind: JsonValueKind.String } je => je.GetString()!.Split(',', Clean),
            string str => str.Split(',', Clean),
            System.Collections.IEnumerable items => [.. items.Cast<object?>().Select(i => i?.ToString() ?? string.Empty)],
            _ => null,
        };
    }

    public static bool TryGet(IReadOnlyDictionary<string, object?> raw, string key, out object? value)
    {
        if (raw.TryGetValue(key, out value)) return true;
        foreach (KeyValuePair<string, object?> kv in raw)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }
        value = null;
        return false;
    }
}
