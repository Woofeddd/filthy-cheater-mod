using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class PreloadAlertSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public ToggleNode ShowInHideout { get; set; } = new(false);
    [Menu("Load Only Metadata", "Off: object types without a known path too, as numbers in the dumps.")]
    public ToggleNode LoadOnlyMetadata { get; set; } = new(true);
    public ToggleNode Essence { get; set; } = new(true);
    public ToggleNode PerandusBoxes { get; set; } = new(true);
    public ToggleNode CorruptedArea { get; set; } = new(true);
    [Menu("Corrupted Title", "Colors the area's name (MiscInformation) instead of a line of its own.")]
    public ToggleNode CorruptedTitle { get; set; } = new(true);
    public ToggleNode Masters { get; set; } = new(true);
    public ToggleNode Exiles { get; set; } = new(true);
    public ToggleNode Strongboxes { get; set; } = new(true);
    public ToggleNode Bestiary { get; set; } = new(true);
    public RangeNode<int> TextSize { get; set; } = new(16, 10, 50);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0, 200);
    public ColorNode DefaultTextColor { get; set; } = new(210, 210, 210);
    public ColorNode CorruptedAreaColor { get; set; } = new(208, 31, 144);
    public ColorNode RemnantOfCorruption { get; set; } = new(255, 255, 0);
    public ColorNode BestiaryColor { get; set; } = new(255, 165, 0);
    public ColorsNode EssenceColors { get; set; } = Colors(PreloadGroup.Essence);
    public ColorsNode PerandusColors { get; set; } = Colors(PreloadGroup.Perandus);
    public ColorsNode MasterColors { get; set; } = Colors(PreloadGroup.Master);
    public ColorsNode StrongboxColors { get; set; } = Colors(PreloadGroup.Strongbox);
    public ColorsNode ExileColors { get; set; } = Colors(PreloadGroup.Exile);

    static ColorsNode Colors(PreloadGroup group) => new(PreloadRules.All.Where(r => r.Group == group)
        .Select(r => (r.Setting, OverlayColors.Rgba((byte)(r.Rgb >> 16), (byte)(r.Rgb >> 8), (byte)r.Rgb))));
}

/// <summary>Says at the area's entrance what is in it. The server half knows the object types; ExileApi read the game's
/// list of loaded files for the same.</summary>
internal sealed class PreloadAlert : BaseSettingsPlugin<PreloadAlertSettings>
{
    const string Alerts = "preload_alerts.txt", Personal = "preload_alerts_personal.txt", DumpFolder = "Dumps", Meta = "Metadata/";
    const ushort F5 = 0x74;
    const string DefaultAlerts = """
        # Path of an object;text;color RRGGBB (or RRGGBBAA). Your own lines: preload_alerts_personal.txt
        Metadata/MiscellaneousObjects/Abyss/AbyssStartNode;Abyss;3CDCBE
        Metadata/MiscellaneousObjects/Breach/BreachObject;Breach;F064FF
        Metadata/MiscellaneousObjects/Affliction/AfflictionInitiator;Delirium Mirror;EBEBEB
        Metadata/MiscellaneousObjects/Expedition/ExpeditionDetonator;Expedition;FF963C
        Metadata/MiscellaneousObjects/PrimordialBosses/TangleAltar;Eldritch Altar (Eater);FF78C8
        Metadata/MiscellaneousObjects/PrimordialBosses/CleansingFireAltar;Eldritch Altar (Exarch);FF6E28
        Metadata/MiscellaneousObjects/MercenaryMarker;Mercenary;C8A06E
        Metadata/Terrain/Leagues/Legion/Objects/LegionInitiator;Legion;DCDCFF
        Metadata/Terrain/Leagues/Ritual/RitualRuneObject;Ritual;FF4646
        Metadata/Terrain/Leagues/Blight/Objects/BlightPump;Blight;BEE63C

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
        Description = $"What is in the area, from the moment you enter. F5 reads it again. Further objects: {Alerts} and {Personal} in the plugins' folder.";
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
            if (parts.Length < 2) LogError($"\"{line}\" is not path;text;color");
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
                alerts[rule?.Text ?? $"Essence of {name}"] = rule is null ? Settings.DefaultTextColor : Settings.EssenceColors[setting];
            }
            if (!alerts.Keys.Any(t => t.StartsWith("Essence of", StringComparison.Ordinal)) && _loaded.Any(p => p.EndsWith("Monolith", StringComparison.Ordinal)))
            {
                alerts["Remnant of Corruption"] = Settings.RemnantOfCorruption;
            }
        }
        bool corrupted = Settings.CorruptedArea && data is { Corrupted: true };
        GameController.AreaColorName = corrupted && Settings.CorruptedTitle ? Settings.CorruptedAreaColor.Value : null;
        if (corrupted && !Settings.CorruptedTitle) alerts["Corrupted Area"] = Settings.CorruptedAreaColor;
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
            alerts["Bestiary"] = Settings.BestiaryColor;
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
            alerts["Unknown Perandus Chest"] = Settings.PerandusColors["PerandusChestStandard"];
        }
        else if (Settings.Exiles && path.StartsWith("Metadata/Monsters/Exiles/Exile", StringComparison.Ordinal)
            && GameController.Game.DatTables.FindRowById("MonsterVarieties", path)?.GetString("Name") is { Length: > 0 } name)
        {
            alerts[$"Exile {name}"] = Settings.DefaultTextColor;
        }
    }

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
            if (loading) Hud.DrawLines(Graphics, GameController.LeftPanel, Settings.BackgroundColor, Graphics.Scale(Settings.TextSize), ("Loading...", OverlayColors.Rgba(255, 165, 0)));
            return;
        }
        Hud.DrawLines(Graphics, GameController.LeftPanel, Settings.BackgroundColor, Graphics.Scale(Settings.TextSize), [.. _lines]);
    }

    void DrawAll()
    {
        if (Graphics.BeginWindow("Preloads", ref _showAll, 600f, 500f))
        {
            IOverlayDraw ui = Graphics.LowLevel;
            foreach (var group in _loaded.GroupBy(Group))
            {
                ui.BeginTreeNode($"{group.Key} ({group.Count()})###{group.Key}");
                foreach (string path in group) ui.Text(path);
                ui.EndTreeNode();
            }
            ui.Separator();
            ui.BeginTreeNode("DrawAlerts");
            foreach (var (text, color) in _lines) ui.TextColored(color, text);
            ui.EndTreeNode();
            if (ui.Button("Close")) _showAll = false;
        }
        Graphics.EndWindow();
    }

    /// <summary>"Metadata/Chests/X/Y" to "Metadata/Chests".</summary>
    static string Group(string path) => string.Join('/', path.Split('/').SkipLast(1).Take(2)) is { Length: > 0 } group ? group : "Unknown";

    public override void DrawSettings()
    {
        IOverlayDraw ui = Graphics.LowLevel;
        if (ui.Button("Dump preloads")) Dump(_loaded);
        if (ui.Button("Dump grouped preloads")) Dump(_loaded.GroupBy(Group).SelectMany(g => g.Select(p => "    " + p).Prepend(g.Key)));
        if (ui.Button("Show all preloads")) _showAll = true;
        base.DrawSettings();
    }

    void Dump(IEnumerable<string> lines)
    {
        string folder = Path.Combine(DirectoryFullName, DumpFolder), file = Path.Combine(folder, $"{GameController.Area?.AreaId ?? "area"} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllLines(file, lines);
        LogMessage($"written: {file}");
    }
}
