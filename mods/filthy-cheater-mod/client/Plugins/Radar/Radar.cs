using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class RadarSettings : ISettings
{
    [Menu("Reload", "Reads targets.json again.")]
    public ButtonNode Reload { get; set; } = new();
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<float> CustomScale { get; set; } = new(1f, 0.1f, 10f);
    public ToggleNode DrawWalkableMap { get; set; } = new(true);
    public ColorNode TerrainColor { get; set; } = new(150, 150, 150, 150);
    [Menu("Maximum map texture dimension")]
    public RangeNode<int> MaximumMapTextureDimension { get; set; } = new(4096, 100, 4096);
    public RangeNode<int> MaximumPathCount { get; set; } = new(1000, 0, 1000);

    [Menu("Pathfinding", 1)]
    public EmptyNode PathfindingRoot { get; set; } = new();
    [Menu("Show paths to targets on map", 11, 1)]
    public ToggleNode ShowPathsToTargetsOnMap { get; set; } = new(true);
    [Menu("Default map path color", 12, 1)]
    public ColorNode DefaultMapPathColor { get; set; } = new(0, 128, 0);
    [Menu("Use rainbow colors for map paths", 13, 1)]
    public ToggleNode UseRainbowColorsForMapPaths { get; set; } = new(true);
    [Menu("Show all targets", "The names of all terrain tiles, to find names for targets.json.", 14, 1)]
    public ToggleNode ShowAllTargets { get; set; } = new(false);
    [Menu("Max target name count", "Show all targets: not those that are there more often.", 15, 1)]
    public RangeNode<int> MaxTargetNameCount { get; set; } = new(10, 1, 100);
    [Menu("Target name filter", "Show all targets and Show rooms: a regular expression.", 16, 1)]
    public TextNode TargetNameFilter { get; set; } = new();
    [Menu("Show rooms", 17, 1)]
    public ToggleNode ShowRooms { get; set; } = new(false);
    [Menu("Include tile paths as targets", "Show all targets: also the .tdt files.", 18, 1)]
    public ToggleNode IncludeTilePathsAsTargets { get; set; } = new(true);
    [Menu("Show selected targets", "The names of the targets from targets.json.", 19, 1)]
    public ToggleNode ShowSelectedTargets { get; set; } = new(true);
    [Menu("Enable target name background", 20, 1)]
    public ToggleNode EnableTargetNameBackground { get; set; } = new(true);
    [Menu("Target name color", 21, 1)]
    public ColorNode TargetNameColor { get; set; } = new(238, 130, 238);
    [Menu("Show path legend", 22, 1)]
    public ToggleNode ShowPathLegend { get; set; } = new(true);
    [Menu("Path legend position X", 23, 1)]
    public RangeNode<int> PathLegendPositionX { get; set; } = new(100, 0, 4000);
    [Menu("Path legend position Y", 24, 1)]
    public RangeNode<int> PathLegendPositionY { get; set; } = new(100, 0, 4000);

    [Menu("World paths", 2)]
    public EmptyNode WorldPathRoot { get; set; } = new();
    [Menu("Show paths to targets", 31, 2)]
    public ToggleNode ShowPathsToTargets { get; set; } = new(true);
    [Menu("Show paths to targets only with closed map", 32, 2)]
    public ToggleNode ShowPathsToTargetsOnlyWithClosedMap { get; set; } = new(true);
    [Menu("Use rainbow colors for paths", 33, 2)]
    public ToggleNode UseRainbowColorsForPaths { get; set; } = new(true);
    [Menu("Default path color", 34, 2)]
    public ColorNode DefaultPathColor { get; set; } = new(255, 0, 0);
    [Menu("Offset paths", "Paths that start in the same direction lie beside each other.", 35, 2)]
    public ToggleNode OffsetPaths { get; set; } = new(true);
    [Menu("Path thickness", 36, 2)]
    public RangeNode<float> PathThickness { get; set; } = new(1f, 1f, 20f);
    [Menu("Draw every Nth segment", 37, 2)]
    public RangeNode<int> DrawEveryNthSegment { get; set; } = new(1, 1, 10);

    [Menu("Instance dumps", "The area's terrain as a file in Radar\\instance_dumps.", 4)]
    public EmptyNode InstanceDumpRoot { get; set; } = new();
    [Menu("Auto dump on area change", 51, 4)]
    public ToggleNode AutoDumpOnAreaChange { get; set; } = new(false);
    [Menu("Manual dump hotkey", 52, 4)]
    public HotkeyNode ManualDumpHotkey { get; set; } = new("");
    [Menu("Run manual dump", 53, 4)]
    public ButtonNode ManualDumpButton { get; set; } = new();
    [Menu("Compress dumps", 54, 4)]
    public ToggleNode CompressDumps { get; set; } = new(true);
    [Menu("Include grids", "Also height, ground and fly grid.", 55, 4)]
    public ToggleNode IncludeGrids { get; set; } = new(true);

    [Menu("Debug", 3)]
    public EmptyNode DebugRoot { get; set; } = new();
    [Menu("Draw height map", 61, 3)]
    public ToggleNode DrawHeightMap { get; set; } = new(false);
    [Menu("Disable height adjust", 62, 3)]
    public ToggleNode DisableHeightAdjust { get; set; } = new(false);
    [Menu("Alternative edge method", 63, 3)]
    public ToggleNode AlternativeEdgeMethod { get; set; } = new(false);
    [Menu("Outline blur sigma", 64, 3)]
    public RangeNode<float> OutlineBlurSigma { get; set; } = new(0.438f, 0f, 20f);
    [Menu("Outline transition threshold", 65, 3)]
    public RangeNode<float> OutlineTransitionThreshold { get; set; } = new(0.07f, 0f, 1f);
    [Menu("Outline feather width", 66, 3)]
    public RangeNode<float> OutlineFeatherWidth { get; set; } = new(0.07f, 0f, 1f);
    [Menu("Skip edge detector", "Fills all ground that can't be walked on.", 67, 3)]
    public ToggleNode SkipEdgeDetector { get; set; } = new(false);
    [Menu("Skip recoloring", "With Skip edge detector: walkable green, blocked red.", 68, 3)]
    public ToggleNode SkipRecoloring { get; set; } = new(false);
    [Menu("Disable draw region limiting", "Also draws over open side panels.", 69, 3)]
    public ToggleNode DisableDrawRegionLimiting { get; set; } = new(false);
    [Menu("Ignore large panels", 70, 3)]
    public ToggleNode IgnoreLargePanels { get; set; } = new(false);
    [Menu("Ignore fullscreen panels", 41, 3)]
    public ToggleNode IgnoreFullscreenPanels { get; set; } = new(false);
    [Menu("Render in peaceful zones", 42, 3)]
    public ToggleNode RenderInPeacefulZones { get; set; } = new(true);
    [Menu("Map center offset X", 43, 3)]
    public RangeNode<int> MapCenterOffsetX { get; set; } = new(0, -1000, 1000);
    [Menu("Map center offset Y", 44, 3)]
    public RangeNode<int> MapCenterOffsetY { get; set; } = new(0, -1000, 1000);
}

/// <summary>The outline of the whole area on the map, the targets of targets.json with their names, and the ways to them: after ExileApi's Radar.</summary>
internal sealed class Radar : BaseSettingsPlugin<RadarSettings>
{
    const string Image = "Radar outline";
    const int GridStep = 2;

    const string FirstTargets = """
        {
          "*": [
            { "Name": "waypoint", "ExpectedCount": 1, "DisplayName": "Waypoint" },
            { "Name": "Metadata/MiscellaneousObjects/AreaTransition*", "ExpectedCount": 10, "DisplayName": "Exit", "TargetType": "Entity" }
          ]
        }
        """;

    static readonly uint[] Rainbow =
    [
        OverlayColors.Rgba(255, 0, 0), OverlayColors.Rgba(144, 238, 144), OverlayColors.Rgba(255, 255, 255), OverlayColors.Rgba(255, 255, 0), OverlayColors.Rgba(173, 216, 230),
        OverlayColors.Rgba(238, 130, 238), OverlayColors.Rgba(0, 0, 255), OverlayColors.Rgba(255, 165, 0), OverlayColors.Rgba(75, 0, 130),
    ];

    readonly record struct Point(float X, float Y, float Z);

    sealed class Route(Vector2 target, uint rainbow, uint? own, uint? entity)
    {
        public Vector2 Target => target;
        public uint Rainbow => rainbow;
        public uint? Own => own;
        public uint? Entity => entity;
        public Task<byte[]>? Field;
        public bool Read;
        public Point[] Way = [];
    }

    Dictionary<string, TargetDescription[]> _file = [];
    readonly TimeCache<bool> _largeMap;
    readonly List<(Route Route, Action<List<Vector2>> Tell, CancellationToken Until)> _asked = [];
    bool _middleWasDown;

    // Of the area.
    string _areaId = "";
    MapHackPath.WalkGrid? _grid;
    RadarOutline? _outline;
    RadarTiles? _tiles;
    float[] _heights = [];
    float _heightSign = 1f;
    long _nextTry;
    long _dumpAt = long.MaxValue;
    bool _search, _outlineSent;
    OutlineStyle _style = new();
    bool _flat;
    uint _entities;
    (int X, int Y) _playerCell;
    List<(TargetDescription Target, Regex Path)> _entityTargets = [];
    readonly Dictionary<string, List<Vector2>> _entityPlaces = [];
    readonly Dictionary<uint, (string Path, Vector2 At)> _seen = [];
    List<(TargetDescription Target, Vector2[] Places)> _targets = [];
    readonly Dictionary<Vector2, Route> _routes = [];
    List<(Vector2 At, string Text)> _allNames = [];
    List<RadarRoom> _rooms = [];

    public Radar()
    {
        Description = "Outline of the area on the map, targets with their names and the ways to them. The targets are in Radar\\targets.json in the mod's data folder; the file of ExileApi's Radar fits.";
        Order = -9;
        _largeMap = new(() => MapView.IsLargeMapOpen(GameController), 200);
    }

    string TargetsFile => Path.Combine(DirectoryFullName, "Radar", "targets.json");

    public override void OnLoad()
    {
        Settings.Reload.OnPressed += LoadTargets;
        Settings.ManualDumpHotkey.OnPressed += () => _dumpAt = 0;
        Settings.ManualDumpButton.OnPressed += () => _dumpAt = 0;
        // For other plugins; all places in grid cells. The way is told again whenever the player moved, until the token is cancelled or the area ends.
        GameController.PluginBridge.SaveMethod("Radar.LookForRoute", (Vector2 target, Action<List<Vector2>> tell, CancellationToken until) =>
        {
            if (_grid is { } grid) _asked.Add((new Route(target, 0, null, null) { Field = Task.Run(() => RadarMap.Field(grid, target)) }, tell, until));
        });
        GameController.PluginBridge.SaveMethod("Radar.ClusterTarget", (string name, int expectedCount) =>
            _grid is { } grid ? RadarMap.Find(new TargetDescription { Name = name, ExpectedCount = expectedCount }, Places(), [], grid) : []);
        LoadTargets();
    }

    void LoadTargets()
    {
        try
        {
            if (!File.Exists(TargetsFile))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TargetsFile)!);
                File.WriteAllText(TargetsFile, FirstTargets);
            }
            _file = RadarMap.ReadTargets(File.ReadAllText(TargetsFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { LogError($"can't read targets.json: {e.Message}"); }
        Forget();
    }

    public override void DrawSettings()
    {
        Graphics.LowLevel.Text($"Current area (for targets.json): {GameController.Game.World.CurrentAreaId}");
        base.DrawSettings();
    }

    public override void AreaChange(AreaInfo area) => Forget();

    public override void OnSettingsChanged()
    {
        _search = true;
        if (_grid is not null && (_style != StyleOfSettings() || _flat != Settings.DisableHeightAdjust)) DrawPicture();
    }

    OutlineStyle StyleOfSettings() => new(
        Settings.DrawHeightMap ? OutlineKind.Heights : Settings.AlternativeEdgeMethod ? OutlineKind.Soft : !Settings.SkipEdgeDetector ? OutlineKind.Edges : Settings.SkipRecoloring ? OutlineKind.Both : OutlineKind.Blocked,
        Settings.MaximumMapTextureDimension, Settings.OutlineBlurSigma, Settings.OutlineTransitionThreshold, Settings.OutlineFeatherWidth);

    void DrawPicture()
    {
        (_style, _flat, _outlineSent) = (StyleOfSettings(), Settings.DisableHeightAdjust, false);
        _outline = RadarOutline.Draw(_grid!, (x, y) => _flat ? 0f : HeightAt((int)x / GridStep, (int)y / GridStep), _style);
    }

    void Forget()
    {
        _areaId = "";
        _grid = null;
        _outline = null;
        _tiles = null;
        _outlineSent = false;
        _nextTry = 0;
        _dumpAt = long.MaxValue;
        _asked.Clear();
        _entityPlaces.Clear();
        _seen.Clear();
        _targets = [];
        _routes.Clear();
        _allNames = [];
        _rooms = [];
    }

    public override void Tick()
    {
        GameController.Server.Want(ServerTopic.Radar);
        string area = GameController.Game.World.CurrentAreaId;
        if (area.Length == 0 || GameController.Player is not { } player) return;
        if (area != _areaId) Forget();
        if (_grid is null && !ReadGround(area, player)) return;
        if (_tiles is null && GameController.Server.Radar is { } sent && sent.AreaId == area)
        {
            _tiles = new RadarTiles(sent);
            _search = true;
        }
        LookForEntities();
        if (_search) Search();
        UpdateWays(player);
        if (Environment.TickCount64 < _dumpAt || (_tiles is null && _dumpAt != 0)) return;
        _dumpAt = long.MaxValue;
        GameController.MainRunner.Run(Dump(area), this, "Radar dump");
    }

    IReadOnlyDictionary<string, List<Vector2>>[] Places() => _tiles is null ? [_entityPlaces] : [_tiles.Places, _entityPlaces];

    /// <summary>Reads the area in steps, so that the game goes on, then writes the file beside it.</summary>
    IEnumerator Dump(string area)
    {
        const int RowsAtOnce = 40;
        if (_grid is not { } grid || GameController.Game.Terrain.GetTerrainGrid(includeMinimapIcons: false, includeProjectileLayer: true) is not { } ground) yield break;
        int width = ground.Info.Width, height = ground.Info.Height;
        float[]? heights = null;
        int[]? walk = null, target = null;
        if (Settings.IncludeGrids)
        {
            (heights, walk, target) = (new float[width * height], new int[width * height], new int[width * height]);
            for (int y = 0; y < height; y++)
            {
                if (y % RowsAtOnce == RowsAtOnce - 1) yield return null;
                if (_grid != grid) yield break;
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    heights[i] = HeightAt(Math.Min(x / GridStep, grid.Width - 1), Math.Min(y / GridStep, grid.Height - 1));
                    walk[i] = ground.GetWalkabilityNibble(x, y);
                    target[i] = ground.GetWalkabilityNibble(x, y, 1);
                }
            }
        }
        const int Cells = RadarTiles.Cells;
        string name = GameController.Area?.AreaName ?? area;
        var tiles = (_tiles?.Places ?? []).SelectMany(p => p.Value.Select(at => (At: at, p.Key))).GroupBy(p => p.At, p => p.Key)
            .Select(g => new RadarDump.Tile((int)(g.Key.X - Cells / 2f), (int)(g.Key.Y - Cells / 2f), Cells, Cells, [.. g])).ToList();
        var rooms = (_tiles?.Rooms ?? []).Select(r => new RadarDump.Room(r.Path, r.X, r.X + r.Width, r.Y, r.Y + r.Height)).ToList();
        var dump = new RadarDump(name, width, height, heights, walk, target, tiles, rooms);
        string path = Path.Combine(DirectoryFullName, "Radar", "instance_dumps", string.Concat($"{area}_{name.Replace(' ', '_')}".Split(Path.GetInvalidFileNameChars())));
        bool compress = Settings.CompressDumps;
        Task writing = Task.Run(() => dump.Write(path, compress));
        while (!writing.IsCompleted) yield return null;
        if (writing.Exception is { } failed) LogError($"dump: {failed.InnerException?.Message}");
        else LogMessage($"dump written: {path}");
    }

    bool ReadGround(string area, WorldEntitySnapshot player)
    {
        const long RetryMs = 500;
        if (Environment.TickCount64 < _nextTry) return false;
        _nextTry = Environment.TickCount64 + RetryMs;
        ITerrainService terrain = GameController.Game.Terrain;
        if (terrain.GetTerrainGrid(includeMinimapIcons: false) is not { Info: { Width: >= 4, Height: >= 4 }, Layer0WalkabilityBytes.Length: > 0 } ground) return false;
        // The terrain's height may count the other way round than the z of things: the player stands on it.
        _heightSign = terrain.TryGetHeight(player.GridX, player.GridY, out float below) && MathF.Abs(-below - player.Position.Z) < MathF.Abs(below - player.Position.Z) ? -1f : 1f;
        _areaId = area;
        _grid = MapHackPath.BuildWalkGrid(ground, GridStep);
        _heights = new float[_grid.Width * _grid.Height];
        Array.Fill(_heights, float.NaN);
        DrawPicture();
        const long TilesComeWithinMs = 3000;
        if (Settings.AutoDumpOnAreaChange) _dumpAt = Environment.TickCount64 + TilesComeWithinMs;
        _playerCell = (-1, -1);
        _entities = 0;
        _entityTargets = [.. RadarMap.TargetsOf(_file, area).Where(t => t.TargetType == TargetType.Entity).Select(t => (t, RadarMap.Like(t.Name)))];
        _search = true;
        return true;
    }

    float HeightAt(int x, int y)
    {
        ref float height = ref _heights[y * _grid!.Width + x];
        if (float.IsNaN(height)) height = GameController.Game.Terrain.TryGetHeight((x + 0.5f) * GridStep, (y + 0.5f) * GridStep, out float z) && float.IsFinite(z) ? z * _heightSign : 0f;
        return height;
    }

    float HeightAt(Vector2 place) => HeightAt(Math.Clamp((int)place.X / GridStep, 0, _grid!.Width - 1), Math.Clamp((int)place.Y / GridStep, 0, _grid.Height - 1));

    /// <summary>Entity targets come and stay as the player gets near them.</summary>
    void LookForEntities()
    {
        EntityListWrapper entities = GameController.EntityListWrapper;
        if (_entityTargets.Count == 0 || entities.EntitiesVersion == _entities) return;
        _entities = entities.EntitiesVersion;
        foreach (WorldEntitySnapshot e in entities.Entities)
        {
            if (_seen.ContainsKey(e.EntityId) || !_entityTargets.Any(t => t.Path.IsMatch(e.MetadataPath))) continue;
            var at = new Vector2(e.GridX, e.GridY);
            _seen[e.EntityId] = (e.MetadataPath, at);
            if (!_entityPlaces.TryGetValue(e.MetadataPath, out List<Vector2>? places)) _entityPlaces[e.MetadataPath] = places = [];
            if (places.Contains(at)) continue;
            places.Add(at);
            _search = true;
        }
    }

    void Search()
    {
        _search = false;
        if (_grid is not { } grid) return;
        IReadOnlyDictionary<string, List<Vector2>>[] places = Places();
        _targets = [.. RadarMap.TargetsOf(_file, _areaId).Select(t => (t, RadarMap.Find(t, places, _tiles?.Rooms ?? [], grid))).Where(t => t.Item2.Length > 0)];

        foreach (Vector2 gone in _routes.Keys.Except(_targets.SelectMany(t => t.Places)).ToArray()) _routes.Remove(gone);
        foreach (var (target, found) in _targets)
        {
            foreach (Vector2 at in found)
            {
                if (_routes.ContainsKey(at) || _routes.Count >= Settings.MaximumPathCount) continue;
                uint? own = uint.TryParse(target.Color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint color) ? color : null;
                uint? entity = null;
                if (target.TargetType == TargetType.Entity)
                {
                    Regex path = RadarMap.Like(target.Name);
                    var near = _seen.Where(s => path.IsMatch(s.Value.Path)).OrderBy(s => Vector2.DistanceSquared(s.Value.At, at)).ToList();
                    if (near.Count > 0) entity = near[0].Key;
                }
                _routes[at] = new Route(at, Rainbow[_routes.Count % Rainbow.Length], own, entity) { Field = Task.Run(() => RadarMap.Field(grid, at)) };
            }
        }

        Regex? filter = null;
        try { if (Settings.TargetNameFilter.Value.Length > 0) filter = new Regex(Settings.TargetNameFilter, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50)); }
        catch (ArgumentException) { } // still being typed
        _allNames = !Settings.ShowAllTargets ? [] : [.. places.SelectMany(p => p)
            .Where(p => p.Value.Count <= Settings.MaxTargetNameCount && (Settings.IncludeTilePathsAsTargets || !p.Key.EndsWith(".tdt", StringComparison.OrdinalIgnoreCase)) && filter?.IsMatch(p.Key) != false)
            .SelectMany(p => p.Value.Select(at => (At: at, p.Key))).GroupBy(p => p.At, p => p.Key).Select(g => (g.Key, string.Join('\n', g.Distinct())))];
        _rooms = !Settings.ShowRooms || _tiles is null ? [] : [.. _tiles.Rooms.Where(r => filter?.IsMatch(r.Path) != false)];
    }

    void UpdateWays(WorldEntitySnapshot player)
    {
        var cell = ((int)player.GridX / GridStep, (int)player.GridY / GridStep);
        bool moved = cell != _playerCell;
        _playerCell = cell;
        foreach (Route route in _routes.Values) Update(route);
        _asked.RemoveAll(a => a.Until.IsCancellationRequested);
        foreach (var asked in _asked.ToArray())
        {
            if (!Update(asked.Route)) continue;
            try { asked.Tell([.. asked.Route.Way.Select(p => new Vector2(p.X, p.Y))]); }
            catch (Exception e)
            {
                LogError($"a plugin that asked for a way: {e.GetType().Name}: {e.Message}");
                _asked.Remove(asked);
            }
        }

        bool Update(Route route)
        {
            if (route.Field is not { IsCompletedSuccessfully: true } field || (!moved && route.Read)) return false;
            route.Read = true;
            List<(int X, int Y)> cells = RadarMap.Way(_grid!, field.Result, player.GridX, player.GridY);
            route.Way = [.. cells.Select(c => new Point((c.X + 0.5f) * GridStep, (c.Y + 0.5f) * GridStep, HeightAt(c.X, c.Y)))];
            return true;
        }
    }

    /// <summary>The way to an entity goes with it, or when it is opened; its name stays.</summary>
    bool IsShown(Route route) => route.Entity is not { } id || (GameController.EntityListWrapper.GetEntityById(id) is { } e && (e.Kind & WorldEntityKind.Opened) == 0);

    uint MapColor(Route route) => route.Own ?? (Settings.UseRainbowColorsForMapPaths ? route.Rainbow : Settings.DefaultMapPathColor);

    uint WorldColor(Route route) => route.Own ?? (Settings.UseRainbowColorsForPaths ? route.Rainbow : Settings.DefaultPathColor);

    public override void Render()
    {
        if (_grid is null || (!Settings.RenderInPeacefulZones && !GameController.InCombatArea) || Hud.CoversScreen(GameController, !Settings.IgnoreFullscreenPanels, !Settings.IgnoreLargePanels)) return;
        bool large = _largeMap.Value;
        if (MapView.TryGet(GameController, Graphics, large, out MapView map, Settings.CustomScale, new Vector2(Settings.MapCenterOffsetX, Settings.MapCenterOffsetY), !Settings.DisableDrawRegionLimiting))
        {
            DrawOutline(map);
            if (Settings.ShowPathsToTargetsOnMap) DrawWaysOnMap(map);
            DrawNames(map);
            DrawRooms(map);
        }
        if (Settings.ShowPathsToTargets && !(large && Settings.ShowPathsToTargetsOnlyWithClosedMap)) DrawWaysInWorld();
        if (Settings.ShowPathLegend) DrawLegend();
    }

    void DrawOutline(MapView map)
    {
        if (!Settings.DrawWalkableMap || _outline is not { } outline) return;
        if (!_outlineSent) Graphics.SetImage(Image, outline.Width, outline.Height, outline.Rgba);
        _outlineSent = true;
        if (map.TryPlace(outline, out Vector2 min, out Vector2 max, out Vector2 uv0, out Vector2 uv1)) Graphics.DrawImage(Image, min, max, uv0, uv1, _style.IsTinted ? Settings.TerrainColor : Hud.White);
    }

    void DrawWaysOnMap(MapView map)
    {
        const int Every = 3;
        int i = 0;
        foreach (Route route in _routes.Values.Where(IsShown))
        {
            // Each starts one later: ways over each other show all their colors.
            uint color = MapColor(route);
            for (int p = i++ % Every; p < route.Way.Length; p += Every)
            {
                if (map.TryProject(route.Way[p].X, route.Way[p].Y, route.Way[p].Z, out Vector2 at)) Graphics.DrawBox(at - new Vector2(2f), at + new Vector2(2f), color);
            }
        }
    }

    void DrawNames(MapView map)
    {
        IEnumerable<(Vector2 At, string Text)> names = Settings.ShowAllTargets ? _allNames
            : Settings.ShowSelectedTargets ? _targets.SelectMany(t => t.Places.Select(p => (p, t.Target.DisplayName))) : [];
        foreach (var (place, text) in names)
        {
            if (!map.TryProject(place.X, place.Y, HeightAt(place), out Vector2 at)) continue;
            Vector2 half = Graphics.MeasureText(text) / 2f;
            if (Settings.EnableTargetNameBackground) Graphics.DrawBox(at - half, at + half, OverlayColors.Rgba(0, 0, 0));
            Graphics.DrawText(text, at - half, Settings.TargetNameColor);
        }
    }

    void DrawRooms(MapView map)
    {
        bool middleDown = GameController.Game.Input.IsMouseButtonDown(MouseButton.Middle), pressed = middleDown && !_middleWasDown;
        _middleWasDown = middleDown;
        if (_rooms.Count == 0) return;
        float z = GameController.Player!.Position.Z;
        var rooms = new List<RoomOnMap>();
        foreach (RadarRoom room in _rooms)
        {
            bool seen = map.TryProject(room.X, room.Y, z, out Vector2 a) | map.TryProject(room.X + room.Width, room.Y, z, out Vector2 b)
                | map.TryProject(room.X + room.Width, room.Y + room.Height, z, out Vector2 c) | map.TryProject(room.X, room.Y + room.Height, z, out Vector2 d);
            if (seen) rooms.Add(new RoomOnMap(room, a, b, c, d));
        }
        var (mouseX, mouseY) = GameController.Game.Input.MousePosition;
        RoomOnMap? hovered = RoomOnMap.Under(rooms, new Vector2(mouseX, mouseY));
        const string Hint = "Room";
        Vector2 half = Graphics.MeasureText(Hint) / 2f;
        foreach (RoomOnMap room in rooms)
        {
            var (width, color) = room == hovered ? (3f, OverlayColors.Rgba(0, 255, 0)) : room.Room.Path == hovered?.Room.Path ? (2f, OverlayColors.Rgba(255, 165, 0, 220))
                : (1f, OverlayColors.Rgba(255, 255, 255, (byte)(hovered is null ? 110 : 80)));
            Graphics.DrawLine(room.A, room.B, width, color);
            Graphics.DrawLine(room.B, room.C, width, color);
            Graphics.DrawLine(room.C, room.D, width, color);
            Graphics.DrawLine(room.D, room.A, width, color);
            Graphics.DrawBox(room.Middle - half, room.Middle + half, OverlayColors.Rgba(0, 0, 0, 180));
            Graphics.DrawText(Hint, room.Middle - half, Hud.White);
        }
        if (hovered?.Room is not { } under) return;
        if (pressed) GameController.Game.Clipboard.SetText(under.Path);
        const string Terrain = "Metadata/Terrain/";
        IOverlayDraw ui = Graphics.LowLevel;
        ui.BeginTooltip();
        ui.Text(under.Path.StartsWith(Terrain, StringComparison.OrdinalIgnoreCase) ? under.Path[Terrain.Length..] : under.Path);
        ui.Separator();
        ui.Text(under.Path);
        ui.Text($"Min: {under.X}, {under.Y}");
        ui.Text($"Max: {under.X + under.Width}, {under.Y + under.Height}");
        ui.Text($"Size: {under.Width} x {under.Height}");
        if (_rooms.Count(r => r.Path == under.Path) is > 1 and var matches) ui.Text($"Matches: {matches}");
        ui.TextDisabled("Middle click to copy path");
        ui.EndTooltip();
    }

    void DrawWaysInWorld()
    {
        if (GameController.Player is not { } player || !Hud.TryProjector(GameController, Graphics, out MapHackDraw.FrameProjector view)
            || !TryPlace(new Point(player.GridX, player.GridY, player.Position.Z), out Vector2 start)) return;
        Vector2 screen = Graphics.ScreenSize;
        foreach (var beside in _routes.Values.Where(r => r.Way.Length > 1 && IsShown(r)).GroupBy(r => (r.Way[1].X - r.Way[0].X, r.Way[1].Y - r.Way[0].Y)))
        {
            Route[] routes = [.. beside];
            for (int i = 0; i < routes.Length; i++)
            {
                float shift = Settings.OffsetPaths ? (i - (routes.Length - 1) / 2f) * Settings.PathThickness : 0f;
                uint color = WorldColor(routes[i]);
                Vector2 last = start, from = start;
                for (int p = 1; p < routes[i].Way.Length && TryPlace(routes[i].Way[p], out Vector2 at); p++)
                {
                    Vector2 along = at - last, to = at;
                    if (along != Vector2.Zero) to += Vector2.Normalize(new Vector2(along.Y, -along.X)) * shift;
                    if (p % Settings.DrawEveryNthSegment == 0)
                    {
                        if (!IsOnScreen(from) && !IsOnScreen(to)) break;
                        Graphics.DrawLine(from, to, Settings.PathThickness, color);
                    }
                    (last, from) = (at, to);
                }
            }
        }

        bool TryPlace(Point p, out Vector2 at) => view.TryProject(p.X, p.Y, p.X * MapHackPath.GridToWorld, p.Y * MapHackPath.GridToWorld, p.Z, out at.X, out at.Y);

        bool IsOnScreen(Vector2 at) => at.X >= 0f && at.Y >= 0f && at.X <= screen.X && at.Y <= screen.Y;
    }

    void DrawLegend()
    {
        const float Padding = 10f, Line = 22f, Box = 14f, Width = 220f;
        (string Name, uint Color)[] lines = [.. _targets.SelectMany(t => t.Places.Select(p => (Name: t.Target.DisplayName, Color: _routes.TryGetValue(p, out Route? r) && IsShown(r) && r.Way.Length > 0 ? MapColor(r) : Hud.White)))
            .DistinctBy(l => l.Name)];
        if (lines.Length == 0) return;
        var at = new Vector2(Settings.PathLegendPositionX, Settings.PathLegendPositionY);
        Graphics.DrawBox(at - new Vector2(Padding), at + new Vector2(Width, 2f * Padding + lines.Length * Line), OverlayColors.Rgba(0, 0, 0, 180));
        foreach (var (name, color) in lines)
        {
            Graphics.DrawBox(at + new Vector2(0f, 2f), at + new Vector2(Box, Box + 2f), color);
            Graphics.DrawText(name, at + new Vector2(Box + 8f, 0f), Hud.White);
            at.Y += Line;
        }
    }
}
