using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class MapsExchangeSettings : ISettings
{
    const int Atlas = 100, UnCompleted = 101, Completed = 102, Bonus = 103;

    public ToggleNode Enable { get; set; } = new(true);
    [Menu("边框宽度")]
    public RangeNode<int> BordersWidth { get; set; } = new(3, 1, 10);
    [Menu("间距")]
    public RangeNode<float> Spacing { get; set; } = new(1f, 0f, 10f);
    [Menu("悬停时显示经验惩罚", "每张地图底部显示你可获得的经验比例。")]
    public ToggleNode ShowPenalty { get; set; } = new(true);

    [Menu("在异界图鉴上显示", "在异界图鉴上显示圆圈、名称和数量；地图无法在屏幕上定位时显示列表。", Atlas)]
    public ToggleNode ShowOnAtlas { get; set; } = new(true);
    [Menu("提示：打开异界图鉴时按住 CTRL 可查看地图等级和经验惩罚", -1, Atlas)]
    public EmptyNode AtlasNote { get; set; } = new();
    [Menu("文字大小", -1, Atlas)]
    public RangeNode<int> TextSize { get; set; } = new(30, 10, 100);
    [Menu("显示数量", "上次打开时，地图仓库页中每种地图的数量。", -1, Atlas)]
    public ToggleNode ShowAmount { get; set; } = new(true);
    [Menu("地图仓库页（用于统计数量）", -1, Atlas)]
    public RangeNode<int> MapTabNode { get; set; } = new(0, 0, 100);
    [Menu("白色地图颜色", -1, Atlas)]
    public ColorNode WhiteMapColor { get; set; } = new(255, 255, 255);
    [Menu("黄色地图颜色", -1, Atlas)]
    public ColorNode YellowMapColor { get; set; } = new(255, 255, 0);
    [Menu("红色地图颜色", -1, Atlas)]
    public ColorNode RedMapColor { get; set; } = new(255, 77, 77);

    [Menu("显示未完成", UnCompleted, Atlas)]
    public ToggleNode ShowUnCompleted { get; set; } = new(true);
    [Menu("文字透明度", -1, UnCompleted)]
    public RangeNode<int> UnCompletedTextTransparency { get; set; } = new(255, 0, 255);
    [Menu("文字背景", -1, UnCompleted)]
    public ColorNode UnCompletedTextBg { get; set; } = new(0, 0, 0);
    [Menu("实心圆", -1, UnCompleted)]
    public ToggleNode UnCompletedFilledCircle { get; set; } = new(true);
    [Menu("填充颜色", -1, UnCompleted)]
    public ColorNode UnCompletedFillColor { get; set; } = new(0, 0, 0, 191);

    [Menu("显示已完成", Completed, Atlas)]
    public ToggleNode ShowCompleted { get; set; } = new(true);
    [Menu("文字透明度", -1, Completed)]
    public RangeNode<int> CompletedTextTransparency { get; set; } = new(255, 0, 255);
    [Menu("文字背景", -1, Completed)]
    public ColorNode CompletedTextBg { get; set; } = new(0, 0, 0, 191);
    [Menu("实心圆", -1, Completed)]
    public ToggleNode CompletedFilledCircle { get; set; } = new(true);
    [Menu("填充颜色", -1, Completed)]
    public ColorNode CompletedFillColor { get; set; } = new(255, 0, 0, 60);

    [Menu("显示已完成加成", Bonus, Atlas)]
    public ToggleNode ShowBonusCompleted { get; set; } = new(true);
    [Menu("文字透明度", -1, Bonus)]
    public RangeNode<int> BonusCompletedTextTransparency { get; set; } = new(100, 0, 255);
    [Menu("文字背景", -1, Bonus)]
    public ColorNode BonusCompletedTextBg { get; set; } = new(0, 0, 0, 128);
    [Menu("实心圆", -1, Bonus)]
    public ToggleNode BonusCompletedFilledCircle { get; set; } = new(true);
    [Menu("填充颜色", -1, Bonus)]
    public ColorNode BonusCompletedFillColor { get; set; } = new(26, 230, 26, 60);

    [IgnoreMenu]
    public TextsNode MapStashAmount { get; set; } = new();
}

/// <summary>Marks maps in the inventory and stash: three of a kind to exchange, not yet completed, experience penalty. Draws on the Atlas.</summary>
internal sealed class MapsExchange : BaseSettingsPlugin<MapsExchangeSettings>
{
    public override bool WantsEntitySnapshots => false;

    const uint MainInventory = 1;
    static readonly uint Red = OverlayColors.Rgba(255, 0, 0), Yellow = OverlayColors.Rgba(255, 255, 0), Black = OverlayColors.Rgba(0, 0, 0), White = OverlayColors.Rgba(255, 255, 255);

    enum Done { No, Completed, Bonus }

    readonly record struct MapItem(string Name, int Tier, bool HasArea, Vector2 Min, Vector2 Max, uint Exchange, string Influence);

    readonly TimeCache<List<MapItem>> _items;
    GameInput _input = null!;
    AtlasSnapshot? _atlas;
    HashSet<string> _completed = [], _bonus = [];
    NodesOnScreen _shown = null!;
    readonly Dictionary<(nint, int), int> _tried = [];
    long _nextLook;

    public MapsExchange()
    {
        Name = "地图交换";
        Description = "将仓库中三张相同的地图用同一种颜色框出。地图角标：红色表示未完成，黄色表示尚未取得加成。在异界图鉴上显示地图的名称、数量和完成状态。";
        _items = new(ReadItems, 150);
    }

    public override void OnLoad() => (_input, _shown) = (new GameInput(GameController), new NodesOnScreen(GameController));

    public override void AreaChange(AreaInfo area)
    {
        _shown.Forget();
        _tried.Clear();
    }

    public override void Tick()
    {
        GameController.Server.Want(ServerTopic.Atlas);
        if (ReferenceEquals(_atlas, GameController.Server.Atlas) || GameController.Server.Atlas is not { } atlas) return;
        _atlas = atlas;
        // Maps and Atlas nodes share the name of an area, not its Id.
        _completed = Names(atlas.Completed);
        _bonus = Names(atlas.Bonus);

        HashSet<string> Names(List<string> ids)
        {
            var wanted = ids.ToHashSet();
            return [.. (atlas.Nodes ?? []).Where(n => wanted.Contains(n.Area)).Select(n => n.Name)];
        }
    }

    public override void Render()
    {
        IScreensService screens = GameController.Game.Screens;
        if (screens.IsPanelOpen(GamePanel.Inventory) || screens.IsPanelOpen(GamePanel.Stash)) DrawItems();
        if (!Settings.ShowOnAtlas || _atlas is null) return;
        if (FindAtlas(_atlas) is { } fit) DrawAtlas(_atlas, fit);
        else if (screens.IsPanelOpen(GamePanel.MapDevice) || screens.IsPanelOpen(GamePanel.AtlasPassiveTree)) DrawList(_atlas);
    }

    /// <summary>LECE has no name for the Atlas: it is a panel as big as the screen whose parts lie as the maps of the game's table.</summary>
    PassiveTree.Fit? FindAtlas(AtlasSnapshot atlas)
    {
        const long LookMs = 500;
        const int FewestParts = 50, MostTries = 3, NodesOwnParts = 100;
        if (_shown.Current() is { } fit) return fit;
        if (_shown.IsSearching || Environment.TickCount64 < _nextLook) return null;
        _nextLook = Environment.TickCount64 + LookMs;
        if (_shown.IsFound)
        {
            // It was closed.
            _shown.Forget();
            _tried.Clear();
        }
        if ((GameController.Game.Screens.GetPanelControl(GamePanel.Minimap)?.Parent ?? GameController.Game.Ui.GetRootControl()) is not { } hud) return null;
        List<Vector2> nodes = [.. atlas.Nodes.Where(n => n.Tier > 0 || n.Unique).Select(n => new Vector2(n.X, n.Y))];
        Vector2 screen = Graphics.ScreenSize;
        foreach (IUiControl panel in hud.GetChildren())
        {
            if (!panel.Visible || !GameController.TryGetScreenRect(panel.Rect, out Vector2 min, out Vector2 max) || max.X - min.X < screen.X * 0.8f || max.Y - min.Y < screen.Y * 0.8f) continue;
            IReadOnlyList<IUiControl> parts = NodesOnScreen.MostChildren(panel, NodesOwnParts);
            var key = (panel.NativeHandle, parts.Count);
            if (parts.Count < FewestParts || _tried.GetValueOrDefault(key) >= MostTries) continue;
            _tried[key] = _tried.GetValueOrDefault(key) + 1;
            _shown.Find(panel, parts, nodes, (n, c) => PassiveTree.AlignAtlas(n, c, out var pairs) is null ? null : pairs);
            break;
        }
        return null;
    }

    /// <summary>In the original's measures: a circle of 30 around each map, the name above it, at the zoom of the Atlas.</summary>
    void DrawAtlas(AtlasSnapshot atlas, PassiveTree.Fit fit)
    {
        const float FirstZoom = 5.69f, Radius = 30f;
        bool ctrl = GameController.Game.Input.IsKeyDown((ushort)GameInput.Ctrl);
        float zoom = fit.Scale / FirstZoom, radius = Radius * zoom, scale = Graphics.Scale(Settings.TextSize) * zoom;
        Vector2 screen = Graphics.ScreenSize;
        foreach (AtlasNodeLine map in atlas.Nodes)
        {
            Vector2 at = fit.Of(new Vector2(map.X, map.Y));
            if (map.Name.Contains("Realm") || at.X < 0f || at.Y < 0f || at.X > screen.X || at.Y > screen.Y || Look(map) is not { } look) continue;
            if (look.Fill is { } fill) Graphics.DrawCircle(at, radius, fill, filled: true);
            Graphics.DrawCircle(at, radius, Black, thickness: MathF.Max(1f, 3f * zoom));

            Vector2 size = Graphics.MeasureText(map.Name, scale), name = at - new Vector2(0f, radius + 15f), half = new(size.X / 2f + 2.5f, size.Y / 2f);
            Graphics.DrawBox(name - half, name + half, look.Back);
            Graphics.DrawText(map.Name, name - size / 2f, look.Text, scale);
            if (ctrl)
            {
                double share = Penalty(map.Tier);
                Label(name + new Vector2(half.X, 0f), Percent(share), PenaltyColor(share), 1f);
                Label(name - new Vector2(half.X, 0f), LevelOf(map.Tier).ToString(), White, -1f);
            }
            if (Settings.ShowAmount && Settings.MapStashAmount[map.Name] is { } amount) Label(at, amount, look.Text | 0xFF000000, 0f);
        }

        // Black box beside a place (side 1: right, -1: left) or on it.
        void Label(Vector2 at, string text, uint color, float side)
        {
            Vector2 size = Graphics.MeasureText(text, scale), half = new(size.X / 2f + 3f, size.Y / 2f), middle = at + new Vector2(side * (half.X + 2f), 0f);
            Graphics.DrawBox(middle - half, middle + half, Black);
            Graphics.DrawText(text, middle - size / 2f, color, scale);
        }
    }

    /// <summary>A map's colors by what is done; null: the player does not want to see it.</summary>
    (uint Text, uint Back, uint? Fill)? Look(AtlasNodeLine map)
    {
        var (show, alpha, back, fill, fillColor) = StateOf(map.Name) switch
        {
            Done.Bonus => (Settings.ShowBonusCompleted, Settings.BonusCompletedTextTransparency, Settings.BonusCompletedTextBg, Settings.BonusCompletedFilledCircle, Settings.BonusCompletedFillColor),
            Done.Completed => (Settings.ShowCompleted, Settings.CompletedTextTransparency, Settings.CompletedTextBg, Settings.CompletedFilledCircle, Settings.CompletedFillColor),
            _ => (Settings.ShowUnCompleted, Settings.UnCompletedTextTransparency, Settings.UnCompletedTextBg, Settings.UnCompletedFilledCircle, Settings.UnCompletedFillColor),
        };
        if (!show) return null;
        uint color = map.Tier >= 11 ? Settings.RedMapColor : map.Tier >= 6 ? Settings.YellowMapColor : Settings.WhiteMapColor;
        return (color & 0xFFFFFF | (uint)alpha.Value << 24, back, fill ? fillColor.Value : null);
    }

    List<MapItem> ReadItems()
    {
        IScreensService screens = GameController.Game.Screens;
        var items = new List<MapItem>();
        if (screens.IsPanelOpen(GamePanel.Inventory)) items.AddRange(MapsIn(MainInventory));
        if (screens.IsPanelOpen(GamePanel.Stash) && screens.ActiveStashTab is { } tab)
        {
            List<MapItem> stash = MapsIn(tab.Id);
            if (tab.Index == Settings.MapTabNode && !tab.IsGuild) Count(stash);
            items.AddRange(MarkTriples(stash));
        }
        return items;
    }

    List<MapItem> MapsIn(uint inventory)
    {
        var maps = new List<MapItem>();
        foreach (HoveredItemInfo item in GameController.Game.Inventory.GetInventoryItems(inventory))
        {
            // The class is the cheap question: the rest is only read for maps.
            if (GameController.ItemData.ClassOf(item.MetadataPath) is not ("Map" or "MapKey") || !_input.TryItemRect(item, out Vector2 min, out Vector2 max)) continue;
            ItemDetails? details = GameController.Game.Inventory.GetItemDetails(item.EntityHandle);
            string name = item.Rarity == ItemRarity.Unique && details?.ItemName is { Length: > 0 } unique ? unique : item.BaseName;
            if (name.EndsWith(" Map", StringComparison.Ordinal)) name = name[..^4];
            int keyTier = ItemFacts.TierOf(item.MetadataPath);
            maps.Add(new MapItem(name, details?.MapTier is > 0 and var tier ? tier : keyTier, keyTier == 0, min, max, 0, details is null ? "" : details.Influences.HasFlag(ItemInfluenceFlags.Shaper) ? "塑" : details.Influences.HasFlag(ItemInfluenceFlags.Elder) ? "裂" : ""));
        }
        return maps;
    }

    void Count(List<MapItem> stash)
    {
        var amounts = stash.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Count().ToString());
        foreach (string gone in Settings.MapStashAmount.Names.Where(n => !amounts.ContainsKey(n)).ToList()) Settings.MapStashAmount[gone] = null;
        foreach (var (name, amount) in amounts) Settings.MapStashAmount[name] = amount;
    }

    /// <summary>As many of each kind as make full threes, each kind in its own color.</summary>
    static IEnumerable<MapItem> MarkTriples(List<MapItem> maps)
    {
        int kind = 0;
        foreach (var same in maps.GroupBy(m => (m.Name, m.Tier)))
        {
            int marked = same.Count() / 3 * 3;
            uint color = marked > 0 ? KindColor(kind++) : 0;
            foreach (var (map, i) in same.Select((m, i) => (m, i))) yield return map with { Exchange = i < marked ? color : 0 };
        }
    }

    /// <summary>Colors far apart on the color wheel, for any number of kinds.</summary>
    static uint KindColor(int kind)
    {
        const float GoldenAngle = 0.618034f;
        float hue = kind * GoldenAngle % 1f * 6f;
        return OverlayColors.Rgba(Part(0f), Part(4f), Part(2f));

        byte Part(float offset) => (byte)(255f * Math.Clamp(MathF.Abs((hue + offset) % 6f - 3f) - 1f, 0f, 1f));
    }

    void DrawItems()
    {
        bool tooltip = GameController.TryGetItemTooltip(out Vector2 tipMin, out Vector2 tipMax);
        foreach (MapItem map in _items.Value)
        {
            if (map.Exchange != 0)
            {
                var inset = new Vector2(Settings.BordersWidth / 2f + Settings.Spacing);
                Graphics.DrawFrame(map.Min + inset, map.Max - inset, map.Exchange, Settings.BordersWidth);
            }
            if (tooltip && map.Min.X < tipMax.X && map.Max.X > tipMin.X && map.Min.Y < tipMax.Y && map.Max.Y > tipMin.Y) continue;
            Done done = StateOf(map.Name);
            if (map.HasArea && _atlas is not null && done != Done.Bonus)
            {
                float size = (map.Max.X - map.Min.X) / 3f;
                Vector2 corner = map.Min + new Vector2(3f);
                Graphics.DrawTriangle(corner, corner + new Vector2(size, 0f), corner + new Vector2(0f, size), done == Done.No ? Red : Yellow);
            }
            if (map.Influence.Length > 0)
            {
                var tag = new Vector2(map.Max.X - 25f, map.Max.Y - 17f);
                Graphics.DrawBox(tag, map.Max, Black);
                Graphics.DrawText(map.Influence, tag + new Vector2(12.5f, 1f), Yellow, Graphics.Scale(15), FontAlign.Center);
            }
            if (!Settings.ShowPenalty || map.Tier <= 0) continue;
            double share = Penalty(map.Tier);
            float scale = Graphics.Scale(20);
            string text = $" {Percent(share)} ";
            Vector2 textSize = Graphics.MeasureText(text, scale), at = new((map.Min.X + map.Max.X - textSize.X) / 2f, map.Max.Y - textSize.Y - 3f);
            Graphics.DrawBox(at, at + textSize, Black);
            Graphics.DrawText(text, at, PenaltyColor(share), scale);
        }
    }

    Done StateOf(string map) => _bonus.Contains(map) ? Done.Bonus : _completed.Contains(map) ? Done.Completed : Done.No;

    static int LevelOf(int tier) => 67 + tier;

    double Penalty(int tier) => MiscInformation.LevelPenalty(GameController.Game.Player.GetIdentity()?.Level ?? 1, LevelOf(tier));

    static string Percent(double share) => $"{Math.Round(share * 100)}%";

    static uint PenaltyColor(double share) => OverlayColors.Rgba((byte)(255 * (1 - share)), (byte)(200 * share), 0);

    void DrawList(AtlasSnapshot atlas)
    {
        IOverlayDraw ui = Graphics.LowLevel;
        bool ctrl = GameController.Game.Input.IsKeyDown((ushort)GameInput.Ctrl);
        bool open = true;
        if (Graphics.BeginWindow("地图###MapsExchangeAtlas", ref open, 340f, 600f))
        {
            ui.SetWindowFontScale(Graphics.Scale(16));
            ui.Text($"已完成 {_completed.Count}   加成 {_bonus.Count}   共 {atlas.Nodes.Count}");
            ui.BeginTable("maps", ctrl ? 5 : 3);
            ui.TableSetupColumn("地图");
            ui.TableSetupColumn("阶级");
            ui.TableSetupColumn("仓库中数量");
            if (ctrl)
            {
                ui.TableSetupColumn("等级");
                ui.TableSetupColumn("经验");
            }
            ui.TableHeadersRow();
            foreach (AtlasNodeLine map in atlas.Nodes.OrderBy(n => n.Tier).ThenBy(n => n.Name, StringComparer.Ordinal))
            {
                if (Look(map) is not { } look) continue;
                uint color = look.Text;
                ui.TableNextRow();
                ui.TableNextColumn();
                ui.TableSetBgColor(OverlayTableBgTarget.RowBg1, look.Back);
                if (look.Fill is { } fill) ui.TableSetBgColor(OverlayTableBgTarget.CellBg, fill);
                ui.TextColored(color, map.Name);
                ui.TableNextColumn();
                ui.TextColored(color, map.Unique ? "传奇" : map.Tier.ToString());
                ui.TableNextColumn();
                if (Settings.ShowAmount && Settings.MapStashAmount[map.Name] is { } amount) ui.TextColored(White, amount);
                if (!ctrl) continue;
                ui.TableNextColumn();
                ui.Text(LevelOf(map.Tier).ToString());
                ui.TableNextColumn();
                double share = Penalty(map.Tier);
                ui.TextColored(PenaltyColor(share), Percent(share));
            }
            ui.EndTable();
        }
        Graphics.EndWindow();
        if (!open) Settings.ShowOnAtlas.Value = false;
    }
}
