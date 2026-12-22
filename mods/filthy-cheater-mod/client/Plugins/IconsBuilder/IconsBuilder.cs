using System.Globalization;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class IconsBuilderSettings : ISettings
{
    [Menu("Default size")]
    public RangeNode<int> SizeDefaultIcon { get; set; } = new(16, 1, 50);
    [Menu("Size NPC icon")]
    public RangeNode<int> SizeNpcIcon { get; set; } = new(10, 1, 50);
    [Menu("Size monster icon")]
    public RangeNode<int> SizeEntityWhiteIcon { get; set; } = new(10, 1, 50);
    [Menu("Size magic monster icon")]
    public RangeNode<int> SizeEntityMagicIcon { get; set; } = new(10, 1, 50);
    [Menu("Size rare monster icon")]
    public RangeNode<int> SizeEntityRareIcon { get; set; } = new(10, 1, 50);
    [Menu("Size unique monster icon")]
    public RangeNode<int> SizeEntityUniqueIcon { get; set; } = new(10, 1, 50);
    [Menu("Size breach chest icon")]
    public RangeNode<int> SizeBreachChestIcon { get; set; } = new(10, 1, 50);
    [Menu("Size chests icon")]
    public RangeNode<int> SizeChestIcon { get; set; } = new(10, 1, 50);
    [Menu("Show small chests")]
    public ToggleNode ShowSmallChest { get; set; } = new(false);
    [Menu("Size small chests icon")]
    public RangeNode<int> SizeSmallChestIcon { get; set; } = new(10, 1, 50);
    [Menu("Size misc icon")]
    public RangeNode<int> SizeMiscIcon { get; set; } = new(10, 1, 50);
    [Menu("Size shrine icon")]
    public RangeNode<int> SizeShrineIcon { get; set; } = new(10, 1, 50);
    [Menu("Debug information about entities", "Logs path, name and text of every chest that gets an icon.")]
    public ToggleNode LogDebugInformation { get; set; } = new(false);
    [Menu("Reparse entities")]
    public ButtonNode Reparse { get; set; } = new();
    public ToggleNode HidePlayers { get; set; } = new(false);
    public ToggleNode HideMinions { get; set; } = new(false);
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>Decides which entity gets which icon. MinimapIcons draws them.</summary>
internal sealed class IconsBuilder : BaseSettingsPlugin<IconsBuilderSettings>
{
    const uint MonsterMinimapIcon = 2494, FrozenInTime = 9469, MonsterHideMinimapIcon = 10006; // Stats table: row + 1
    const string Legion = "Metadata/Monsters/LegionLeague/", ModFile = "mod_alerts.txt";
    static readonly uint Red = Rgb(255, 60, 50), Blue = Rgb(70, 110, 255), Yellow = Rgb(255, 230, 40), DarkOrange = Rgb(255, 140, 0),
        Green = Rgb(60, 220, 60), Cyan = Rgb(90, 230, 255), Purple = Rgb(212, 120, 255);
    static readonly string[] Ignored =
    [
        "Metadata/Monsters/Frog/FrogGod/SilverPool", "Metadata/Monsters/Frog/FrogGod/SilverOrb", "Metadata/MiscellaneousObjects/WorldItem",
        "Metadata/Pet/", "Metadata/Monsters/Daemon", "Metadata/Terrain/Labyrinth/Objects/Puzzle_Parts/TimerGears",
        "Metadata/Chests/DelveChests/DelveAzuriteVeinEncounter",
    ];
    const string DefaultMods = """
        # Monster mod id;text on the map;color RRGGBB (or x,y: column and row, from 1, of a picture in textures/sprites.png)
        MonsterArchnemesisWealthy;Opulent;FFD700
        MonsterArchnemesisDivineTouched__;Benevolent;FFFFFF
        MonsterArchnemesisSoulEater_;Hungering;FF4040
        MonsterArchnemesisManaDonut;Siphoning;6080FF
        MonsterArchnemesisVolatileFlameBlood;Magma;FF6000
        MonsterArchnemesisCorpseExploder_;Detonation;FF6000
        MonsterArchnemesisInnocence_____;Innocence;FFE080
        MonsterArchnemesisKitava;Kitava;FF4040

        """;

    readonly Queue<WorldEntitySnapshot> _added = [];
    readonly Dictionary<string, (string Text, uint Color, int Sprite)> _modIcons = [];
    TimeCache<Dictionary<uint, MinimapIconInfo>>? _gameIcons;
    uint _version;

    public IconsBuilder() => Description = $"Decides which icon an entity gets on the map; MinimapIcons draws them. Rare monsters' mods with an icon of their own: {ModFile} in the plugin's config folder.";

    static uint Rgb(byte r, byte g, byte b) => OverlayColors.Rgba(r, g, b);

    public override void OnLoad()
    {
        _gameIcons = new(() => GameController.Game.Terrain.GetMinimapIcons().GroupBy(i => i.EntityId).ToDictionary(g => g.Key, g => g.First()), 500);
        Settings.Reparse.OnPressed += Reparse;
        LoadMods();
    }

    void Reparse()
    {
        LoadMods();
        GameController.EntityListWrapper.ClearHudComponents<BaseIcon>();
        _added.Clear();
        foreach (WorldEntitySnapshot e in GameController.Entities) _added.Enqueue(e);
        _version = 0;
    }

    void LoadMods()
    {
        _modIcons.Clear();
        foreach (string line in ConfigFile.ReadLines(this, ModFile, DefaultMods))
        {
            string[] parts = line.Split(';');
            if (parts.Length == 3 && ConfigFile.TryColor(parts[2], out uint color)) _modIcons[parts[0].Trim()] = (parts[1].Trim(), color, 0);
            else if (parts.Length == 3 && SpriteOf(parts[2]) is > 0 and var sprite) _modIcons[parts[0].Trim()] = (parts[1].Trim(), Hud.White, sprite);
            else LogError($"{ModFile}: \"{line}\" is not id;text;RRGGBB or id;text;x,y");
        }
    }

    /// <summary>"2,7" to the number of that cell; 0: there is none.</summary>
    internal static int SpriteOf(string cell) => cell.Split(',') is [var x, var y] && int.TryParse(x, out int column) && int.TryParse(y, out int row)
        && column is >= 1 and <= BaseIcon.SpriteColumns && row is >= 1 and <= BaseIcon.SpriteRows ? (row - 1) * BaseIcon.SpriteColumns + column : 0;

    public override void EntityAdded(WorldEntitySnapshot entity) => _added.Enqueue(entity);

    public override void AreaChange(AreaInfo area) => _added.Clear();

    public override void Tick()
    {
        EntityListWrapper entities = GameController.EntityListWrapper;
        if (_version == entities.EntitiesVersion) return;
        _version = entities.EntitiesVersion;
        while (_added.TryDequeue(out WorldEntitySnapshot? e))
        {
            if (Build(e) is { } icon) entities.SetHudComponent(e.EntityId, icon);
        }
        Dictionary<uint, MinimapIconInfo> game = _gameIcons!.Value;
        foreach (BaseIcon icon in entities.HudComponents<BaseIcon>())
        {
            if (entities.GetEntityById(icon.Entity.EntityId) is not { } now) continue;
            icon.Entity = now;
            icon.HasIngameIcon |= game.TryGetValue(now.EntityId, out MinimapIconInfo? own) && !string.IsNullOrEmpty(own.IconId);
        }
    }

    BaseIcon? Build(WorldEntitySnapshot e)
    {
        string path = e.MetadataPath;
        if (e.IsWorldItem || Ignored.Any(path.Contains)) return null;
        string name = GameController.EntityListWrapper.GetName(e);
        if (e.IsPlayer)
        {
            return e.EntityId == GameController.Player?.EntityId ? null
                : new BaseIcon(e) { GameIcon = "OtherPlayer", Shape = IconShape.Triangle, Color = Cyan, Text = name, Show = _ => !Settings.HidePlayers };
        }
        if (Is(WorldEntityKind.Npc))
        {
            bool cadiro = path.StartsWith("Metadata/NPC/League/Cadiro", StringComparison.Ordinal);
            string picture = cadiro ? "QuestObject" : path.StartsWith("Metadata/Monsters/LeagueBetrayal/MasterNinjaCop", StringComparison.Ordinal) ? "BetrayalSymbolDjinn" : "NPC";
            return new BaseIcon(e) { GameIcon = picture, Shape = cadiro ? IconShape.Star : IconShape.Diamond, Color = Green, Size = Settings.SizeNpcIcon, Text = name.Split(',')[0] };
        }
        if (e.IsMonster) return e.IsAlive ? Monster(e, name) : null;
        if (Is(WorldEntityKind.Chest))
        {
            if (Is(WorldEntityKind.Opened)) return null;
            BaseIcon chest = ChestRules.Build(e, name, Settings, _gameIcons!.Value.GetValueOrDefault(e.EntityId)?.IconId);
            if (Settings.LogDebugInformation && chest.Show(e)) LogMessage($"{path} # {chest.Text} # {name}");
            return chest;
        }
        if (Is(WorldEntityKind.AreaTransition) || Is(WorldEntityKind.Portal))
        {
            return new BaseIcon(e) { Shape = IconShape.Hexagon, Color = Purple, Size = Settings.SizeMiscIcon, Text = name, Priority = IconPriority.VeryHigh };
        }
        if (path.Contains("/Shrines/"))
        {
            return new BaseIcon(e) { GameIcon = "Shrine", Shape = IconShape.Diamond, Color = Yellow, Size = Settings.SizeShrineIcon, Text = name, Show = s => s.IsTargetable };
        }
        return Misc(e, name);

        bool Is(WorldEntityKind kind) => (e.Kind & kind) != 0;
    }

    BaseIcon Monster(WorldEntitySnapshot e, string name)
    {
        var hidden = new TimeCache<bool>(() => GameController.Game.Buffs.HasBuff("hidden_monster", e.EntityId), 250);
        var icon = new BaseIcon(e) { Show = m => m.IsAlive && m.Hp > 0, Hidden = () => hidden.Value };
        (icon.GameIcon, icon.Tint, icon.Priority) = e.Rarity switch
        {
            ItemRarity.Magic => ("LootFilterLargeBlueCircle", Hud.White, IconPriority.Medium),
            ItemRarity.Rare => ("LootFilterLargeYellowCircle", Hud.White, IconPriority.High),
            ItemRarity.Unique => ("LootFilterLargeWhiteHexagon", DarkOrange, IconPriority.Critical),
            _ => ("LootFilterLargeRedCircle", Hud.White, IconPriority.Low),
        };
        (icon.Shape, icon.Color, icon.Size) = e.Rarity switch
        {
            ItemRarity.Magic => (IconShape.Circle, Blue, Settings.SizeEntityMagicIcon.Value),
            ItemRarity.Rare => (IconShape.Circle, Yellow, Settings.SizeEntityRareIcon.Value),
            ItemRarity.Unique => (IconShape.Hexagon, DarkOrange, Settings.SizeEntityUniqueIcon.Value),
            _ => (IconShape.Circle, Red, Settings.SizeEntityWhiteIcon.Value),
        };
        bool legion = e.MetadataPath.StartsWith(Legion, StringComparison.Ordinal);
        if (legion && (e.MetadataPath.Contains("MonsterChest") || e.Rarity == ItemRarity.Unique))
        {
            (icon.GameIcon, icon.Tint, icon.Hidden) = ("LootFilterLargeGreenSquare", Rgb(50, 205, 50), () => false);
            (icon.Shape, icon.Color, icon.Text) = (IconShape.Square, Green, name);
            return icon;
        }
        if (!GameController.EntityListWrapper.IsHostile(e))
        {
            (icon.GameIcon, icon.Tint) = ("LootFilterSmallGreenCircle", Hud.White);
            (icon.Shape, icon.Color, icon.Priority) = (IconShape.Circle, Green, IconPriority.Low);
            icon.Show = m => !Settings.HideMinions && m.IsAlive;
            return icon;
        }
        if (e.Rarity == ItemRarity.Unique && e.MetadataPath.Contains("Metadata/Monsters/Spirit/"))
        {
            (icon.GameIcon, icon.Tint, icon.Color) = ("LootFilterLargeGreenHexagon", Hud.White, Green);
            return icon;
        }
        if (_modIcons.Count > 0 && e.Rarity is ItemRarity.Magic or ItemRarity.Rare
            && GameController.Game.World.GetMonsterMods(e.EntityId).Select(m => m.Id).FirstOrDefault(_modIcons.ContainsKey) is { } mod)
        {
            (icon.Text, icon.Color, icon.Sprite) = _modIcons[mod];
            (icon.GameIcon, icon.Shape, icon.Priority) = (null, IconShape.Star, IconPriority.VeryHigh);
        }
        if (legion && LegionIcon(e.EntityId) is { } drops)
        {
            (icon.Text, icon.Priority) = (drops, IconPriority.Critical);
            // Frozen: only those whose icon the game hides; freed: only those it shows.
            icon.Show = m => m.IsAlive && Stat(m.EntityId, FrozenInTime) == Stat(m.EntityId, MonsterHideMinimapIcon);
        }
        return icon;
    }

    BaseIcon? Misc(WorldEntitySnapshot e, string name)
    {
        string path = e.MetadataPath;
        MinimapIconInfo? game = _gameIcons!.Value.GetValueOrDefault(e.EntityId);
        var icon = new BaseIcon(e) { Shape = IconShape.Diamond, Color = Cyan, Size = Settings.SizeMiscIcon };
        if (path == "Metadata/MiscellaneousObjects/MissionMarker" || game?.IconId == "MissionTarget")
        {
            (icon.GameIcon, icon.Shape, icon.Show) = ("MissionTarget", IconShape.Star, m => m.IsTargetable || (m.HasTransitionable && m.TransitionableState == 1));
        }
        else if (path.Contains("Delve/Objects/DelveMineral"))
        {
            (icon.GameIcon, icon.Shape, icon.Text, icon.Priority, icon.Show) = ("DelveMineralVein", IconShape.Hexagon, "Sulphite", IconPriority.High, m => m.IsTargetable);
        }
        else if (path.Contains("EncounterControlObjects/AzuriteEncounterController"))
        {
            (icon.GameIcon, icon.Shape, icon.Text, icon.Priority, icon.Show) = ("PartyLeader", IconShape.Star, "Start", IconPriority.High, StateBelow3);
        }
        else if (path.StartsWith("Metadata/MiscellaneousObjects/Abyss/", StringComparison.Ordinal))
        {
            bool start = path.EndsWith("AbyssStartNode", StringComparison.Ordinal);
            icon.GameIcon = start ? "Abyss" : path.EndsWith("AbyssCrackSkeletonSpawner", StringComparison.Ordinal) ? "AbyssCrack" : null;
            (icon.Shape, icon.Color, icon.Text) = (start ? IconShape.Hexagon : IconShape.Circle, Green, start ? "Abyss" : "");
            icon.Show = m => !m.HasTransitionable || m.TransitionableState <= 1;
        }
        else if (path.StartsWith("Metadata/Terrain/Leagues/Incursion/Objects/IncursionPortal", StringComparison.Ordinal))
        {
            (icon.Shape, icon.Text, icon.Show) = (IconShape.Hexagon, "Incursion", StateBelow3);
        }
        else if (path == "Metadata/Terrain/Leagues/Synthesis/Objects/SynthesisPortal") icon.Text = name;
        else if (path.Contains("LegionInitiator", StringComparison.OrdinalIgnoreCase)) (icon.GameIcon, icon.Shape, icon.Text) = ("LegionInitiator", IconShape.Hexagon, "Legion");
        else if (game is not null && e.IsTargetable)
        {
            (icon.Size, icon.Priority, icon.Show) = (Settings.SizeDefaultIcon, IconPriority.VeryHigh, m => m.IsTargetable);
            icon.Text = game.IconId == "DelveRobot" ? "Follow Me" : name;
        }
        else return null;
        return icon;

        static bool StateBelow3(WorldEntitySnapshot m) => !m.HasTransitionable || m.TransitionableState < 3;
    }

    /// <summary>Only for monsters: a chest's stats are no list the client can read, LECE catches a crash for every try.</summary>
    int Stat(uint entityId, uint stat) => GameController.Game.Stats.TryReadStat(entityId, (int)stat, out int value) ? value : 0;

    /// <summary>What a Legion monster drops, from the icon the game gives it (the stat is the row + 1).</summary>
    string? LegionIcon(uint entityId) => Stat(entityId, MonsterMinimapIcon) is > 0 and var row
        && GameController.Game.DatTables.GetTable("MinimapIcons")?.Rows is { } rows && row <= rows.Count ? rows[row - 1].GetString("Id")?.Replace("Legion", "") : null;
}
