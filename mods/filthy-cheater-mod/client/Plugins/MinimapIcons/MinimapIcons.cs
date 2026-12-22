using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class MapIconsSettings : ISettings
{
    [Menu("Draw Monster")]
    public ToggleNode DrawMonsters { get; set; } = new(false);
    [Menu("Icons on minimap", "Only with Draw Only On Large Map off.")]
    public ToggleNode IconsOnMinimap { get; set; } = new(true);
    [Menu("Icons on large map")]
    public ToggleNode IconsOnLargeMap { get; set; } = new(true);
    [Menu("Z for text")]
    public RangeNode<float> ZForText { get; set; } = new(-10f, -50f, 50f);
    [Menu("Hidden monster icon size", "The dot on a monster that is there but not yet visible, as a share of the icon.")]
    public RangeNode<float> HideSize { get; set; } = new(1f, 0f, 1f);
    [Menu("Large map zoom", "Only if the game's own zoom can't be read: until the icons sit on their places.")]
    public RangeNode<float> LargeMapZoom { get; set; } = new(1f, 0.3f, 3f);
    [Menu("Minimap zoom", "The same for the small minimap.")]
    public RangeNode<float> MinimapZoom { get; set; } = new(1f, 0.3f, 3f);
    public ToggleNode DrawOnlyOnLargeMap { get; set; } = new(true);
    [Menu("Draw Not Valid", "Also what is out of sight, where it was last.")]
    public ToggleNode DrawNotValid { get; set; } = new(true);
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>Draws IconsBuilder's icons on the large map and the minimap.</summary>
internal sealed class MinimapIcons : BaseSettingsPlugin<MapIconsSettings>
{
    const string Atlas = "Art/2DArt/Minimap/Player.dds"; // one cell per row of the table MinimapIcons
    const int AtlasColumns = 14;
    readonly TimeCache<bool> _largeMap;
    Dictionary<string, int>? _cells;

    public MinimapIcons()
    {
        Description = "Icons for chests, shrines, exits, NPCs and (if on) monsters on the map. IconsBuilder decides which, and must be on.";
        _largeMap = new(() => MapView.IsLargeMapOpen(GameController), 200);
    }

    public override void OnLoad()
    {
        GameController.PluginBridge.SaveMethod(MapView.LargeZoom, (Func<float>)(() => Settings.LargeMapZoom));
        GameController.PluginBridge.SaveMethod(MapView.SmallZoom, (Func<float>)(() => Settings.MinimapZoom));
    }

    public override void Render()
    {
        if (Hud.CoversScreen(GameController)) return;
        bool large = _largeMap.Value;
        if (large ? !Settings.IconsOnLargeMap : !Settings.IconsOnMinimap || Settings.DrawOnlyOnLargeMap) return;
        if (!MapView.TryGet(GameController, Graphics, large, out MapView map)) return;
        EntityListWrapper entities = GameController.EntityListWrapper;
        foreach (BaseIcon icon in entities.HudComponents<BaseIcon>().OrderBy(i => i.Priority))
        {
            WorldEntitySnapshot e = icon.Entity;
            if ((e.IsMonster && !Settings.DrawMonsters) || icon.HasIngameIcon || !icon.Show(e)) continue;
            if (!Settings.DrawNotValid && entities.GetEntityById(e.EntityId) is null) continue;
            if (!map.TryProject(e, out Vector2 at)) continue;
            if (!icon.TryDrawSprite(Graphics, at) && !DrawPicture(icon.GameIcon, at, icon.Size, icon.Tint)) BaseIcon.Draw(Graphics, icon.Shape, at, icon.Size, icon.Color);
            if (icon.Hidden()) DrawPicture("LootFilterSmallWhiteCircle", at, icon.Size * Settings.HideSize, Hud.White);
            if (icon.Text.Length > 0) Graphics.DrawText(icon.Text, at + new Vector2(0f, Settings.ZForText), Hud.White, align: FontAlign.Center);
        }
    }

    /// <summary>The game's own picture; false if there is none.</summary>
    bool DrawPicture(string? id, Vector2 at, float size, uint tint)
    {
        if (id is null) return false;
        if (_cells is null)
        {
            if (GameController.Game.DatTables.GetTable("MinimapIcons")?.Rows is not { Count: > 0 } rows) return false;
            _cells = [];
            for (int i = 0; i < rows.Count; i++) _cells.TryAdd(rows[i].GetString("Id") ?? "", i);
        }
        Vector2 half = new(size / 2f);
        return _cells.TryGetValue(id, out int cell) && Graphics.TryDrawGameCell(Atlas, AtlasColumns, cell, at - half, at + half, tint);
    }
}

/// <summary>Places of the area on the open map, the large one or the small one in the corner, by ExileApi's formula.</summary>
internal readonly struct MapView
{
    /// <summary>The zoom settings, offered to all plugins that draw on a map (Func&lt;float&gt; at the PluginBridge), for where <see cref="GameMap"/>
    /// can't be read.</summary>
    public const string LargeZoom = "MinimapIcons.LargeMapZoom", SmallZoom = "MinimapIcons.MinimapZoom";

    const float SmallScale = 240f, SmallHeight = 20f, LargeHeight = 9f;

    readonly Vector2 _center, _min, _max;
    readonly WorldEntitySnapshot _player;
    readonly float _diagonal, _scale, _height;

    internal MapView(WorldEntitySnapshot player, Vector2 min, Vector2 max, Vector2 center, float diagonal, float scale, float height) =>
        (_player, _min, _max, _center, _diagonal, _scale, _height) = (player, min, max, center, diagonal, scale, height);

    public static bool IsLargeMapOpen(GameController game) =>
        GameMap.Read(game, large: true) is { } own ? own.Control.Visible : game.Game.Screens.GetPanelControl(GamePanel.Minimap) is { } map && (IsLarge(map) || map.GetChildren().Any(IsLarge));

    static bool IsLarge(IUiControl control) => control.Visible && control.Rect is { Width: >= 900f, Height: >= 500f };

    public static bool TryGet(GameController game, Graphics graphics, bool large, out MapView view, float scale = 1f, Vector2 shift = default, bool besidePanels = true)
    {
        view = default;
        if (game.Player is not { } player) return false;
        GameMap? own = GameMap.Read(game, large);
        float zoom = own?.Zoom ?? game.PluginBridge.GetMethod<Func<float>>(large ? LargeZoom : SmallZoom)?.Invoke() ?? 1f;
        zoom *= scale;
        Vector2 center = default, ownMin = default, ownMax = default;
        bool placed = own is { } o && game.TryGetScreenRect(o.Control.Rect, out ownMin, out ownMax);
        if (placed) center = (ownMin + ownMax) / 2f + own!.Value.Shift + shift;
        if (large)
        {
            Vector2 screen = graphics.ScreenSize;
            if (screen.X <= 1f || screen.Y <= 1f) return false;
            Vector2 from = default, to = screen;
            if (Side(GamePanel.LeftSide) is { } left && left.Max.X < screen.X * 0.6f) from.X = left.Max.X;
            if (Side(GamePanel.RightSide) is { } right && right.Min.X > screen.X * 0.4f) to.X = right.Min.X;
            view = new MapView(player, from, to, placed ? center : screen / 2f - new Vector2(0f, 20f) + shift, screen.Length(), LargeScale(screen, zoom), LargeHeight / zoom);
            return true;
        }
        if (placed)
        {
            if (!own!.Value.Control.Visible) return false;
            view = new MapView(player, ownMin, ownMax, center, (ownMax - ownMin).Length() / 2f, SmallScale / zoom, SmallHeight);
            return true;
        }
        if (game.Game.Screens.GetPanelControl(GamePanel.Minimap) is not { Visible: true } map
            || !game.TryGetScreenRect(map.Rect, out Vector2 min, out Vector2 max)) return false;
        view = new MapView(player, min, max, (min + max) / 2f + shift, (max - min).Length() / 2f, SmallScale / zoom, SmallHeight);
        return true;

        // An open panel lies on the map.
        (Vector2 Min, Vector2 Max)? Side(GamePanel panel) => besidePanels && (game.Game.Screens.ActivePanels & panel) != 0 && game.Game.Screens.GetPanelControl(panel) is { Visible: true } control
            && game.TryGetScreenRect(control.Rect, out Vector2 a, out Vector2 b) ? (a, b) : null;
    }

    internal static float LargeScale(Vector2 screen, float zoom) => (screen.X < 1024f ? 1120f : 1024f) / screen.Y * screen.X * 0.75f / zoom;

    /// <summary>Grid cells and height from the player to pixels from the map's middle.</summary>
    internal static Vector2 Delta(float cellsX, float cellsY, float height, float diagonal, float scale)
    {
        var (sin, cos) = MathF.SinCos(38f * MathF.PI / 180f);
        return new Vector2((cellsX - cellsY) * cos, -(cellsX + cellsY) * sin) * (diagonal / scale) + new Vector2(0f, height);
    }

    public bool TryProject(WorldEntitySnapshot e, out Vector2 at)
    {
        at = _center + Delta(e.GridX - _player.GridX, e.GridY - _player.GridY, (e.Position.Z - _player.Position.Z) / _height, _diagonal, _scale);
        return IsOnMap(at);
    }

    /// <summary>Heights as ExileApi's Radar draws them, for all that lies on a <see cref="RadarOutline"/>. False: outside of the map, but
    /// the place is right.</summary>
    public bool TryProject(float gridX, float gridY, float worldZ, out Vector2 at)
    {
        at = Flat(gridX - gridY - (_player.GridX - _player.GridY), RadarOutline.Up(gridX, gridY, worldZ) - RadarOutline.Up(_player.GridX, _player.GridY, _player.Position.Z));
        return IsOnMap(at);
    }

    bool IsOnMap(Vector2 at) => at.X > _min.X && at.Y > _min.Y && at.X < _max.X && at.Y < _max.Y;

    /// <summary>The part of a <see cref="RadarOutline"/> that is on the map, and where; false: none.</summary>
    public bool TryPlace(RadarOutline image, out Vector2 min, out Vector2 max, out Vector2 uv0, out Vector2 uv1)
    {
        float right = _player.GridX - _player.GridY, up = RadarOutline.Up(_player.GridX, _player.GridY, _player.Position.Z);
        Vector2 from = Flat(image.Left - right, image.Top - up), to = Flat(image.Right - right, image.Bottom - up);
        (min, max) = (Vector2.Max(from, _min), Vector2.Min(to, _max));
        (uv0, uv1) = ((min - from) / (to - from), (max - from) / (to - from));
        return max.X > min.X && max.Y > min.Y;
    }

    // Right is x - y, up is x + y.
    Vector2 Flat(float right, float up) => _center + Delta((up + right) / 2f, (up - right) / 2f, 0f, _diagonal, _scale);
}

/// <summary>The game's own map as it is drawn now, from the game's memory (Game.exe 3.29.3d).</summary>
/// <param name="Shift">Pixels from the middle of the control to the player: moved with the arrow keys, and where the game puts it at first.</param>
/// <param name="Zoom">1: as the map is at first.</param>
internal readonly record struct GameMap(IUiControl Control, Vector2 Shift, float Zoom)
{
    const int Large = 0x330, Small = 0x338; // of the map's panel
    const int ShiftAt = 0x320, FirstShiftAt = 0x328, ZoomAt = 0x360; // of each of the two
    const float SmallZoom = 0.5f;

    /// <summary>Null: not allowed to read, or another game version.</summary>
    public static GameMap? Read(GameController game, bool large)
    {
        if (game.Game.Screens.GetPanelControl(GamePanel.Minimap) is not { NativeHandle: not 0 and var panel }
            || !game.TryReadMemory(panel + (large ? Large : Small), out nint map) || !game.TryReadMemory(panel + (large ? Small : Large), out nint other) || map == other
            // Two controls of the same class: no other place of the panel looks like that by chance.
            || !game.TryReadMemory(map, out nint type) || !game.TryReadMemory(other, out nint otherType) || type == 0 || type != otherType
            || !game.TryReadMemory(map + ShiftAt, out Vector2 shift) || !game.TryReadMemory(map + FirstShiftAt, out Vector2 first) || !game.TryReadMemory(map + ZoomAt, out float zoom)
            || !IsSane(shift, first, zoom) || game.Game.Ui.WrapControl(map) is not { } control) return null;
        return new GameMap(control, shift + first, large ? zoom : zoom / SmallZoom);
    }

    internal static bool IsSane(Vector2 shift, Vector2 first, float zoom) => zoom is > 0.05f and < 20f && MathF.Abs(shift.X) < 50_000f && MathF.Abs(shift.Y) < 50_000f
        && MathF.Abs(first.X) < 1000f && MathF.Abs(first.Y) < 1000f;
}
