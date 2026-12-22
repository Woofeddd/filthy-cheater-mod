using System.Buffers.Binary;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class ItemAlertSettings : ISettings
{
    [Menu("Alternative", "On: the filter file below, every item it shows is a hit. Off, or without a file: the filter that is active in the game, and only what has a sound, a map icon or a beam in it.")]
    public ToggleNode Alternative { get; set; } = new(true);
    [Menu("File Path", "A .filter file: a full path, or one in the plugins' folder.")]
    public TextNode FilePath { get; set; } = new("config/my.filter");
    public ToggleNode ShowItemOnMap { get; set; } = new(true);
    public ToggleNode ShowText { get; set; } = new(true);
    public ToggleNode WithBorder { get; set; } = new(true);
    public ToggleNode WithSound { get; set; } = new(true);
    [Menu("Loot Icon", "Size on the map.")]
    public RangeNode<int> LootIcon { get; set; } = new(7, 1, 50);
    [Menu("Loot Icon Border Color", "On: the icon in the background color of the text.")]
    public ToggleNode LootIconBorderColor { get; set; } = new(false);
    public ToggleNode UseDiamond { get; set; } = new(true);
    [Menu("Hide Others", "Not what is allocated to another player.")]
    public ToggleNode HideOthers { get; set; } = new(true);
    [Menu("Dim Other By Percent Toggle")]
    public ToggleNode DimOtherByPercentToggle { get; set; } = new(true);
    public RangeNode<int> DimOtherByPercent { get; set; } = new(100, 1, 100);
    public RangeNode<int> TextSize { get; set; } = new(16, 10, 50);
    [Menu("Item Alert Update Time", "Milliseconds between two rounds.")]
    public RangeNode<int> ItemAlertUpdateTime { get; set; } = new(50, 10, 1000);
    [Menu("Item Alert Limit Work", "New items per round.")]
    public RangeNode<int> ItemAlertLimitWork { get; set; } = new(250, 10, 1000);
    public ToggleNode Enable { get; set; } = new(true);
}

internal enum AlertBadge { None, SixSockets, Rgb, SixLinks }

/// <summary>How a hit is drawn: the filter's colors (ABGR).</summary>
internal sealed record AlertDrawStyle(string Text, uint TextColor, uint BorderColor, uint BackgroundColor, AlertBadge Badge)
{
    /// <summary>Darker by a share of 1, for another player's items.</summary>
    public AlertDrawStyle Dim(float share)
    {
        const uint MinimumAlpha = 210; // a dark box that is nearly transparent looks broken
        uint background = Dark(BackgroundColor);
        if (background >> 24 < MinimumAlpha) background = background & 0xFFFFFF | MinimumAlpha << 24;
        return this with { TextColor = Dark(TextColor), BorderColor = Dark(BorderColor), BackgroundColor = background };

        uint Dark(uint c) => OverlayColors.Rgba(Less(c, share), Less(c >> 8, share), Less(c >> 16, share), Less(c >> 24, share / 10f));

        static byte Less(uint channel, float by) => (byte)((channel & 0xFF) * (1f - by));
    }
}

/// <summary>Good drops as a list under the minimap, with the way to them, on the map and with a sound.</summary>
internal sealed class ItemAlert : BaseSettingsPlugin<ItemAlertSettings>
{
    const float Margin = 2f, PadX = 5f, PadY = 2f;
    static readonly uint DefaultBackground = OverlayColors.Rgba(0, 0, 0, 180), CurrencyColor = OverlayColors.Rgba(170, 158, 130);
    readonly Queue<WorldEntitySnapshot> _new = [];
    readonly TimeCache<bool> _largeMap;
    string? _filter;
    string _filterPath = "";
    long _next;

    public ItemAlert()
    {
        Order = -30;
        Description = "Lists the drops your item filter marks: direction, name, icon on the map, sound.";
        _largeMap = new(() => MapView.IsLargeMapOpen(GameController), 200);
    }

    public override void OnLoad()
    {
        ReadFilter();
        Settings.FilePath.OnValueChanged += ReadFilter;
        Settings.Alternative.OnValueChanged += Again;
        GameController.Game.ItemFilter.FilterReloaded += OnFilterReloaded;
    }

    public override void OnUnload() => GameController.Game.ItemFilter.FilterReloaded -= OnFilterReloaded;

    void OnFilterReloaded(ItemFilterReloadedEventArgs _) => Again();

    void ReadFilter()
    {
        _filterPath = Settings.FilePath.Value.Trim().Trim('"');
        _filter = null;
        try
        {
            string path = Path.Combine(DirectoryFullName, _filterPath);
            if (_filterPath.Length > 0 && File.Exists(path)) _filter = File.ReadAllText(path) + "\n\nHide\n"; // what no block of the filter names is no hit
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { LogError($"{_filterPath}: {e.Message}"); }
        Again();
    }

    /// <summary>All items once more, after a change of the filter.</summary>
    void Again()
    {
        GameController.EntityListWrapper.ClearHudComponents<AlertDrawStyle>();
        _new.Clear();
        foreach (WorldEntitySnapshot e in GameController.Entities) EntityAdded(e);
    }

    public override void AreaChange(AreaInfo area) => _new.Clear();

    public override void EntityAdded(WorldEntitySnapshot entity)
    {
        if (entity.IsWorldItem) _new.Enqueue(entity);
    }

    public override void Tick()
    {
        long now = Environment.TickCount64;
        if (now < _next || !GameController.InCombatArea) return;
        _next = now + Settings.ItemAlertUpdateTime;
        bool found = false;
        for (int i = 0; i < Settings.ItemAlertLimitWork && _new.TryDequeue(out WorldEntitySnapshot? item); i++)
        {
            if (GameController.EntityListWrapper.GetEntityById(item.EntityId) is null || Evaluate(item) is not { } style) continue;
            GameController.EntityListWrapper.SetHudComponent(item.EntityId, style);
            found = true;
        }
        if (found && Settings.WithSound) GameController.SoundController.PlaySound("alert");
    }

    AlertDrawStyle? Evaluate(WorldEntitySnapshot entity)
    {
        if (entity.WorldItem is not { } item || IsBoring(item.BaseName)) return null;
        IItemFilterService filters = GameController.Game.ItemFilter;
        bool own = Settings.Alternative && _filter is not null;
        ItemFilterResult result = own ? filters.ParseAndEvaluate(_filter!, entity.EntityId, out _) : filters.GetWorldItemResult(entity.EntityId);
        if (!result.Evaluated || !result.IsVisible) return null;
        if (!own && result.AlertSoundId <= 0 && result.MinimapIconShape < 0 && result.BeamColor < 0) return null;
        ItemDetails? details = GameController.Game.Inventory.GetItemDetails(item.EntityHandle);
        uint usual = GameController.ItemData.ClassOf(item.MetadataPath).Contains("Currency") ? CurrencyColor : Hud.RarityColor(item.Rarity);
        return new AlertDrawStyle(details?.Quality > 0 ? $"Superior {item.BaseName}" : item.BaseName, Color(result.TextRgba, usual), Color(result.BorderRgba, Hud.White),
            Color(result.BackgroundRgba, DefaultBackground), BadgeOf(details?.Sockets));

        static uint Color(uint rgba, uint without) => rgba == 0 ? without : BinaryPrimitives.ReverseEndianness(rgba);
    }

    /// <summary>Never a hit, whatever the filter says.</summary>
    internal static bool IsBoring(string baseName) => baseName.Contains("Scroll");

    internal static AlertBadge BadgeOf(ItemSocketsInfo? sockets) => sockets is null ? AlertBadge.None : sockets.MaxLinkCount == 6 ? AlertBadge.SixLinks
        : sockets.SocketCount == 6 ? AlertBadge.SixSockets : ItemFacts.HasRgb(sockets) ? AlertBadge.Rgb : AlertBadge.None;

    /// <summary>Allocated to another player and not yet free.</summary>
    internal static bool IsOthers(WorldItemAllocationInfo? allocation) => allocation is { IsAllocatedToOther: true, IsFreeForAll: false };

    public override void Render()
    {
        if (!GameController.InCombatArea || GameController.Player is not { } player) return;
        MapView map = default;
        bool onMap = Settings.ShowItemOnMap && MapView.TryGet(GameController, Graphics, _largeMap.Value, out map);
        float scale = Graphics.Scale(Settings.TextSize);
        foreach (WorldEntitySnapshot item in GameController.Entities)
        {
            if (!item.IsWorldItem || GameController.EntityListWrapper.GetHudComponent<AlertDrawStyle>(item.EntityId) is not { } style) continue;
            if (IsOthers(GameController.Game.World.GetWorldItemAllocation(item.EntityId)))
            {
                if (Settings.HideOthers) continue;
                if (Settings.DimOtherByPercentToggle) style = style.Dim(Settings.DimOtherByPercent / 100f);
            }
            if (onMap && map.TryProject(item, out Vector2 at))
            {
                uint color = Settings.LootIconBorderColor ? style.BackgroundColor : style.TextColor;
                var half = new Vector2(Settings.LootIcon / 2f);
                if (Settings.UseDiamond || !Graphics.TryDrawTexture("currency.png", at - half, at + half, Vector2.Zero, Vector2.One, color))
                {
                    BaseIcon.Draw(Graphics, Settings.UseDiamond ? IconShape.Star : IconShape.Circle, at, Settings.LootIcon, color);
                }
            }
            if (Settings.ShowText) DrawItem(style, new Vector2(item.GridX - player.GridX, item.GridY - player.GridY), scale);
        }
    }

    void DrawItem(AlertDrawStyle style, Vector2 cells, float scale)
    {
        PluginPanel panel = GameController.UnderPanel;
        Vector2 at = panel.StartDrawPoint, size = Graphics.MeasureText(style.Text, scale);
        float compass = Settings.TextSize + 8f, badge = style.Badge == AlertBadge.None ? 0f : size.Y;
        Vector2 max = at + new Vector2(-compass, size.Y + 2f * PadY), min = new(max.X - size.X - badge - 2f * PadX, at.Y);
        Graphics.DrawBox(min, max, style.BackgroundColor);
        if (Settings.WithBorder && style.BorderColor >> 24 != 0) Graphics.DrawFrame(min, max, style.BorderColor);
        if (badge > 0f) DrawBadge(style.Badge, min + new Vector2(PadX, PadY), size.Y);
        Graphics.DrawText(style.Text, new Vector2(max.X - PadX, at.Y + PadY), style.TextColor, scale, FontAlign.Right);
        Graphics.DrawDirection(new Vector2(at.X - compass + 1f, at.Y + PadY), size.Y, cells, Hud.White);
        panel.StartDrawPoint = at with { Y = max.Y + Margin };
    }

    /// <summary>The player's picture, else six dots or a red, a green and a blue one.</summary>
    void DrawBadge(AlertBadge badge, Vector2 min, float size)
    {
        if (Graphics.TryDrawTexture("item_icons.png", min, min + new Vector2(size), new Vector2(PictureOf(badge) / 4f, 0f), new Vector2((PictureOf(badge) + 1) / 4f, 1f))) return;
        if (badge == AlertBadge.Rgb)
        {
            uint[] colors = [OverlayColors.Rgba(230, 60, 50), OverlayColors.Rgba(70, 200, 70), OverlayColors.Rgba(80, 110, 255)];
            for (int i = 0; i < 3; i++) Graphics.DrawCircle(min + new Vector2(i == 0 ? 0.5f : i == 1 ? 0.27f : 0.73f, i == 0 ? 0.3f : 0.7f) * size, size * 0.2f, colors[i], filled: true);
            return;
        }
        for (int i = 0; i < 6; i++) Graphics.DrawCircle(min + new Vector2(i % 2 == 0 ? 0.3f : 0.7f, 0.18f + i / 2 * 0.32f) * size, size * 0.12f, Hud.White, filled: true);
        if (badge != AlertBadge.SixLinks) return;
        for (int x = 0; x < 2; x++) Graphics.DrawLine(min + new Vector2(0.3f + x * 0.4f, 0.18f) * size, min + new Vector2(0.3f + x * 0.4f, 0.82f) * size, 1f, Hud.White);
        Graphics.DrawLine(min + new Vector2(0.3f, 0.82f) * size, min + new Vector2(0.7f, 0.82f) * size, 1f, Hud.White);
    }

    static int PictureOf(AlertBadge badge) => badge switch { AlertBadge.SixLinks => 3, AlertBadge.Rgb => 1, _ => 0 };
}
