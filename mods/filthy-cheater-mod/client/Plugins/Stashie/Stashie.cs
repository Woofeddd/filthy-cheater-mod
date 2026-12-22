using System.Collections;
using System.Numerics;
using System.Text.Json;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class StashieSettings : ISettings
{
    [Menu("Settings", 500)]
    public EmptyNode Settings { get; set; } = new();
    [Menu("Require Hotkey", "Off: drops the items as soon as you open the stash.", -1, 500)]
    public ToggleNode RequireHotkey { get; set; } = new(true);
    [Menu("Hotkey", -1, 500)]
    public HotkeyNode DropHotkey { get; set; } = new("F3");
    [Menu("Use Arrow", "Goes to a tab with the left and right arrow keys. Off, or where that fails: at once.", -1, 500)]
    public ToggleNode UseArrow { get; set; } = new(true);
    [Menu("Extra Delay", "Is it going too fast? Then add a delay (in ms).", -1, 500)]
    public RangeNode<int> ExtraDelay { get; set; } = new(0, 0, 2000);
    [Menu("When done, go to tab.", "After all items are in their tabs.", -1, 500)]
    public ToggleNode VisitTabWhenDone { get; set; } = new(false);
    [Menu("tab (index)", -1, 500)]
    public RangeNode<int> TabToVisitWhenDone { get; set; } = new(0, 0, 40);
    [Menu("Mouse Steps", "Frames from one item to the next. 0: at once.", -1, 500)]
    public RangeNode<int> MouseSpeed { get; set; } = new(0, 0, 50);
    [Menu("Refill Currency", 600)]
    public ToggleNode RefillCurrency { get; set; } = new(false);
    [Menu("Allow Have More", "Off: what lies elsewhere in the inventory counts too, and what is too much goes back into the currency tab.", -1, 600)]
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
    const uint MainInventory = 1;
    const int Columns = 12, Rows = 5, DefaultAmount = 15;
    const long LimitMs = 15000;
    const string Work = "Drop To Stash", FilterFile = "FitersConfig.txt", RefillFile = "RefillCurrency.txt", CellFile = "IgnoredCells.json", Ignore = "Ignore";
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
        Description = $"Puts items into the stash tabs you choose below. Your own filters: {FilterFile}; cells to leave alone: {CellFile}; both in the plugins' folder.";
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
            else LogError($"{FilterFile}: {error}: {line}");
        }
        _refills = [];
        foreach (string line in ConfigFile.ReadLines(this, RefillFile, DefaultRefills))
        {
            if (StashRefill.Parse(line) is { } refill) _refills.Add(refill);
            else LogError($"{RefillFile}: not \"Name: BaseName, StackSize, X (1-12), Y (1-5)\": {line}");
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
            if (File.Exists(path)) LogError($"{CellFile} is not {Rows} rows of {Columns} numbers: the last column stays");
        }
        catch (JsonException e) { LogError($"{CellFile}: {e.Message}: the last column stays"); }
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
        if (Combo("Currency Stash Tab", Settings.CurrencyStashTab.Value) is { } currency) Settings.CurrencyStashTab.Value = currency;
        foreach (StashRefill refill in _refills)
        {
            int amount = Amount(refill);
            ui.SetNextItemWidth(200f);
            if (ui.SliderInt(refill.MenuName, ref amount, 0, refill.StackSize)) Settings.CustomRefillOptions[refill.MenuName] = amount.ToString();
        }
        ui.Separator();
        if (ui.Button("Reload Files")) LoadFiles();
        if (_tabs.Value.Count == 0) ui.TextDisabled("Open your stash once: then its tabs are here to choose.");
        foreach (var group in _filters.GroupBy(f => f.Submenu))
        {
            if (group.Key.Length > 0) ui.TextColored(Green, group.Key);
            foreach (StashFilter filter in group)
            {
                if (Combo(filter.Name, Settings.CustomFilterOptions[filter.Name]) is { } tab) Settings.CustomFilterOptions[filter.Name] = tab.Length == 0 ? null : tab;
            }
        }

        // The chosen tab's id, "" for Ignore, null: unchanged.
        string? Combo(string label, string? id)
        {
            int index = _tabs.Value.FindIndex(t => t.Id.ToString() == id) + 1;
            ui.SetNextItemWidth(200f);
            if (!ui.Combo($"{label}###{label}", ref index, names)) return null;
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
            if (!open) Stop("the stash was closed");
            else if (Environment.TickCount64 - _started > LimitMs) Stop("it took more than 15 seconds");
        }
        else if (start && open)
        {
            _started = Environment.TickCount64;
            _work = GameController.MainRunner.Run(Process(), this, Work);
        }
    }

    public override void OnSettingsChanged()
    {
        if (!Settings.Enable && _work is not null) Stop("turned off");
    }

    void Stop(string why)
    {
        _work?.Done();
        _work = null;
        _input.ReleaseAll();
        LogError($"stopped: {why}");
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
            if (drops.Count > 0) LogMessage($"{drops.Count} items did not fit");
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
                    LogError($"cannot find {drop.Item.BaseName} on the screen");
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
            LogError($"there is no stash tab {tab}");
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
        if (!_taken) LogError($"could not take {stack.BaseName}");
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
            LogError("can't refill: no Currency Stash Tab chosen");
            yield break;
        }
        foreach (StashRefill refill in _refills)
        {
            IReadOnlyList<HoveredItemInfo> inventory = GameController.Game.Inventory.GetInventoryItems(MainInventory);
            HoveredItemInfo? there = inventory.FirstOrDefault(i => refill.X >= i.GridX && refill.X < i.GridX + i.Width && refill.Y >= i.GridY && refill.Y < i.GridY + i.Height);
            if (there is not null && there.BaseName != refill.BaseName)
            {
                LogError($"can't refill {refill.BaseName}: {there.BaseName} is in its cell");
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
                    LogMessage($"no free cell to split {refill.BaseName}");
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
                LogMessage($"no {refill.BaseName} in the currency tab");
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
