using System.Collections;
using System.Numerics;
using System.Text.Json;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class StashieSettings : ISettings
{
    [Menu("设置", 500)]
    public EmptyNode Settings { get; set; } = new();
    [Menu("需要快捷键", "关闭：打开仓库后立即存入物品。", -1, 500)]
    public ToggleNode RequireHotkey { get; set; } = new(true);
    [Menu("快捷键", -1, 500)]
    public HotkeyNode DropHotkey { get; set; } = new("F3");
    [Menu("使用方向键", "用左右方向键切换仓库页。关闭，或切换失败时：立即切换。", -1, 500)]
    public ToggleNode UseArrow { get; set; } = new(true);
    [Menu("额外延迟", "觉得太快了？那就增加延迟（毫秒）。", -1, 500)]
    public RangeNode<int> ExtraDelay { get; set; } = new(0, 0, 2000);
    [Menu("完成后前往仓库页", "所有物品都放入对应仓库页之后。", -1, 500)]
    public ToggleNode VisitTabWhenDone { get; set; } = new(false);
    [Menu("仓库页（序号）", -1, 500)]
    public RangeNode<int> TabToVisitWhenDone { get; set; } = new(0, 0, 40);
    [Menu("鼠标移动步数", "从一个物品移到下一个物品所用的帧数。0：立即。", -1, 500)]
    public RangeNode<int> MouseSpeed { get; set; } = new(0, 0, 50);
    [Menu("补充通货", 600)]
    public ToggleNode RefillCurrency { get; set; } = new(false);
    [Menu("允许持有更多", "关闭：背包其他位置的同种通货也计入持有量，超出部分会放回通货页。", -1, 600)]
    public ToggleNode AllowHaveMore { get; set; } = new(false);
    [IgnoreMenu]
    public TextNode CurrencyStashTab { get; set; } = new();
    /// <summary>Filter name to stash tab id, refill name to amount.</summary>
    [IgnoreMenu]
    public TextsNode CustomFilterOptions { get; set; } = new();
    [IgnoreMenu]
    public TextsNode CustomRefillOptions { get; set; } = new();
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>Sorts the inventory into the stash by the player's filters, and refills currency stacks from it.</summary>
internal sealed class Stashie : BaseSettingsPlugin<StashieSettings>
{
    public override bool WantsEntitySnapshots => false;

    const uint MainInventory = 1;
    const int Columns = 12, Rows = 5, DefaultAmount = 15;
    const long LimitMs = 15000;
    const string Work = "存入仓库", FilterFile = "FitersConfig.txt", RefillFile = "RefillCurrency.txt", CellFile = "IgnoredCells.json", Ignore = "忽略";
    static readonly uint Green = OverlayColors.Rgba(0, 255, 6);
    const string DefaultFilters = """
        // Name: conditions :Submenu (the submenu only groups the lines in the menu)
        // , between conditions is AND, | is OR
        // Text:   classname, basename, path, rarity               with  =  !=  ^ (contains)  !^ (contains not)
        // Number: itemquality, ilvl, tier, sockets, links         with  =  !=  >  <  >=  <=
        // Yes/no: identified, Elder, Shaper, Fractured            with  ! in front for not
        Essences:      ClassName=StackableCurrency,BaseName^Essence                  :Default Tabs
        Currency:      ClassName^Currency                                            :Default Tabs
        Unique Maps:   ClassName=Map,Rarity=Unique                                   :Default Tabs
        Maps:          ClassName=Map                                                 :Default Tabs
        Fragments:     ClassName=MapFragment                                         :Default Tabs
        Divination:    ClassName=DivinationCard                                      :Default Tabs
        Quality Gems:  ClassName^Skill Gem,ItemQuality>0                             :Vendor Recipes
        Gems:          ClassName^Skill Gem                                           :Default Tabs
        Uniques:       Rarity=Unique                                                 :Default Tabs
        Quality Flasks: ClassName^Flask,ItemQuality>0                                :Vendor Recipes
        Flasks:        ClassName^Flask                                               :Default Tabs
        Chisel Recipe: BaseName=Stone Hammer|BaseName=Rock Breaker,ItemQuality=20    :Vendor Recipes
        Jewels:        ClassName^Jewel                                               :Default Tabs
        Talismans:     ClassName=Amulet,BaseName^Talisman                            :Default Tabs
        Sorcerer Boots: BaseName=Sorcerer Boots,Rarity=Normal                        :Chance Items
        Leather Belt:  BaseName=Leather Belt,Rarity=Normal                           :Chance Items
        Weapons:       !identified,Rarity=Rare,ilvl>=60,ClassName^Two Hand|ClassName^One Hand|ClassName=Bow|ClassName^Staff|ClassName=Sceptre|ClassName=Wand|ClassName^Dagger|ClassName=Claw|ClassName=Shield :Chaos Recipe
        Gloves:        !identified,Rarity=Rare,ilvl>=60,ClassName=Gloves             :Chaos Recipe
        Boots:         !identified,Rarity=Rare,ilvl>=60,ClassName=Boots              :Chaos Recipe
        Helmets:       !identified,Rarity=Rare,ilvl>=60,ClassName=Helmet             :Chaos Recipe
        Body Armours:  !identified,Rarity=Rare,ilvl>=60,ClassName=Body Armour        :Chaos Recipe
        Belts:         !identified,Rarity=Rare,ilvl>=60,ClassName=Belt               :Chaos Recipe
        Jewellery:     !identified,Rarity=Rare,ilvl>=60,ClassName=Ring|ClassName=Amulet :Chaos Recipe

        """;
    const string DefaultRefills = """
        // MenuName: BaseName, StackSize, InventoryX, InventoryY
        Portal Scrolls: Portal Scroll, 40, 12, 1
        Scrolls of Wisdom: Scroll of Wisdom, 40, 12, 2
        // Chances: Orb of Chance, 20, 12, 3

        """;

    // Display-only captions for the original English default files. The English names stay the
    // filter/refill identifiers (and CustomFilterOptions/CustomRefillOptions keys), so existing
    // settings and edited files keep working unchanged.
    static readonly Dictionary<string, string> FilterLabels = new()
    {
        ["Essences"] = "精华", ["Currency"] = "通货", ["Unique Maps"] = "传奇地图", ["Maps"] = "地图",
        ["Fragments"] = "碎片", ["Divination"] = "命运卡", ["Quality Gems"] = "品质宝石", ["Gems"] = "宝石",
        ["Uniques"] = "传奇", ["Quality Flasks"] = "品质药剂", ["Flasks"] = "药剂", ["Chisel Recipe"] = "制图钉配方",
        ["Jewels"] = "珠宝", ["Talismans"] = "魔符", ["Sorcerer Boots"] = "术士长靴", ["Leather Belt"] = "皮革腰带",
        ["Weapons"] = "武器", ["Gloves"] = "手套", ["Boots"] = "鞋子", ["Helmets"] = "头盔",
        ["Body Armours"] = "胸甲", ["Belts"] = "腰带", ["Jewellery"] = "首饰",
    };
    static readonly Dictionary<string, string> SubmenuLabels = new()
    {
        ["Default Tabs"] = "默认仓库页", ["Vendor Recipes"] = "商人配方", ["Chance Items"] = "机会石物品", ["Chaos Recipe"] = "混沌石配方",
    };
    static readonly Dictionary<string, string> RefillLabels = new()
    {
        ["Portal Scrolls"] = "传送卷轴", ["Scrolls of Wisdom"] = "知识卷轴", ["Chances"] = "机会石",
    };

    internal static string FilterLabel(string name) => FilterLabels.GetValueOrDefault(name, name);
    internal static string SubmenuLabel(string name) => SubmenuLabels.GetValueOrDefault(name, name);
    internal static string RefillLabel(string name) => RefillLabels.GetValueOrDefault(name, name);

    readonly record struct Drop(HoveredItemInfo Item, int Tab);

    readonly TimeCache<List<(int Index, uint Id, string Name)>> _tabs;
    List<StashFilter> _filters = [];
    List<StashRefill> _refills = [];
    int[][] _ignored = [];
    GameInput _input = null!;
    Coroutine? _work;
    long _started;
    bool _wasOpen, _taken;

    public Stashie()
    {
        Name = "自动存仓";
        Description = $"将物品存入你在下方选择的仓库页。自定义筛选规则：{FilterFile}；要忽略的格子：{CellFile}；两者都位于插件文件夹中。";
        _tabs = new(ReadTabs, 1000);
    }

    public override void OnLoad()
    {
        _input = new GameInput(GameController);
        LoadFiles();
    }

    public override void OnUnload() => _input.ReleaseAll();

    public override void AreaChange(AreaInfo area)
    {
        if (area.IsHideout) LoadIgnoredCells();
    }

    void LoadFiles()
    {
        _filters = [];
        foreach (string line in ConfigFile.ReadLines(this, FilterFile, DefaultFilters))
        {
            if (StashFilter.Parse(line, out string error) is { } filter) _filters.Add(filter);
            else LogError($"{FilterFile}：{error}：{line}");
        }
        _refills = [];
        foreach (string line in ConfigFile.ReadLines(this, RefillFile, DefaultRefills))
        {
            if (StashRefill.Parse(line) is { } refill) _refills.Add(refill);
            else LogError($"{RefillFile}：格式应为 \"Name: BaseName, StackSize, X (1-12), Y (1-5)\"：{line}");
        }
        LoadIgnoredCells();
    }

    void LoadIgnoredCells()
    {
        string path = Path.Combine(DirectoryFullName, CellFile);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<int[][]>(File.ReadAllText(path)) is { Length: Rows } cells && cells.All(r => r?.Length == Columns))
            {
                _ignored = cells;
                return;
            }
            if (File.Exists(path)) LogError($"{CellFile} 不是 {Rows} 行、每行 {Columns} 个数字：最后一列保持不变");
        }
        catch (JsonException e) { LogError($"{CellFile}：{e.Message}：最后一列保持不变"); }
        _ignored = [.. Enumerable.Range(0, Rows).Select(_ => Enumerable.Range(1, Columns).Select(x => x == Columns ? 1 : 0).ToArray())];
        if (!File.Exists(path)) File.WriteAllText(path, $"[\n{string.Join(",\n", _ignored.Select(r => $"[{string.Join(", ", r)}]"))}\n]\n");
    }

    List<(int, uint, string)> ReadTabs()
    {
        var tabs = new List<(int, uint, string)>();
        var seen = new Dictionary<string, int>();
        foreach (StashTabInfo tab in GameController.Game.Inventory.GetStashTabs(StashMode.Personal).Where(t => t.Type != StashTabType.Folder).OrderBy(t => t.Index))
        {
            int again = seen[tab.Name] = seen.GetValueOrDefault(tab.Name) + 1;
            tabs.Add((tab.Index, tab.Id, again == 1 ? tab.Name : $"{tab.Name} ({again})"));
        }
        return tabs;
    }

    /// <summary>The index of the tab a setting names by its id; -1: none.</summary>
    int TabOf(string? id) => _tabs.Value.FindIndex(t => t.Id.ToString() == id) is >= 0 and var i ? _tabs.Value[i].Index : -1;

    public override void DrawSettings()
    {
        base.DrawSettings();
        IOverlayDraw ui = Graphics.LowLevel;
        string[] names = [Ignore, .. _tabs.Value.Select(t => t.Name)];
        if (Combo("通货仓库页", Settings.CurrencyStashTab.Value) is { } currency) Settings.CurrencyStashTab.Value = currency;
        foreach (StashRefill refill in _refills)
        {
            int amount = Amount(refill);
            ui.SetNextItemWidth(200f);
            if (ui.SliderInt($"{RefillLabel(refill.MenuName)}###{refill.MenuName}", ref amount, 0, refill.StackSize)) Settings.CustomRefillOptions[refill.MenuName] = amount.ToString();
        }
        ui.Separator();
        if (ui.Button("重新加载文件")) LoadFiles();
        if (_tabs.Value.Count == 0) ui.TextDisabled("请先打开一次仓库，之后即可在此选择仓库页。");
        foreach (var group in _filters.GroupBy(f => f.Submenu))
        {
            if (group.Key.Length > 0) ui.TextColored(Green, SubmenuLabel(group.Key));
            foreach (StashFilter filter in group)
            {
                if (Combo(FilterLabel(filter.Name), Settings.CustomFilterOptions[filter.Name], filter.Name) is { } tab) Settings.CustomFilterOptions[filter.Name] = tab.Length == 0 ? null : tab;
            }
        }

        // The chosen tab's id, "" for Ignore, null: unchanged.
        string? Combo(string label, string? id, string? key = null)
        {
            int index = _tabs.Value.FindIndex(t => t.Id.ToString() == id) + 1;
            ui.SetNextItemWidth(200f);
            if (!ui.Combo($"{label}###{key ?? label}", ref index, names)) return null;
            return index <= 0 || index > _tabs.Value.Count ? "" : _tabs.Value[index - 1].Id.ToString();
        }
    }

    int Amount(StashRefill refill) => int.TryParse(Settings.CustomRefillOptions[refill.MenuName], out int n) ? Math.Clamp(n, 0, refill.StackSize) : Math.Min(DefaultAmount, refill.StackSize);

    public override void Tick()
    {
        IScreensService screens = GameController.Game.Screens;
        bool open = screens.IsPanelOpen(GamePanel.Inventory) && screens.IsPanelOpen(GamePanel.Stash) && screens.ActiveStashTab is { IsGuild: false };
        bool start = Settings.DropHotkey.PressedOnce() || (!Settings.RequireHotkey && open && !_wasOpen);
        _wasOpen = open;
        if (_work is { IsDone: true })
        {
            _input.ReleaseAll();
            _work = null;
        }
        if (_work is not null)
        {
            if (!open) Stop("仓库已关闭");
            else if (Environment.TickCount64 - _started > LimitMs) Stop("耗时超过 15 秒");
        }
        else if (start && open)
        {
            _started = Environment.TickCount64;
            _work = GameController.MainRunner.Run(Process(), this, Work);
        }
    }

    public override void OnSettingsChanged()
    {
        if (!Settings.Enable && _work is not null) Stop("已关闭");
    }

    void Stop(string why)
    {
        _work?.Done();
        _work = null;
        _input.ReleaseAll();
        LogError($"已停止：{why}");
    }

    WaitTime Delay => new(40 + Settings.ExtraDelay);

    IEnumerator Process()
    {
        const int Rounds = 2;
        Vector2 before = _input.Position;
        List<Drop> drops = Parse();
        if (drops.Count > 0)
        {
            PublishEvent("stashie_start_drop_items");
            for (int round = 0; round < Rounds && drops.Count > 0; round++)
            {
                yield return DropAll(drops);
                yield return Delay;
                drops = Parse();
            }
            PublishEvent("stashie_stop_drop_items");
            if (drops.Count > 0) LogMessage($"有 {drops.Count} 件物品未能放入");
        }
        if (Settings.RefillCurrency) yield return Refill();
        if (Settings.VisitTabWhenDone) yield return SwitchTo(Settings.TabToVisitWhenDone);
        yield return _input.Move(before);
    }

    /// <summary>What the filters send into a tab; the first filter that fits and has a tab counts.</summary>
    List<Drop> Parse()
    {
        var drops = new List<Drop>();
        foreach (HoveredItemInfo item in GameController.Game.Inventory.GetInventoryItems(MainInventory))
        {
            if (item.GridX is < 0 or >= Columns || item.GridY is < 0 or >= Rows || _ignored[item.GridY][item.GridX] != 0) continue;
            if (Settings.RefillCurrency && _refills.Any(r => (r.X, r.Y) == (item.GridX, item.GridY))) continue;
            ItemFacts facts = ItemFacts.Of(GameController, item);
            int tab = _filters.Select(f => (Filter: f, Tab: TabOf(Settings.CustomFilterOptions[f.Name]))).FirstOrDefault(f => f.Tab >= 0 && f.Filter.Matches(facts), (null!, -1)).Tab;
            if (tab >= 0) drops.Add(new Drop(item, tab));
        }
        return drops;
    }

    int CurrentTab => GameController.Game.Screens.ActiveStashTab?.Index ?? -1;

    IEnumerator DropAll(List<Drop> drops)
    {
        int current = CurrentTab;
        foreach (var tab in drops.GroupBy(d => d.Tab).OrderByDescending(g => g.Key == current).ThenBy(g => g.Key))
        {
            yield return SwitchTo(tab.Key);
            if (CurrentTab != tab.Key) continue;
            foreach (Drop drop in tab)
            {
                if (!_input.TryItemRect(drop.Item, out Vector2 min, out Vector2 max))
                {
                    LogError($"无法在屏幕上找到 {drop.Item.BaseName}");
                    yield break;
                }
                yield return _input.Move((min + max) / 2f, Settings.MouseSpeed);
                // Only now, and only while it is clicked: a held Ctrl would change the player's own clicks.
                _input.Hold(GameInput.Ctrl);
                _input.Click((min + max) / 2f);
                yield return new WaitRender(2);
                _input.ReleaseAll();
                yield return Delay;
            }
            PublishEvent("stashie_finish_drop_items_to_stash_tab");
        }
    }

    IEnumerator SwitchTo(int tab)
    {
        const int LoadMs = 2000;
        if (CurrentTab == tab) yield break;
        if (Settings.UseArrow) yield return ArrowTo(tab);
        if (CurrentTab == tab) yield break;
        if (!GameController.Game.Inventory.SelectStashTab(tab))
        {
            LogError($"不存在序号为 {tab} 的仓库页");
            yield break;
        }
        long until = Environment.TickCount64 + LoadMs;
        yield return new WaitFunction(() => CurrentTab != tab && Environment.TickCount64 < until);
        yield return Delay;
    }

    /// <summary>As a player would: from tab to tab. The tabs are in the order of the game, folders left out.</summary>
    IEnumerator ArrowTo(int tab)
    {
        const int Tries = 3;
        for (int i = 0; i < Tries && CurrentTab != tab; i++)
        {
            int from = _tabs.Value.FindIndex(t => t.Index == CurrentTab), to = _tabs.Value.FindIndex(t => t.Index == tab);
            if (from < 0 || to < 0) yield break;
            for (int step = Math.Abs(to - from); step > 0; step--)
            {
                _input.Press(to > from ? GameInput.Right : GameInput.Left);
                yield return Delay;
            }
            yield return Delay;
        }
    }

    /// <summary>Takes a stack or a part of it onto the cursor; false in <see cref="_taken"/>: that failed.</summary>
    IEnumerator Take(HoveredItemInfo stack, int amount)
    {
        const int PickUpMs = 1000;
        _taken = false;
        if (!_input.TryItemRect(stack, out Vector2 min, out Vector2 max)) yield break;
        Vector2 at = (min + max) / 2f;
        yield return _input.Move(at, Settings.MouseSpeed);
        if (amount < stack.StackSize)
        {
            _input.Hold(GameInput.Shift);
            _input.Click(at);
            yield return new WaitRender(2);
            _input.ReleaseAll();
            yield return Delay;
            _input.Type(amount.ToString());
            yield return new WaitRender(2);
            _input.Press(GameInput.Enter);
        }
        else _input.Click(at);
        long until = Environment.TickCount64 + PickUpMs;
        yield return new WaitFunction(() => GameController.Game.Hover.CursorItem is null && Environment.TickCount64 < until);
        _taken = GameController.Game.Hover.CursorItem is not null;
        if (!_taken) LogError($"无法拿取 {stack.BaseName}");
    }

    /// <summary>Clicks a cell of the inventory, with Ctrl to send what is there into the open tab.</summary>
    IEnumerator ClickCell(int x, int y, bool ctrl = false)
    {
        if (!_input.TryCellRect(MainInventory, x, y, 1, 1, out Vector2 min, out Vector2 max)) yield break;
        yield return _input.Move((min + max) / 2f, Settings.MouseSpeed);
        if (ctrl) _input.Hold(GameInput.Ctrl);
        _input.Click((min + max) / 2f);
        yield return new WaitRender(2);
        _input.ReleaseAll();
        yield return Delay;
    }

    static (int X, int Y)? FreeCell(IReadOnlyList<HoveredItemInfo> inventory)
    {
        for (int x = 0; x < Columns; x++)
        {
            for (int y = 0; y < Rows; y++)
            {
                if (!inventory.Any(i => x >= i.GridX && x < i.GridX + i.Width && y >= i.GridY && y < i.GridY + i.Height)) return (x, y);
            }
        }
        return null;
    }

    IEnumerator Refill()
    {
        int tab = TabOf(Settings.CurrencyStashTab);
        if (tab < 0)
        {
            LogError("无法补充：未选择通货仓库页");
            yield break;
        }
        foreach (StashRefill refill in _refills)
        {
            IReadOnlyList<HoveredItemInfo> inventory = GameController.Game.Inventory.GetInventoryItems(MainInventory);
            HoveredItemInfo? there = inventory.FirstOrDefault(i => refill.X >= i.GridX && refill.X < i.GridX + i.Width && refill.Y >= i.GridY && refill.Y < i.GridY + i.Height);
            if (there is not null && there.BaseName != refill.BaseName)
            {
                LogError($"无法补充 {refill.BaseName}：其格子中放的是 {there.BaseName}");
                continue;
            }
            int owned = Settings.AllowHaveMore ? (int)(there?.StackSize ?? 0) : inventory.Where(i => i.BaseName == refill.BaseName).Sum(i => (int)i.StackSize);
            int need = Amount(refill) - owned;
            int excess = Settings.AllowHaveMore || there is null ? 0 : Math.Min(-need, (int)there.StackSize - 1);
            if (need == 0 || (need < 0 && excess <= 0)) continue;
            yield return SwitchTo(tab);
            if (CurrentTab != tab || GameController.Game.Screens.ActiveStashTab is not { } stash) yield break;
            if (excess > 0)
            {
                if (FreeCell(inventory) is not { } free)
                {
                    LogMessage($"没有空闲格子可拆分 {refill.BaseName}");
                    continue;
                }
                yield return Take(there!, Math.Min(excess, StashAmounts.MostSplit));
                if (!_taken) yield break;
                yield return ClickCell(free.X, free.Y);
                yield return ClickCell(free.X, free.Y, ctrl: true);
                continue;
            }
            HoveredItemInfo[] stacks = [.. GameController.Game.Inventory.GetInventoryItems(stash.Id).Where(i => i.BaseName == refill.BaseName).OrderByDescending(i => i.StackSize)];
            if (stacks.Length == 0)
            {
                LogMessage($"通货页中没有 {refill.BaseName}");
                continue;
            }
            foreach (var (stack, amount) in StashAmounts.Take([.. stacks.Select(s => (int)s.StackSize)], need))
            {
                yield return Take(stacks[stack], amount);
                if (!_taken) yield break;
                yield return ClickCell(refill.X, refill.Y);
            }
        }
    }
}
