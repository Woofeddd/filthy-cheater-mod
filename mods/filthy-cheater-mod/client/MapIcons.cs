using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal enum MapIconKind : byte
{
    Waypoint, Checkpoint, Exit, Shrine, Strongbox, Essence, Breach, Abyss, Ritual, Expedition, Legion, Blight, Harvest,
    Delirium, Ultimatum, Heist, Syndicate, Incursion, Delve, Altar, Smuggler, Trial, Switch, Quest,
}

internal readonly record struct MapIcon(MapIconKind Kind, string Label, float Gx, float Gy, float Wx, float Wy, float Wz);

/// <summary>
/// Map icons: every minimap icon of the area (the game's hidden ones too: strongboxes, shrines, essences, league
/// mechanics before you discover them) and the strongboxes among the chests around you, as a colored glyph on the map.
/// </summary>
internal static class MapIcons
{
    public const int MaxIconsPerFrame = 160;

    // Per kind: glyph, color. Same order as MapIconKind.
    private static readonly (string Glyph, uint Color)[] Style =
    [
        ("W", OverlayColors.Rgba(255, 226, 72, 255)),   // Waypoint
        ("C", OverlayColors.Rgba(255, 226, 72, 255)),   // Checkpoint
        (">", OverlayColors.Rgba(212, 120, 255, 255)),  // Exit
        ("S", OverlayColors.Rgba(90, 230, 120, 255)),   // Shrine
        ("$", OverlayColors.Rgba(255, 190, 40, 255)),   // Strongbox
        ("E", OverlayColors.Rgba(200, 110, 255, 255)),  // Essence
        ("B", OverlayColors.Rgba(170, 90, 255, 255)),   // Breach
        ("A", OverlayColors.Rgba(60, 220, 190, 255)),   // Abyss
        ("R", OverlayColors.Rgba(255, 70, 70, 255)),    // Ritual
        ("X", OverlayColors.Rgba(255, 150, 60, 255)),   // Expedition
        ("L", OverlayColors.Rgba(220, 220, 255, 255)),  // Legion
        ("Bl", OverlayColors.Rgba(190, 230, 60, 255)),  // Blight
        ("H", OverlayColors.Rgba(80, 200, 255, 255)),   // Harvest
        ("D", OverlayColors.Rgba(235, 235, 235, 255)),  // Delirium
        ("U", OverlayColors.Rgba(255, 110, 40, 255)),   // Ultimatum
        ("He", OverlayColors.Rgba(150, 200, 255, 255)), // Heist
        ("Sy", OverlayColors.Rgba(120, 255, 120, 255)), // Syndicate
        ("I", OverlayColors.Rgba(255, 200, 120, 255)),  // Incursion
        ("Dv", OverlayColors.Rgba(120, 180, 255, 255)), // Delve
        ("Al", OverlayColors.Rgba(255, 120, 200, 255)), // Altar
        ("Sm", OverlayColors.Rgba(200, 160, 110, 255)), // Smuggler
        ("T", OverlayColors.Rgba(255, 255, 160, 255)),  // Trial
        ("Sw", OverlayColors.Rgba(180, 180, 180, 255)), // Switch
        ("Q", OverlayColors.Rgba(120, 255, 255, 255)),  // Quest
    ];

    private static readonly uint ColOutline = OverlayColors.Rgba(8, 10, 14, 225);
    private static readonly uint ColText = OverlayColors.Rgba(10, 10, 14, 255);
    private static readonly uint ColBadgeBg = OverlayColors.Rgba(14, 16, 22, 205);

    // Substring of the minimap icon id -> kind and label; first match wins (order matters: "Strongbox" before "Heist").
    private static readonly (string Key, MapIconKind Kind, string Label)[] Rules =
    [
        ("Waypoint", MapIconKind.Waypoint, "Waypoint"),
        ("Checkpoint", MapIconKind.Checkpoint, "Checkpoint"),
        ("AreaTransition", MapIconKind.Exit, "Exit"),
        ("EntrancePortal", MapIconKind.Exit, "Exit"),
        ("Stairs", MapIconKind.Exit, "Stairs"),
        ("Shrine", MapIconKind.Shrine, "Shrine"),
        ("Strongbox", MapIconKind.Strongbox, "Strongbox"),
        ("Essence", MapIconKind.Essence, "Essence"),
        ("Breach", MapIconKind.Breach, "Breach"),
        ("Abyss", MapIconKind.Abyss, "Abyss"),
        ("Ritual", MapIconKind.Ritual, "Ritual"),
        ("Expedition", MapIconKind.Expedition, "Expedition"),
        ("Legion", MapIconKind.Legion, "Legion"),
        ("Blight", MapIconKind.Blight, "Blight"),
        ("Harvest", MapIconKind.Harvest, "Harvest"),
        ("Delirium", MapIconKind.Delirium, "Delirium"),
        ("Ultimatum", MapIconKind.Ultimatum, "Ultimatum"),
        ("Heist", MapIconKind.Heist, "Heist"),
        ("Betrayal", MapIconKind.Syndicate, "Syndicate"),
        ("Incursion", MapIconKind.Incursion, "Incursion"),
        ("OreType", MapIconKind.Delve, "Delve"),
        ("Delve", MapIconKind.Delve, "Delve"),
        ("Altar", MapIconKind.Altar, "Altar"),
        ("Smuggler", MapIconKind.Smuggler, "Smuggler's Cache"),
        ("Sumggler", MapIconKind.Smuggler, "Smuggler's Cache"), // GGG typo in MinimapIcons.datc64
        ("Labyrinth", MapIconKind.Trial, "Trial"),
        ("Switch", MapIconKind.Switch, "Switch"),
        ("Lever", MapIconKind.Switch, "Lever"),
        ("Quest", MapIconKind.Quest, "Quest"),
    ];

    /// <summary>Setting names of the kinds ("shrine", "strongbox", ...), in MapIconKind order.</summary>
    public static readonly string[] KindKeys = [.. Enum.GetNames<MapIconKind>().Select(n => n.ToLowerInvariant())];

    /// <summary>Bit per kind from the chosen names; not set means every kind.</summary>
    public static uint Mask(IReadOnlyList<string>? names)
    {
        if (names is null) return uint.MaxValue;
        uint mask = 0;
        foreach (string n in names)
        {
            int i = Array.IndexOf(KindKeys, n.Trim().ToLowerInvariant());
            if (i >= 0) mask |= 1u << i;
        }
        return mask;
    }

    public static bool TryClassify(string iconId, out MapIconKind kind, out string label)
    {
        foreach (var (key, k, l) in Rules)
        {
            if (iconId.Contains(key, StringComparison.OrdinalIgnoreCase))
            {
                kind = k;
                label = l;
                return true;
            }
        }
        kind = default;
        label = string.Empty;
        return false;
    }

    /// <summary>Adds the icon unless one of the same kind sits within 3 cells (the game's icon and the chest itself).</summary>
    public static void AddDeduped(List<MapIcon> list, in MapIcon icon)
    {
        foreach (MapIcon o in list)
        {
            if (o.Kind == icon.Kind && MathF.Abs(o.Gx - icon.Gx) <= 3f && MathF.Abs(o.Gy - icon.Gy) <= 3f) return;
        }
        list.Add(icon);
    }

    public static void Draw(IOverlayDraw ui, in MapHackDraw.FrameProjector proj, ReadOnlySpan<MapIcon> icons, float scale, bool labels)
    {
        float w = proj.ScreenW, h = proj.ScreenH;
        bool large = proj.LargeMapMode;
        int drawn = 0;
        for (int i = 0; i < icons.Length && drawn < MaxIconsPerFrame; i++)
        {
            ref readonly MapIcon icon = ref icons[i];
            if (!proj.TryProject(icon.Gx, icon.Gy, icon.Wx, icon.Wy, icon.Wz, out float sx, out float sy)) continue;
            if (sx < -16f || sx > w + 16f || sy < -16f || sy > h + 16f) continue;
            drawn++;

            var (glyph, col) = Style[(int)icon.Kind];
            float r = (glyph.Length > 1 ? 9f : 7.5f) * scale;
            ui.DrawCircle(sx, sy, r + 1.6f, ColOutline, filled: true, segments: 14);
            ui.DrawCircle(sx, sy, r, col, filled: true, segments: 14);
            ui.DrawText(sx - glyph.Length * 3.2f * scale, sy - 6.5f * scale, ColText, glyph, 0.9f * scale);

            // Names only on the large map: in the world view the glyphs alone keep the screen readable.
            if (labels && large && icon.Label.Length > 0)
            {
                float lx = sx + r + 4f, ly = sy - 8f;
                float lw = icon.Label.Length * 6.8f + 8f;
                ui.DrawRect(lx, ly, lx + lw, ly + 16f, ColBadgeBg, filled: true, rounding: 3f);
                ui.DrawText(lx + 4f, ly + 1f, col, icon.Label);
            }
        }
    }
}
