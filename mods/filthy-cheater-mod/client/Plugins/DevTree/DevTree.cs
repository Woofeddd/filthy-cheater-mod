using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class DevSetting : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("切换窗口", "启用后由快捷键显示或隐藏窗口；关闭时，只要插件处于开启状态，窗口就始终显示。")]
    public ToggleNode ToggleWindow { get; set; } = new(false);
    [IgnoreMenu]
    public ToggleNode ToggleWindowState { get; set; } = new(true);
    [Menu("切换窗口快捷键")]
    public HotkeyNode ToggleWindowKey { get; set; } = new("Num9");
    [Menu("调试附近实体")]
    public HotkeyNode DebugNearestEnts { get; set; } = new("Num6");
    [Menu("调试悬停物品")]
    public HotkeyNode DebugHoverItem { get; set; } = new("Num5");
    [Menu("附近实体范围")]
    public RangeNode<int> NearestEntsRange { get; set; } = new(300, 1, 2000);
    [Menu("集合数量上限")]
    public RangeNode<int> LimitForCollection { get; set; } = new(500, 2, 5000);
    [Menu("限制绘制条目", 1)]
    public ToggleNode LimitEntriesDrawn { get; set; } = new(true);
    [Menu("绘制条目上限", -1, 1)]
    public RangeNode<int> EntriesDrawLimit { get; set; } = new(500, 1, 5000);
}

/// <summary>For who writes plugins: looks into the objects a plugin gets, the entities around and the game's UI.</summary>
internal sealed class DevTree : BaseSettingsPlugin<DevSetting>
{
    const string All = "All";
    static readonly string[] Rarities = [.. Enum.GetNames<ItemRarity>(), All];
    static readonly string[] RarityNames = [.. Rarities[..^1].Select(r => r switch { "Normal" => "普通", "Magic" => "魔法", "Rare" => "稀有", "Unique" => "传奇", "Unknown" => "未知", _ => r }), "全部"];
    static readonly uint Orange = OverlayColors.Rgba(255, 165, 0), Red = OverlayColors.Rgba(255, 60, 60), Yellow = OverlayColors.Rgba(255, 255, 0),
        Black = OverlayColors.Rgba(0, 0, 0), SlateGray = OverlayColors.Rgba(47, 79, 79), White = OverlayColors.Rgba(255, 255, 255), Clear = 0;

    readonly Dictionary<string, object> _objects = [];
    readonly Dictionary<string, int> _skips = [];
    List<WorldEntitySnapshot> _entities = [];
    string _filter = "", _address = "";
    int _rarity = Rarities.Length - 1, _entries;

    public DevTree()
    {
        Name = "开发树";
        Description = "显示插件能够读取的内容：以树状呈现的游戏对象、周围的实体，以及鼠标所指的界面。点击数值即可复制。";
    }

    public override void OnLoad()
    {
        Settings.ToggleWindowKey.OnPressed += () =>
        {
            if (Settings.Enable && Settings.ToggleWindow) Settings.ToggleWindowState.Value = !Settings.ToggleWindowState;
        };
        Settings.DebugNearestEnts.OnPressed += () => { if (Settings.Enable) FindEntities(); };
        Settings.DebugHoverItem.OnPressed += () =>
        {
            IHoverService hover = GameController.Game.Hover;
            if (Settings.Enable && hover.HoveredControl is { } control) _objects["Stored UIHover"] = new { Hover = control, HoverLikeItem = HoveredDetails() };
        };
    }

    public override bool Initialise()
    {
        InitObjects();
        return true;
    }

    public override void AreaChange(AreaInfo area)
    {
        _entities = [];
        _skips.Clear();
        InitObjects();
    }

    void InitObjects()
    {
        _objects.Clear();
        _objects["GameController"] = GameController;
        _objects["Game"] = GameController.Game;
        _objects["ServerData"] = GameController.Server;
        _objects["Plugins"] = Plugins;
    }

    ItemDetails? HoveredDetails() => GameController.Game.Hover.HoveredItem is { } item ? GameController.Game.Inventory.GetItemDetails(item.EntityHandle) : null;

    void FindEntities()
    {
        EntityListWrapper list = GameController.EntityListWrapper;
        _entities = [.. GameController.Entities.Where(e => list.Distance(e) < Settings.NearestEntsRange
            && (_rarity == Rarities.Length - 1 || (int)e.Rarity == _rarity)
            && (_filter.Length == 0 || $"{e.EntityHandle:X}".Equals(_filter, StringComparison.OrdinalIgnoreCase) || e.MetadataPath.Contains(_filter, StringComparison.OrdinalIgnoreCase) || e.EntityId.ToString() == _filter)).OrderBy(list.Distance)];
    }

    void CheckAddress()
    {
        if (!nint.TryParse(_address.Trim(), System.Globalization.NumberStyles.HexNumber, null, out nint wanted)) return;
        if (GameController.Game.Ui.GetRootControl() is { } root && PathTo(root, wanted) is { } path) LogMessage($"是界面元素！从根控件开始的路径：[{string.Join(", ", path)}]");
        else LogMessage("不是界面元素！");
    }

    /// <summary>The way to the control at an address, as the numbers of the children; null: there is none.</summary>
    internal static List<int>? PathTo(IUiControl root, nint wanted)
    {
        const int Most = 100_000;
        var open = new Queue<(IUiControl Control, int[] Path)>([(root, [])]);
        for (int seen = 0; seen < Most && open.TryDequeue(out var next); seen++)
        {
            if (next.Control.NativeHandle == wanted) return [.. next.Path];
            int i = 0;
            foreach (IUiControl child in next.Control.GetChildren()) open.Enqueue((child, [.. next.Path, i++]));
        }
        return null;
    }

    public override void Render()
    {
        if (Settings.ToggleWindow && !Settings.ToggleWindowState) return;
        IOverlayDraw ui = Graphics.LowLevel;
        bool open = true;
        _entries = 0;
        if (Graphics.BeginWindow($"{Name}###{Name}", ref open, 700f, 600f)) DrawWindow(ui);
        Graphics.EndWindow();
        if (open) return;
        if (Settings.ToggleWindow) Settings.ToggleWindowState.Value = false;
        else Settings.Enable.Value = false;
    }

    void DrawWindow(IOverlayDraw ui)
    {
        if (ui.Button("重新加载")) InitObjects();
        ui.SameLine();
        ui.SetNextItemWidth(200f);
        ui.InputText("筛选", ref _filter, null, 128);
        ui.SameLine();
        ui.SetNextItemWidth(128f);
        ui.Combo("稀有度", ref _rarity, RarityNames);
        ui.SameLine();
        if (ui.Button("调试周围实体")) FindEntities();

        ui.SetNextItemWidth(128f);
        ui.InputText("界面对象地址", ref _address, null, 32);
        ui.SameLine();
        if (ui.Button("检查")) CheckAddress();

        foreach (var (name, value) in _objects) Branch(ui, ObjectLabel(name), () => value);
        Branch(ui, "玩家", () => GameController.Player);
        Branch(ui, "背包", () => GameController.Game.Inventory.GetInventory(1));
        Branch(ui, "背包面板", () => GameController.Game.Screens.GetPanelControl(GamePanel.Inventory));
        Branch(ui, "地面物品", () => GameController.Entities.Where(e => e.IsWorldItem).ToList());
        Branch(ui, "区域", () => GameController.Area);
        Branch(ui, "悬停界面元素", () => GameController.Game.Hover.HoveredControl);
        Branch(ui, "悬停界面元素（按物品解析）", HoveredDetails);
        Branch(ui, "仅可见的游戏内界面", () => GameController.Game.Ui.GetRootControl()?.GetChildren().Where(c => c.Visible).ToList());
        if (_entities.Count == 0) return;
        if (ui.BeginTreeNode($"实体 {_entities.Count}###Entities"))
        {
            CameraState camera = GameController.Game.Camera.GetState();
            foreach (var (entity, i) in _entities.Take(Limit).Select((e, i) => (e, i)))
            {
                WorldEntitySnapshot now = GameController.EntityListWrapper.GetEntityById(entity.EntityId) ?? entity;
                bool isOpen = ui.BeginTreeNode($"[{i}] {now.MetadataPath}###{now.EntityId}");
                bool hovered = ui.IsItemHovered();
                if (isOpen) Members(ui, now);
                ui.EndTreeNode();
                if (!camera.TryProjectWorldToScreen(now.Position.X, now.Position.Y, now.Position.Z, out float x, out float y)) continue;
                Graphics.DrawBox(new Vector2(x - 9f, y - 9f), new Vector2(x + 18f, y + 9f), hovered ? SlateGray : Black);
                Graphics.DrawText(i.ToString(), new Vector2(x - 6f, y - 8f), White);
            }
        }
        ui.EndTreeNode();
    }

    int Limit => Settings.LimitForCollection;

    static string ObjectLabel(string name) => name switch
    {
        "GameController" => "游戏控制器",
        "Game" => "游戏",
        "ServerData" => "服务器数据",
        "Plugins" => "插件",
        "Stored UIHover" => "已保存的悬停界面",
        _ => name,
    };

    /// <summary>A line that opens; its content is only read while it is open.</summary>
    void Branch(IOverlayDraw ui, string label, Func<object?> read, string? id = null)
    {
        bool isOpen = ui.BeginTreeNode(id is null ? label : $"{label}###{id}");
        if (isOpen)
        {
            try { Debug(ui, read()); }
            catch (Exception e) { ui.TextColored(Red, Cut((e as TargetInvocationException)?.InnerException?.Message ?? e.Message)); }
        }
        ui.EndTreeNode();
    }

    void Debug(IOverlayDraw ui, object? value)
    {
        switch (value)
        {
            case null: ui.TextColored(Red, "空值"); break;
            case var simple when IsSimple(simple.GetType()): Copy(ui, simple); break;
            case IEnumerable list: Items(ui, list); break;
            default: Members(ui, value); break;
        }
    }

    void Items(IOverlayDraw ui, IEnumerable list)
    {
        string key = $"{RuntimeHelpers.GetHashCode(list)}";
        int skip = _skips.GetValueOrDefault(key), index = -1, shown = 0;
        ui.SetNextItemWidth(100f);
        if (ui.InputInt($"跳过##{key}", ref skip, 1)) _skips[key] = Math.Max(0, skip);
        foreach (object? item in list)
        {
            if (++index < skip) continue;
            if (++shown > Limit || !Room())
            {
                ui.TextDisabled("...");
                break;
            }
            if (item is null || IsSimple(item.GetType())) Row(ui, $"[{index}]", item);
            else Node(ui, $"[{index}] {Title(item)}", item, $"{index}");
        }
        if (index < 0) ui.TextColored(Red, "[空]");
    }

    void Members(IOverlayDraw ui, object value)
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance, Every = Public | BindingFlags.NonPublic;
        Type type = value.GetType();
        ui.PushId(RuntimeHelpers.GetHashCode(value));
        if (value is IUiControl control)
        {
            FrameOnHover(ui, control);
            Branch(ui, "获取子控件", () => control.GetChildren().ToList());
        }
        ui.BeginTabBar("Tabs");
        ui.BeginTabItem("属性");
        foreach (PropertyInfo p in type.GetProperties(Public).Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && !p.PropertyType.IsByRefLike && !p.PropertyType.IsByRef)
            .OrderBy(p => !IsSimple(p.PropertyType)).ThenBy(p => p.Name, StringComparer.Ordinal))
        {
            Member(ui, p.Name, p.PropertyType, () => p.GetValue(value));
        }
        ui.EndTabItem();
        ui.BeginTabItem("字段");
        foreach (FieldInfo f in type.GetFields(Every).Where(f => !f.Name.StartsWith('<')).OrderBy(f => f.Name, StringComparer.Ordinal)) Member(ui, f.Name, f.FieldType, () => f.GetValue(value));
        ui.EndTabItem();
        ui.EndTabBar();
        ui.PopId();
    }

    void Member(IOverlayDraw ui, string name, Type type, Func<object?> read)
    {
        if (!Room()) return;
        // Only simple values are read unasked: a getter may be a long list or a call into the game.
        if (!IsSimple(type))
        {
            Branch(ui, $"{name} : {TypeName(type)}", read, name);
            return;
        }
        try { Row(ui, name, read()); }
        catch (Exception e) { Row(ui, name, (e as TargetInvocationException)?.InnerException?.Message ?? e.Message); }
    }

    bool Room() => !Settings.LimitEntriesDrawn || _entries++ < Settings.EntriesDrawLimit;

    void Node(IOverlayDraw ui, string label, object item, string id)
    {
        bool isOpen = ui.BeginTreeNode($"{label}###{id}");
        if (item is IUiControl control) FrameOnHover(ui, control);
        if (isOpen) Debug(ui, item);
        ui.EndTreeNode();
    }

    void FrameOnHover(IOverlayDraw ui, IUiControl control)
    {
        if (!ui.IsItemHovered()) return;
        foreach (IUiControl shown in control.GetChildren().Take(Limit).Prepend(control))
        {
            if (GameController.TryGetScreenRect(shown.Rect, out Vector2 min, out Vector2 max)) Graphics.DrawFrame(min, max, Yellow);
        }
    }

    static void Row(IOverlayDraw ui, string name, object? value)
    {
        ui.Text($"{name}: ");
        ui.SameLine();
        if (value is null) ui.TextColored(Red, "空值");
        else Copy(ui, value, name);
    }

    static void Copy(IOverlayDraw ui, object value, string id = "")
    {
        string text = value is nint address ? $"{address:X}" : value.ToString() ?? "";
        ui.PushStyleColor(OverlayStyleColor.Text, Orange);
        ui.PushStyleColor(OverlayStyleColor.Button, Clear);
        ui.CopyButton($"{Cut(text)}##{id}", text);
        ui.PopStyleColor(2);
    }

    static string Title(object item) => item switch
    {
        WorldEntitySnapshot e => e.MetadataPath,
        HoveredItemInfo i => i.BaseName,
        IUiControl c => Cut($"{c.ControlType} {c.Id} {c.Text}"),
        // A record writes itself out, another class only its name.
        _ => Cut(item.ToString() ?? TypeName(item.GetType())),
    };

    static string Cut(string text)
    {
        const int Longest = 120;
        text = text.ReplaceLineEndings(" ").Replace("##", "# ");
        return text.Length > Longest ? text[..Longest] + "..." : text;
    }

    internal static string TypeName(Type type) => type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>" : type.Name;

    internal static bool IsSimple(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(Vector2) || type == typeof(Vector3)
            || type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(Guid);
    }
}
