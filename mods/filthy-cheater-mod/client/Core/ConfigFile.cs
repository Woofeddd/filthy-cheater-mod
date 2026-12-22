using System.Globalization;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Text files a player edits, in config/&lt;plugin&gt;; written with their default content when missing.</summary>
public static class ConfigFile
{
    /// <summary>The lines without comments (#, //) and empty ones.</summary>
    public static IEnumerable<string> ReadLines(IPlugin plugin, string file, string defaults)
    {
        string path = Path.Combine(plugin.DirectoryFullName, file);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, defaults);
        }
        return File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#' && !l.StartsWith("//", StringComparison.Ordinal));
    }

    /// <summary>"FF8000" or "FF8000C0" (with alpha).</summary>
    public static bool TryColor(string hex, out uint abgr)
    {
        abgr = 0;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
        if (hex.Length == 6) v = v << 8 | 0xFF;
        abgr = OverlayColors.Rgba((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}
