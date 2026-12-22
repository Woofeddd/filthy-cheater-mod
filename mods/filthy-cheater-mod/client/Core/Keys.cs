using System.Globalization;

namespace FilthyCheater.Core;

/// <summary>Key names ("F9", "Q", "Num1", "0x05") to Windows virtual-key codes and back.</summary>
public static class Keys
{
    static readonly (string Name, ushort Vk, string[] Aliases)[] Named =
    [
        ("Insert", 0x2D, ["INS"]), ("Delete", 0x2E, ["DEL"]), ("Home", 0x24, []), ("End", 0x23, []),
        ("PageUp", 0x21, ["PGUP"]), ("PageDown", 0x22, ["PGDN"]), ("Tab", 0x09, []), ("Pause", 0x13, []),
        ("ScrollLock", 0x91, ["SCROLL"]), ("Oem3", 0xC0, ["~", "`"]),
    ];

    /// <summary>The key's code; 0 for blank or unknown text.</summary>
    public static ushort Parse(string? text)
    {
        string t = text?.Trim().ToUpperInvariant() ?? string.Empty;
        if (t.Length == 1 && t[0] is >= 'A' and <= 'Z' or >= '0' and <= '9') return t[0];
        if (t.StartsWith('F') && Number(t[1..]) is >= 1 and <= 24 and int fn) return (ushort)(0x6F + fn);
        if (t.StartsWith("NUM", StringComparison.Ordinal) && Number(t[3..]) is >= 0 and <= 9 and int num) return (ushort)(0x60 + num);
        if (t.StartsWith("0X", StringComparison.Ordinal)
            && ushort.TryParse(t.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort hex)) return hex;
        foreach (var (name, vk, aliases) in Named)
        {
            if (name.Equals(t, StringComparison.OrdinalIgnoreCase) || aliases.Contains(t)) return vk;
        }
        return 0;

        static int Number(string s) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
    }

    /// <summary>The name <see cref="Parse"/> reads back; "None" for 0.</summary>
    public static string Name(ushort vk) => vk switch
    {
        0 => "None",
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num{vk - 0x60}",
        _ => Named.FirstOrDefault(k => k.Vk == vk).Name ?? $"0x{vk:X2}",
    };
}
