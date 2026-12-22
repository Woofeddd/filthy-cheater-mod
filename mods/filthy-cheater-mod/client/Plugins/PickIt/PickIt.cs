using System.Collections;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class PickItSettings : ISettings
{
    const int Sockets_ = 100, Overrides = 101, MapGroup = 102, RareGroup = 103;

    public ToggleNode Enable { get; set; } = new(false);
    [Menu("Pickup Key", "Hold it: picks up one item after the other. Escape stops.")]
    public HotkeyNode PickUpKey { get; set; } = new("F1");
    [Menu("Pickup Radius")]
    public RangeNode<int> PickupRange { get; set; } = new(600, 1, 1000);
    [Menu("Chest Radius")]
    public RangeNode<int> ChestRange { get; set; } = new(500, 1, 1000);
    [Menu("Extra Click Delay")]
    public RangeNode<int> ExtraDelay { get; set; } = new(0, 0, 200);
    [Menu("Click Chests If No Items Around")]
    public ToggleNode GroundChests { get; set; } = new(false);
    [Menu("Left mouse button", "Off: the right one.")]
    public ToggleNode LeftClickToggleNode { get; set; } = new(true);
    [Menu("Override Item Pickup", "Also tries what is allocated to another player.")]
    public ToggleNode OverrideItemPickup { get; set; } = new(false);
    [Menu("Mouse speed", "Frames the mouse takes to the item. 0: at once.")]
    public RangeNode<int> MouseSpeed { get; set; } = new(1, 0, 30);
    [Menu("Return Mouse To Position Before Click")]
    public ToggleNode ReturnMouseToBeforeClickPosition { get; set; } = new(true);
    [Menu("Time wait for new click", "Milliseconds until the same item is clicked again.")]
    public RangeNode<int> TimeBeforeNewClick { get; set; } = new(500, 0, 1500);
    [Menu("Use Weight", "Heaviest item first (Weights.txt) instead of the nearest.")]
    public ToggleNode UseWeight { get; set; } = new(false);

    public ToggleNode ShaperItems { get; set; } = new(true);
    public ToggleNode ElderItems { get; set; } = new(true);
    public ToggleNode FracturedItems { get; set; } = new(true);

    [Menu("Links/Sockets/RGB", Sockets_)]
    public EmptyNode SocketsHeading { get; set; } = new();
    [Menu("RGB Items", -1, Sockets_)]
    public ToggleNode RGB { get; set; } = new(true);
    [Menu("Sockets", -1, Sockets_)]
    public ToggleNode Sockets { get; set; } = new(true);
    [Menu("Lowest number of sockets", -1, Sockets_)]
    public RangeNode<int> TotalSockets { get; set; } = new(6, 1, 6);
    [Menu("Links", -1, Sockets_)]
    public ToggleNode Links { get; set; } = new(true);
    [Menu("Lowest number of links", -1, Sockets_)]
    public RangeNode<int> LargestLink { get; set; } = new(6, 1, 6);

    [Menu("Overrides", Overrides)]
    public EmptyNode OverridesHeading { get; set; } = new();
    [Menu("Pickup Everything", -1, Overrides)]
    public ToggleNode PickUpEverything { get; set; } = new(false);
    [Menu("All Divination Cards", -1, Overrides)]
    public ToggleNode AllDivs { get; set; } = new(true);
    [Menu("All Currency", "Without what is in ignored_currency.txt.", -1, Overrides)]
    public ToggleNode AllCurrency { get; set; } = new(true);
    [Menu("All Uniques", -1, Overrides)]
    public ToggleNode AllUniques { get; set; } = new(true);
    [Menu("Quest Items", -1, Overrides)]
    public ToggleNode QuestItems { get; set; } = new(true);
    [Menu("Gems", -1, Overrides)]
    public ToggleNode Gems { get; set; } = new(true);
    [Menu("Lowest gem quality", -1, Overrides)]
    public RangeNode<int> GemQuality { get; set; } = new(1, 0, 20);

    [Menu("Map", MapGroup)]
    public EmptyNode MapHeading { get; set; } = new();
    [Menu("Maps", -1, MapGroup)]
    public ToggleNode Maps { get; set; } = new(true);
    [Menu("Lowest Tier", -1, MapGroup)]
    public RangeNode<int> MapTier { get; set; } = new(1, 1, 17);
    [Menu("All Unique Maps", -1, MapGroup)]
    public ToggleNode UniqueMap { get; set; } = new(true);
    [Menu("Fragments", -1, MapGroup)]
    public ToggleNode MapFragments { get; set; } = new(true);

    [Menu("Rare", RareGroup)]
    public EmptyNode RareHeading { get; set; } = new();
    [Menu("Rares", -1, RareGroup)]
    public ToggleNode Rares { get; set; } = new(true);
    [Menu("Jewels", -1, RareGroup)]
    public ToggleNode RareJewels { get; set; } = new(true);
    [Menu("Rings", -1, RareGroup)]
    public ToggleNode RareRings { get; set; } = new(true);
    [Menu("Rings: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareRingsilvl { get; set; } = new(1, 0, 100);
    [Menu("Amulets", -1, RareGroup)]
    public ToggleNode RareAmulets { get; set; } = new(true);
    [Menu("Amulets: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareAmuletsilvl { get; set; } = new(1, 0, 100);
    [Menu("Belts", -1, RareGroup)]
    public ToggleNode RareBelts { get; set; } = new(true);
    [Menu("Belts: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareBeltsilvl { get; set; } = new(1, 0, 100);
    [Menu("Gloves", -1, RareGroup)]
    public ToggleNode RareGloves { get; set; } = new(false);
    [Menu("Gloves: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareGlovesilvl { get; set; } = new(1, 0, 100);
    [Menu("Boots", -1, RareGroup)]
    public ToggleNode RareBoots { get; set; } = new(false);
    [Menu("Boots: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareBootsilvl { get; set; } = new(1, 0, 100);
    [Menu("Helmets", -1, RareGroup)]
    public ToggleNode RareHelmets { get; set; } = new(false);
    [Menu("Helmets: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareHelmetsilvl { get; set; } = new(1, 0, 100);
    [Menu("Armours", -1, RareGroup)]
    public ToggleNode RareArmour { get; set; } = new(false);
    [Menu("Armours: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareArmourilvl { get; set; } = new(1, 0, 100);
    [Menu("Shields", -1, RareGroup)]
    public ToggleNode RareShield { get; set; } = new(false);
    [Menu("Shields: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareShieldilvl { get; set; } = new(1, 0, 100);
    [Menu("Weapons", -1, RareGroup)]
    public ToggleNode RareWeapon { get; set; } = new(false);
    [Menu("Weapons: lowest iLvl", -1, RareGroup)]
    public RangeNode<int> RareWeaponilvl { get; set; } = new(1, 0, 100);
    [Menu("Maximum Width", -1, RareGroup)]
    public RangeNode<int> RareWeaponWidth { get; set; } = new(2, 1, 2);
    [Menu("Maximum Height", -1, RareGroup)]
    public RangeNode<int> RareWeaponHeight { get; set; } = new(3, 1, 4);
    [Menu("Maximum Cells", -1, RareGroup)]
    public RangeNode<int> ItemCells { get; set; } = new(4, 1, 8);

    [IgnoreMenu]
    public TextNode NormalRuleFile { get; set; } = new();
    [IgnoreMenu]
    public TextNode MagicRuleFile { get; set; } = new();
    [IgnoreMenu]
    public TextNode RareRuleFile { get; set; } = new();
    [IgnoreMenu]
    public TextNode UniqueRuleFile { get; set; } = new();
}

/// <summary>Picks up what the rules want while a key is held.</summary>
internal sealed class PickIt : BaseSettingsPlugin<PickItSettings>
{
    const string RuleFolder = "Pickit Rules", IgnoredFile = "ignored_currency.txt", WeightFile = "Weights", None = "(none)";
    const ushort Escape = 0x1B;
    const int Tries = 5;
    readonly Dictionary<ItemRarity, HashSet<string>> _rules = [];
    readonly Dictionary<uint, long> _giveUp = [];
    HashSet<string> _ignoredCurrency = [];
    Dictionary<string, int> _weights = [];
    string[] _files = [None];
    GameInput _input = null!;
    Coroutine? _work;

    public PickIt()
    {
        Name = "Pickit";
        Description = $"Picks up items while the key is held. Base names to pick up: text files in \"{RuleFolder}\" in the plugins' folder, one per line.";
    }

    public override void OnLoad()
    {
        _input = new GameInput(GameController);
        LoadRuleFiles();
    }

    public override void AreaChange(AreaInfo area) => _giveUp.Clear();

    void LoadRuleFiles()
    {
        const string Ignored = """
            Portal Scroll
            Scroll of Wisdom
            Orb of Transmutation
            Orb of Augmentation
            Orb of Alteration
            Armourer's Scrap
            Blacksmith's Whetstone

            """;
        string folder = Path.Combine(DirectoryFullName, RuleFolder);
        Directory.CreateDirectory(folder);
        _ignoredCurrency = [.. ConfigFile.ReadLines(this, IgnoredFile, Ignored)];
        _files = [None, .. Directory.EnumerateFiles(folder, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f)).Where(f => f != WeightFile).Order(StringComparer.OrdinalIgnoreCase)];
        _weights = Weights(Read(WeightFile));
        foreach (var (rarity, _, file) in RuleFiles()) _rules[rarity] = Read(file);
    }

    (ItemRarity Rarity, string Label, TextNode File)[] RuleFiles() =>
    [
        (ItemRarity.Normal, "Normal Rules", Settings.NormalRuleFile), (ItemRarity.Magic, "Magic Rules", Settings.MagicRuleFile),
        (ItemRarity.Rare, "Rare Rules", Settings.RareRuleFile), (ItemRarity.Unique, "Unique Rules", Settings.UniqueRuleFile),
    ];

    HashSet<string> Read(string file)
    {
        string name = Path.Combine(RuleFolder, Path.GetFileName(file) + ".txt");
        return file.Length > 0 && File.Exists(Path.Combine(DirectoryFullName, name)) ? new(ConfigFile.ReadLines(this, name, ""), StringComparer.OrdinalIgnoreCase) : [];
    }

    /// <summary>"Chaos Orb=100" per line.</summary>
    internal static Dictionary<string, int> Weights(IEnumerable<string> lines) => lines.Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries))
        .Where(p => p.Length == 2 && int.TryParse(p[1], out _)).DistinctBy(p => p[0]).ToDictionary(p => p[0], p => int.Parse(p[1]), StringComparer.OrdinalIgnoreCase);

    public override void DrawSettings()
    {
        IOverlayDraw ui = Graphics.LowLevel;
        ui.BeginCollapsingHeader("Pickit Rules", OverlayTreeNodeFlags.DefaultOpen);
        if (ui.Button("Reload All Files")) LoadRuleFiles();
        foreach (var (rarity, label, file) in RuleFiles())
        {
            int index = Math.Max(0, Array.IndexOf(_files, file.Value));
            ui.SetNextItemWidth(200f);
            if (!ui.Combo(label, ref index, _files)) continue;
            file.Value = index == 0 ? "" : _files[index];
            _rules[rarity] = Read(file);
        }
        ui.EndCollapsingHeader();
        ui.BeginCollapsingHeader("Item Logic", OverlayTreeNodeFlags.DefaultOpen);
        base.DrawSettings();
        ui.EndCollapsingHeader();
    }

    public override void Tick()
    {
        IInputService input = GameController.Game.Input;
        if (_work is { IsDone: false })
        {
            if (input.IsKeyDown(Escape)) _work.Done();
        }
        else if (Held && !input.IsKeyDown(Escape)) _work = GameController.MainRunner.Run(FindItemToPick(), this, "Pick It");
    }

    bool Held => GameController.Game.Input.IsKeyDown(Settings.PickUpKey);

    IEnumerator FindItemToPick()
    {
        const long GiveUpMs = 3000;
        Vector2 before = _input.Position;
        while (Held)
        {
            (uint id, Func<Vector2?> place)? target = NearestItem() ?? (Settings.GroundChests ? NearestChest() : null);
            if (target is not { } t) break;
            yield return Pick(t.place);
            // Out of reach or no room: the others first.
            if (t.place() is not null) _giveUp[t.id] = Environment.TickCount64 + GiveUpMs;
            yield return new WaitTime(Settings.ExtraDelay);
        }
        if (Settings.ReturnMouseToBeforeClickPosition) yield return _input.Move(before);
    }

    /// <param name="place">Where to click; null once it is gone.</param>
    IEnumerator Pick(Func<Vector2?> place)
    {
        for (int i = 0; i < Tries && Held && place() is { } at; i++)
        {
            yield return _input.Move(at, Settings.MouseSpeed);
            // The label moves with the camera while the character walks.
            if (place() is not { } now) yield break;
            _input.Click(now, Settings.LeftClickToggleNode);
            long until = Environment.TickCount64 + Math.Max(50, Settings.TimeBeforeNewClick);
            yield return new WaitFunction(() => Environment.TickCount64 < until && place() is not null);
        }
    }

    bool Waits(uint id) => _giveUp.TryGetValue(id, out long until) && Environment.TickCount64 < until;

    (uint, Func<Vector2?>)? NearestItem()
    {
        IWorldService world = GameController.Game.World;
        var items = GameController.Entities.Where(e => e.IsWorldItem && e.WorldItem is not null && !Waits(e.EntityId) && GameController.EntityListWrapper.Distance(e) < Settings.PickupRange);
        items = Settings.UseWeight
            ? items.OrderByDescending(e => _weights.GetValueOrDefault(e.WorldItem!.BaseName)).ThenBy(GameController.EntityListWrapper.Distance)
            : items.OrderBy(GameController.EntityListWrapper.Distance);
        foreach (WorldEntitySnapshot e in items)
        {
            if (!Settings.OverrideItemPickup && ItemAlert.IsOthers(world.GetWorldItemAllocation(e.EntityId))) continue;
            if (Label(e.EntityId) is not null && Wants(ItemFacts.Of(GameController, e.WorldItem!), Settings, _rules, _ignoredCurrency)) return (e.EntityId, () => Label(e.EntityId));
        }
        return null;
    }

    /// <summary>The middle of an item's label, if it is on the screen and the item still lies there.</summary>
    Vector2? Label(uint entityId)
    {
        const float Border = 25f;
        if (GameController.Game.World.GetEntityPosition(entityId) is null
            || GameController.Game.ItemFilter.GetWorldItemResult(entityId).LabelRect is not { Width: > 0f } rect) return null;
        var at = new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
        OverlayState screen = GameController.Game.Overlay.GetState();
        return at.X > Border && at.Y > Border && at.X < screen.DisplayWidth - Border && at.Y < screen.DisplayHeight - Border ? at : null;
    }

    (uint, Func<Vector2?>)? NearestChest()
    {
        WorldEntitySnapshot? chest = GameController.Entities.Where(e => (e.Kind & (WorldEntityKind.Chest | WorldEntityKind.Opened)) == WorldEntityKind.Chest
            && e.IsTargetable && !Waits(e.EntityId) && GameController.EntityListWrapper.Distance(e) < Settings.ChestRange).MinBy(GameController.EntityListWrapper.Distance);
        return chest is null ? null : (chest.EntityId, () => GameController.EntityListWrapper.GetEntityById(chest.EntityId) is { } now && (now.Kind & WorldEntityKind.Opened) == 0
            && GameController.Game.Camera.GetState().TryProjectWorldToScreen(now.Position.X, now.Position.Y, now.Position.Z, out float x, out float y) ? new Vector2(x, y) : null);
    }

    internal static bool Wants(ItemFacts item, PickItSettings s, IReadOnlyDictionary<ItemRarity, HashSet<string>> rules, IReadOnlySet<string> ignoredCurrency)
    {
        if (s.PickUpEverything || (rules.TryGetValue(item.Rarity, out HashSet<string>? names) && names.Contains(item.BaseName))) return true;
        if (s.AllCurrency && item.ClassName.EndsWith("Currency", StringComparison.Ordinal)) return !ignoredCurrency.Contains(item.BaseName);
        return (s.ElderItems && item.IsElder) || (s.ShaperItems && item.IsShaper) || (s.FracturedItems && item.IsFractured)
            || (s.Rares && item.Rarity == ItemRarity.Rare && WantsRare(item, s))
            || (s.Sockets && item.Sockets >= s.TotalSockets) || (s.Links && item.LargestLink >= s.LargestLink) || (s.RGB && item.IsRgb)
            || (s.AllDivs && item.ClassName == "DivinationCard")
            || (s.Maps && ((item.MapTier >= s.MapTier && item.IsMap) || (s.UniqueMap && item.IsMap && item.Rarity == ItemRarity.Unique) || (s.MapFragments && item.ClassName == "MapFragment")))
            || (s.QuestItems && item.ClassName == "QuestItem")
            || (s.Gems && item.Quality >= s.GemQuality && item.ClassName.Contains("Skill Gem", StringComparison.Ordinal))
            || (s.AllUniques && item.Rarity == ItemRarity.Unique);
    }

    static bool WantsRare(ItemFacts item, PickItSettings s)
    {
        if (item.ClassName is "Jewel" or "AbyssJewel") return s.RareJewels;
        bool small = item.Width * item.Height <= s.ItemCells;
        if (item.IsWeapon) return s.RareWeapon && item.ItemLevel >= s.RareWeaponilvl && (small || (item.Width <= s.RareWeaponWidth && item.Height <= s.RareWeaponHeight));
        var (on, level) = item.ClassName switch
        {
            "Ring" => (s.RareRings, s.RareRingsilvl),
            "Amulet" => (s.RareAmulets, s.RareAmuletsilvl),
            "Belt" => (s.RareBelts, s.RareBeltsilvl),
            "Gloves" => (s.RareGloves, s.RareGlovesilvl),
            "Boots" => (s.RareBoots, s.RareBootsilvl),
            "Helmet" => (s.RareHelmets, s.RareHelmetsilvl),
            "Body Armour" => (s.RareArmour, s.RareArmourilvl),
            "Shield" when small => (s.RareShield, s.RareShieldilvl),
            _ => (null, null),
        };
        return on is not null && on && item.ItemLevel >= level!;
    }
}
