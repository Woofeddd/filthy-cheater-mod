using System.Globalization;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class IconsBuilderSettings : ISettings
{
    [Menu("默认图标大小")]
    public RangeNode<int> SizeDefaultIcon { get; set; } = new(16, 1, 50);
    [Menu("NPC 图标大小")]
    public RangeNode<int> SizeNpcIcon { get; set; } = new(10, 1, 50);
    [Menu("普通怪物图标大小")]
    public RangeNode<int> SizeEntityWhiteIcon { get; set; } = new(10, 1, 50);
    [Menu("魔法怪物图标大小")]
    public RangeNode<int> SizeEntityMagicIcon { get; set; } = new(10, 1, 50);
    [Menu("稀有怪物图标大小")]
    public RangeNode<int> SizeEntityRareIcon { get; set; } = new(10, 1, 50);
    [Menu("传奇怪物图标大小")]
    public RangeNode<int> SizeEntityUniqueIcon { get; set; } = new(10, 1, 50);
    [Menu("裂隙宝箱图标大小")]
    public RangeNode<int> SizeBreachChestIcon { get; set; } = new(10, 1, 50);
    [Menu("宝箱图标大小")]
    public RangeNode<int> SizeChestIcon { get; set; } = new(10, 1, 50);
    [Menu("显示小宝箱")]
    public ToggleNode ShowSmallChest { get; set; } = new(false);
    [Menu("小宝箱图标大小")]
    public RangeNode<int> SizeSmallChestIcon { get; set; } = new(10, 1, 50);
    [Menu("杂项图标大小")]
    public RangeNode<int> SizeMiscIcon { get; set; } = new(10, 1, 50);
    [Menu("神龛图标大小")]
    public RangeNode<int> SizeShrineIcon { get; set; } = new(10, 1, 50);
    [Menu("实体调试信息", "记录每个获得图标的宝箱的路径、名称和文字。")]
    public ToggleNode LogDebugInformation { get; set; } = new(false);
    [Menu("重新解析实体")]
    public ButtonNode Reparse { get; set; } = new();
    [Menu("隐藏玩家")]
    public ToggleNode HidePlayers { get; set; } = new(false);
    [Menu("隐藏召唤生物")]
    public ToggleNode HideMinions { get; set; } = new(false);
    // Its output is drawn only by MinimapIcons (off by default). The dynamic WantsEntitySnapshots guard already
    // stops the cost, but an enabled producer with no consumer is misleading; opt in when MinimapIcons is used.
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>Decides which entity gets which icon. MinimapIcons draws them.</summary>
internal sealed class IconsBuilder : BaseSettingsPlugin<IconsBuilderSettings>
{
    // Its BaseIcon components are drawn only by MinimapIcons. With that consumer off, refreshing the shared
    // entity list for IconsBuilder alone is pure CPU overhead.
    public override bool WantsEntitySnapshots =>
        Plugins.Any(p => p.InternalName == "MinimapIcons" && p.IsEnable && p.Error is null);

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
        # 怪物词缀 ID;地图上的文字;颜色 RRGGBB（或 x,y：textures/sprites.png 中从 1 开始的列、行）
        MonsterArchnemesisWealthy;丰饶;FFD700
        MonsterArchnemesisDivineTouched__;仁慈;FFFFFF
        MonsterArchnemesisSoulEater_;饥渴;FF4040
        MonsterArchnemesisManaDonut;虹吸;6080FF
        MonsterArchnemesisVolatileFlameBlood;岩浆;FF6000
        MonsterArchnemesisCorpseExploder_;引爆;FF6000
        MonsterArchnemesisInnocence_____;纯净;FFE080
        MonsterArchnemesisKitava;奇塔弗;FF4040

        """;

    readonly Queue<WorldEntitySnapshot> _added = [];
    readonly Dictionary<string, (string Text, uint Color, int Sprite)> _modIcons = [];
    TimeCache<Dictionary<uint, MinimapIconInfo>>? _gameIcons;
    uint _version;

    public IconsBuilder()
    {
        Name = "图标生成器";
        Description = $"决定实体在地图上获得哪个图标；由小地图图标插件负责绘制。自带图标的稀有怪物词缀：插件配置文件夹中的 {ModFile}。";
    }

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
            else LogError($"{ModFile}：\"{line}\" 不是 id;text;RRGGBB 或 id;text;x,y");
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
            (icon.GameIcon, icon.Shape, icon.Text, icon.Priority, icon.Show) = ("DelveMineralVein", IconShape.Hexagon, "亚硫酸", IconPriority.High, m => m.IsTargetable);
        }
        else if (path.Contains("EncounterControlObjects/AzuriteEncounterController"))
        {
            (icon.GameIcon, icon.Shape, icon.Text, icon.Priority, icon.Show) = ("PartyLeader", IconShape.Star, "开始", IconPriority.High, StateBelow3);
        }
        else if (path.StartsWith("Metadata/MiscellaneousObjects/Abyss/", StringComparison.Ordinal))
        {
            bool start = path.EndsWith("AbyssStartNode", StringComparison.Ordinal);
            icon.GameIcon = start ? "Abyss" : path.EndsWith("AbyssCrackSkeletonSpawner", StringComparison.Ordinal) ? "AbyssCrack" : null;
            (icon.Shape, icon.Color, icon.Text) = (start ? IconShape.Hexagon : IconShape.Circle, Green, start ? "深渊" : "");
            icon.Show = m => !m.HasTransitionable || m.TransitionableState <= 1;
        }
        else if (path.StartsWith("Metadata/Terrain/Leagues/Incursion/Objects/IncursionPortal", StringComparison.Ordinal))
        {
            (icon.Shape, icon.Text, icon.Show) = (IconShape.Hexagon, "穿越", StateBelow3);
        }
        else if (path == "Metadata/Terrain/Leagues/Synthesis/Objects/SynthesisPortal") icon.Text = name;
        else if (path.Contains("LegionInitiator", StringComparison.OrdinalIgnoreCase)) (icon.GameIcon, icon.Shape, icon.Text) = ("LegionInitiator", IconShape.Hexagon, "永恒军团");
        else if (game is not null && e.IsTargetable)
        {
            (icon.Size, icon.Priority, icon.Show) = (Settings.SizeDefaultIcon, IconPriority.VeryHigh, m => m.IsTargetable);
            icon.Text = game.IconId == "DelveRobot" ? "跟我来" : name;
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
