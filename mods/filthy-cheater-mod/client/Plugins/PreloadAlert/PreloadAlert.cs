using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class PreloadAlertSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    [Menu("在藏身处显示")]
    public ToggleNode ShowInHideout { get; set; } = new(false);
    [Menu("只加载元数据", "关闭：也加载没有已知路径的对象类型，导出中显示为数字。")]
    public ToggleNode LoadOnlyMetadata { get; set; } = new(true);
    [Menu("精华")]
    public ToggleNode Essence { get; set; } = new(true);
    [Menu("普兰德斯宝箱")]
    public ToggleNode PerandusBoxes { get; set; } = new(true);
    [Menu("腐化区域")]
    public ToggleNode CorruptedArea { get; set; } = new(true);
    [Menu("腐化区域标题", "用颜色标出区域名称（杂项信息）而不是单独一行。")]
    public ToggleNode CorruptedTitle { get; set; } = new(true);
    [Menu("大师")]
    public ToggleNode Masters { get; set; } = new(true);
    [Menu("流放者")]
    public ToggleNode Exiles { get; set; } = new(true);
    [Menu("保险箱")]
    public ToggleNode Strongboxes { get; set; } = new(true);
    [Menu("猎魔")]
    public ToggleNode Bestiary { get; set; } = new(true);
    [Menu("文字大小")]
    public RangeNode<int> TextSize { get; set; } = new(16, 10, 50);
    [Menu("背景颜色")]
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0, 200);
    [Menu("默认文字颜色")]
    public ColorNode DefaultTextColor { get; set; } = new(210, 210, 210);
    [Menu("腐化区域颜色")]
    public ColorNode CorruptedAreaColor { get; set; } = new(208, 31, 144);
    [Menu("腐化残余颜色")]
    public ColorNode RemnantOfCorruption { get; set; } = new(255, 255, 0);
    [Menu("猎魔颜色")]
    public ColorNode BestiaryColor { get; set; } = new(255, 165, 0);
    [Menu("精华颜色")]
    public ColorsNode EssenceColors { get; set; } = Colors(PreloadGroup.Essence);
    [Menu("普兰德斯宝箱颜色")]
    public ColorsNode PerandusColors { get; set; } = Colors(PreloadGroup.Perandus);
    [Menu("大师颜色")]
    public ColorsNode MasterColors { get; set; } = Colors(PreloadGroup.Master);
    [Menu("保险箱颜色")]
    public ColorsNode StrongboxColors { get; set; } = Colors(PreloadGroup.Strongbox);
    [Menu("流放者颜色")]
    public ColorsNode ExileColors { get; set; } = Colors(PreloadGroup.Exile);

    static ColorsNode Colors(PreloadGroup group)
    {
        PreloadRule[] rules = [.. PreloadRules.All.Where(r => r.Group == group)];
        return new ColorsNode(rules.Select(r => (r.Setting, OverlayColors.Rgba((byte)(r.Rgb >> 16), (byte)(r.Rgb >> 8), (byte)r.Rgb))))
        {
            DisplayNames = rules.DistinctBy(r => r.Setting).ToDictionary(r => r.Setting, r => r.Text),
        };
    }
}

/// <summary>Says at the area's entrance what is in it. The server half knows the object types; ExileApi read the game's
/// list of loaded files for the same.</summary>
internal sealed class PreloadAlert : BaseSettingsPlugin<PreloadAlertSettings>
{
    const string Alerts = "preload_alerts.txt", Personal = "preload_alerts_personal.txt", DumpFolder = "Dumps", Meta = "Metadata/";
    const ushort F5 = 0x74;
    const string DefaultAlerts = """
        # 对象路径;文字;颜色 RRGGBB（或 RRGGBBAA）。自定义行：preload_alerts_personal.txt
        Metadata/MiscellaneousObjects/Abyss/AbyssStartNode;深渊;3CDCBE
        Metadata/MiscellaneousObjects/Breach/BreachObject;裂隙;F064FF
        Metadata/MiscellaneousObjects/Affliction/AfflictionInitiator;惊悸迷雾之镜;EBEBEB
        Metadata/MiscellaneousObjects/Expedition/ExpeditionDetonator;先祖秘藏;FF963C
        Metadata/MiscellaneousObjects/PrimordialBosses/TangleAltar;灭界者祭坛;FF78C8
        Metadata/MiscellaneousObjects/PrimordialBosses/CleansingFireAltar;焚界者祭坛;FF6E28
        Metadata/MiscellaneousObjects/MercenaryMarker;佣兵;C8A06E
        Metadata/Terrain/Leagues/Legion/Objects/LegionInitiator;永恒军团;DCDCFF
        Metadata/Terrain/Leagues/Ritual/RitualRuneObject;仪式;FF4646
        Metadata/Terrain/Leagues/Blight/Objects/BlightPump;菌潮;BEE63C
        """;

    Dictionary<string, (string Text, uint? Color)> _config = [];
    readonly Dictionary<string, uint> _external = [];
    List<(string Text, uint Color)> _lines = [];
    List<string> _loaded = [];
    Dictionary<uint, string>? _paths;
    HashSet<string> _entityPaths = [];
    PreloadSnapshot? _parsed;
    int _parsedEntities;
    long _entered;
    bool _showAll, _f5;

    public PreloadAlert()
    {
        Order = -40;
        Name = "预加载提示";
        Description = $"进入区域时提示城内有什么。F5 会重新读取。更多对象可写入插件文件夹中的 {Alerts} 和 {Personal}。";
    }

    public override void OnLoad()
    {
        GameController.PluginBridge.SaveMethod("PreloadAlert.AddPreload", (Action<string, uint>)((text, color) =>
        {
            _external[text] = color;
            _parsed = null;
        }));
        ReadConfig();
    }

    public override void OnSettingsChanged() => Forget();

    void Forget() => (_parsed, _parsedEntities) = (null, -1);

    void ReadConfig()
    {
        _config = [];
        foreach (string line in ConfigFile.ReadLines(this, Alerts, DefaultAlerts).Concat(ConfigFile.ReadLines(this, Personal, "# Path of an object;text;color RRGGBB\n")))
        {
            string[] parts = line.Split(';', 3, StringSplitOptions.TrimEntries);
            if (parts.Length < 2) LogError($"\"{line}\" 不是 path;text;color 格式");
            else _config[parts[0]] = (parts[1], parts.Length == 3 && ConfigFile.TryColor(parts[2], out uint color) ? color : null);
        }
        _paths = null;
    }

    public override void AreaChange(AreaInfo area)
    {
        _entered = Environment.TickCount64;
        _external.Clear();
        _entityPaths = [];
        (_lines, _loaded, _showAll) = ([], [], false);
        Forget();
    }

    public override void EntityAdded(WorldEntitySnapshot entity) => _entityPaths.Add(entity.MetadataPath);

    public override void Tick()
    {
        GameController.Server.Want(ServerTopic.Preload);
        bool f5 = GameController.Game.Input.IsKeyDown(F5);
        if (f5 && !_f5)
        {
            ReadConfig();
            Forget();
        }
        _f5 = f5;
        PreloadSnapshot? now = GameController.Server.Preload;
        if (GameController.Area is not { } area || (area.IsHideout && !Settings.ShowInHideout) || (now == _parsed && _entityPaths.Count == _parsedEntities && now is not null)) return;
        if (now is not null && now.AreaId != area.AreaId) return;
        (_parsed, _parsedEntities) = (now, _entityPaths.Count);
        Parse(now);
    }

    void Parse(PreloadSnapshot? data)
    {
        _paths ??= KnownPaths();
        var loaded = new HashSet<string>(_entityPaths);
        foreach (uint type in data?.Types ?? [])
        {
            if (_paths.TryGetValue(type, out string? path)) loaded.Add(path);
            else if (!Settings.LoadOnlyMetadata) loaded.Add($"0x{type:X8}");
        }
        _loaded = [.. loaded.Order(StringComparer.Ordinal)];
        var alerts = new Dictionary<string, uint>(_external);
        foreach (string path in _loaded) Check(path, alerts);
        if (Settings.Essence)
        {
            foreach (string name in data?.Essences ?? [])
            {
                string setting = "EssenceOf" + name;
                PreloadRule? rule = PreloadRules.All.FirstOrDefault(r => r.Setting == setting);
                alerts[rule?.Text ?? EssenceLabel(name)] = rule is null ? Settings.DefaultTextColor : Settings.EssenceColors[setting];
            }
            // Rule texts are localized; every essence line contains “精华”.
            if (!alerts.Keys.Any(t => t.Contains("精华", StringComparison.Ordinal)) && _loaded.Any(p => p.EndsWith("Monolith", StringComparison.Ordinal)))
            {
                alerts["腐化残余"] = Settings.RemnantOfCorruption;
            }
        }
        bool corrupted = Settings.CorruptedArea && data is { Corrupted: true };
        GameController.AreaColorName = corrupted && Settings.CorruptedTitle ? Settings.CorruptedAreaColor.Value : null;
        if (corrupted && !Settings.CorruptedTitle) alerts["腐化区域"] = Settings.CorruptedAreaColor;
        _lines = [.. alerts.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => (a.Key, a.Value))];
    }

    void Check(string path, Dictionary<string, uint> alerts)
    {
        if (_config.TryGetValue(path, out var own))
        {
            alerts[own.Text] = own.Color ?? Settings.DefaultTextColor;
            return;
        }
        if (Settings.Bestiary && path.Contains("/LeagueBestiary/", StringComparison.Ordinal) && path.StartsWith("Metadata/Monsters/", StringComparison.Ordinal))
        {
            alerts["猎魔"] = Settings.BestiaryColor;
            return;
        }
        if (Match(path) is { } rule)
        {
            var (on, colors) = rule.Group switch
            {
                PreloadGroup.Essence => (Settings.Essence, Settings.EssenceColors),
                PreloadGroup.Perandus => (Settings.PerandusBoxes, Settings.PerandusColors),
                PreloadGroup.Strongbox => (Settings.Strongboxes, Settings.StrongboxColors),
                PreloadGroup.Master => (Settings.Masters, Settings.MasterColors),
                _ => (Settings.Exiles, Settings.ExileColors),
            };
            if (on) alerts[rule.Text] = colors[rule.Setting];
        }
        else if (Settings.PerandusBoxes && path.StartsWith("Metadata/Chests/PerandusChests", StringComparison.Ordinal))
        {
            alerts["未知普兰德斯宝箱"] = Settings.PerandusColors["PerandusChestStandard"];
        }
        else if (Settings.Exiles && path.StartsWith("Metadata/Monsters/Exiles/Exile", StringComparison.Ordinal)
            && GameController.Game.DatTables.FindRowById("MonsterVarieties", path)?.GetString("Name") is { Length: > 0 } name)
        {
            alerts[$"流放者 {name}"] = Settings.DefaultTextColor;
        }
    }

    /// <summary>Server essence ids that are not in the 24 default preload rules.</summary>
    internal static string EssenceLabel(string name) => name switch
    {
        "Desolation" => "哀恸精华",
        "NotEssence" => "非精华",
        _ => "未识别的精华",
    };

    /// <summary>The rule for a metadata path; of several the longest ("StrongboxDivination" is not a "Strongbox").</summary>
    internal static PreloadRule? Match(string path) => path.StartsWith(Meta, StringComparison.Ordinal)
        ? PreloadRules.All.Where(r => r.Group is PreloadGroup.Master or PreloadGroup.Exile
            ? path.EndsWith(r.Path, StringComparison.OrdinalIgnoreCase)
            : path.AsSpan(Meta.Length).StartsWith(r.Path, StringComparison.OrdinalIgnoreCase)).MaxBy(r => r.Path.Length) : null;

    /// <summary>The server sends types as hashes: every path that can be behind one.</summary>
    Dictionary<uint, string> KnownPaths()
    {
        var paths = new Dictionary<uint, string>();
        foreach (var (table, column) in new[] { ("MonsterVarieties", "Id"), ("Chests", "Id"), ("NPCs", "Id"), ("MiscObjects", "EffectVirtualPath") })
        {
            foreach (IDatRow row in GameController.Game.DatTables.GetTable(table)?.Rows ?? [])
            {
                if (row.GetString(column) is { Length: > 0 } path) paths[ServerData.TypeHash(path)] = path;
            }
        }
        foreach (string path in _config.Keys.Append("Metadata/MiscellaneousObjects/Monolith").Append("Metadata/MiscellaneousObjects/MiniMonolith")) paths[ServerData.TypeHash(path)] = path;
        return paths;
    }

    public override void Render()
    {
        if (_showAll) DrawAll();
        if (GameController.Area is not { IsTown: false } area || GameController.Game.Screens.IsPanelOpen(GamePanel.Stash) || Hud.IsTooltipOverPanels(GameController)) return;
        if (_lines.Count == 0)
        {
            // Without the server's list only for a moment: what is seen on the way comes in time.
            const long LoadingMs = 3000;
            bool loading = (!area.IsHideout || Settings.ShowInHideout) && GameController.Server.Preload?.AreaId != area.AreaId && Environment.TickCount64 - _entered < LoadingMs;
            if (loading) Hud.DrawLines(Graphics, GameController.LeftPanel, Settings.BackgroundColor, Graphics.Scale(Settings.TextSize), ("加载中…", OverlayColors.Rgba(255, 165, 0)));
            return;
        }
        Hud.DrawLines(Graphics, GameController.LeftPanel, Settings.BackgroundColor, Graphics.Scale(Settings.TextSize), [.. _lines]);
    }

    void DrawAll()
    {
        if (Graphics.BeginWindow("预加载列表", ref _showAll, 600f, 500f))
        {
            IOverlayDraw ui = Graphics.LowLevel;
            foreach (var group in _loaded.GroupBy(Group))
            {
                ui.BeginTreeNode($"{group.Key} ({group.Count()})###{group.Key}");
                foreach (string path in group) ui.Text(path);
                ui.EndTreeNode();
            }
            ui.Separator();
            ui.BeginTreeNode("绘制提示");
            foreach (var (text, color) in _lines) ui.TextColored(color, text);
            ui.EndTreeNode();
            if (ui.Button("关闭")) _showAll = false;
        }
        Graphics.EndWindow();
    }

    /// <summary>"Metadata/Chests/X/Y" to "Metadata/Chests".</summary>
    static string Group(string path) => string.Join('/', path.Split('/').SkipLast(1).Take(2)) is { Length: > 0 } group ? group : "未知";

    public override void DrawSettings()
    {
        IOverlayDraw ui = Graphics.LowLevel;
        if (ui.Button("导出预加载")) Dump(_loaded);
        if (ui.Button("导出分组预加载")) Dump(_loaded.GroupBy(Group).SelectMany(g => g.Select(p => "    " + p).Prepend(g.Key)));
        if (ui.Button("显示全部预加载")) _showAll = true;
        base.DrawSettings();
    }

    void Dump(IEnumerable<string> lines)
    {
        string folder = Path.Combine(DirectoryFullName, DumpFolder), file = Path.Combine(folder, $"{GameController.Area?.AreaId ?? "area"} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllLines(file, lines);
        LogMessage($"已写入：{file}");
    }
}
