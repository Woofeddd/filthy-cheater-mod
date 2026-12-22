using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;
using LocalExile.Client.Sdk.Protocol;

namespace FilthyCheater.Client;

internal enum MapTargetKind : byte
{
    Waypoint = 0,
    Checkpoint = 1,
    Exit = 2,
    Objective = 3,
    Boss = 4,
    Loot = 5, // ground item the active item filter marks "Red Star"; drawn only, never traced
}

internal readonly record struct MapTarget(
    MapTargetKind Kind,
    string Label,
    float Gx,
    float Gy,
    float Wx,
    float Wy,
    float Wz);

/// <summary>Phase 2 C->S subscription toggle sent on channel "filthy-cheater-mod" via LECE 0x02CA slot 0xA0.</summary>
public sealed record MapMobsSubscribe(bool Enabled);

/// <summary>Compact hostile monster coordinate entry in a Phase 2 server snapshot.</summary>
public sealed record MapMobWire(uint Id, int X, int Y, byte Rarity, string? VarietyId);

/// <summary>Phase 2 S->C area-wide hostile monster snapshot delivered every 1 s when subscribed.</summary>
public sealed record MapMobsSnapshot(string AreaId, List<MapMobWire> Mobs);

internal sealed class MapHackSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("Toggle key")]
    public HotkeyNode Hotkey { get; set; } = new("F9");

    [Menu("Map", 1)]
    public EmptyNode MapRoot { get; set; } = new();
    [Menu("Map outline", "Wall edges of the whole area.", parentIndex: 1)]
    public ToggleNode Reveal { get; set; } = new(true);
    [Menu("Red star items", "Ground items your item filter gives a red star on the minimap.", parentIndex: 1)]
    public ToggleNode RedStarLoot { get; set; } = new(true);
    [Menu("Always draw as large map", 11, 1)]
    public ToggleNode ForceLargeMap { get; set; } = new(false);
    [Menu("Large map zoom", 12, 1)]
    public RangeNode<float> LargeMapZoom { get; set; } = new(1f, 0.4f, 2.5f);

    [Menu("Trace lines and target icons", "Dotted paths from you to the targets.", 2)]
    public ToggleNode TraceLines { get; set; } = new(true);
    [Menu("Max trace targets", "Nearest first, by priority. Fewer is faster.", parentIndex: 2)]
    public RangeNode<int> MaxTraceTargets { get; set; } = new(6, 1, 12);
    [Menu("Targets", 21, 2)]
    public ChoicesNode TraceTargets { get; set; } = new("Waypoint", "Checkpoint", "Exit", "Objective", "Boss"); // as in MapTargetKind

    [Menu("Monsters", 3)]
    public EmptyNode MobRoot { get; set; } = new();
    [Menu("Monster icons", 31, 3)]
    public ToggleNode MobDisplay { get; set; } = new(true);
    [Menu("Pack boxes", "Monsters within 30 cells as one box with counts per rarity.", parentIndex: 3)]
    public ToggleNode MobPacks { get; set; } = new(true);
    [Menu("From rarity", 32, 3)]
    public ListNode MobMinRarity { get; set; } = new("Normal", "Normal", "Magic", "Rare", "Unique");

    [Menu("Map icons", "Shrines, strongboxes, essences, league mechanics.", 4)]
    public ToggleNode MapIcons { get; set; } = new(true);
    [Menu("Hidden icons too", "Those the game shows only once you discover them.", parentIndex: 4)]
    public ToggleNode HiddenIcons { get; set; } = new(true);
    [Menu("Names on the large map", 41, 4)]
    public ToggleNode IconLabels { get; set; } = new(true);
    [Menu("Icon size %", 42, 4)]
    public RangeNode<int> IconSize { get; set; } = new(100, 50, 200);
    [Menu("Icon kinds", 43, 4)]
    public ChoicesNode IconKinds { get; set; } = new(Enum.GetNames<MapIconKind>());

    public bool IsTargetEnabled(MapTargetKind kind) => TraceTargets[(int)kind];
}

/// <summary>Map outline, trace lines to targets, monsters and packs, map icons and red star items over the game or its large map.</summary>
internal sealed class MapHack : BaseSettingsPlugin<MapHackSettings>
{
    private const long MobRefreshIntervalMs = 100;
    private const long TargetRefreshIntervalMs = 500;
    // Paths are recomputed when the player moved, the targets changed, or as a slow fallback; never while standing still.
    private const long PathRefreshIntervalMs = 3000;
    private const long PathMinIntervalMs = 250;
    private const float PathRecomputeMoveCells = 4f;
    private const long LargeMapProbeIntervalMs = 200;
    private const long ServerSnapshotStaleMs = 3500;
    private const long LootRefreshIntervalMs = 250;
    private const int MaxLootStars = 24;

    private readonly List<IDisposable> _disposables = [];
    private readonly CancellationTokenSource _cts = new();

    private volatile bool _disposed;

    // Area terrain cache (built once per area, never per frame).
    private string _areaId = string.Empty;
    private uint _areaTileHash;
    private float _heightSign = 1f;
    private bool _heightSignCalibrated;
    private MapHackPath.WalkGrid? _walkGrid;
    private MapHackPath.ContourSegment[] _contours = [];
    private long _nextTerrainRetryMs;

    // Per-area caches to avoid repeated native queries.
    private readonly Dictionary<uint, string> _displayNameCache = [];
    private readonly HashSet<uint> _deployedIds = [];

    // Targets & background A* paths.
    private MapTarget[] _targets = [];
    private volatile MapHackPath.TracePath[] _tracePaths = [];
    private readonly MapHackPath.AStarWorkspace _astar = new();
    private int _pathJobRunning;
    private float _lastPathPlayerGx = float.NaN;
    private float _lastPathPlayerGy = float.NaN;
    private long _lastPathLaunchMs;
    private bool _targetsChanged;
    private double _pathMsLast;
    private long _lastTargetRefreshMs;

    // Mobs & packs (refreshed every 100 ms, never clustered per frame).
    private readonly Dictionary<uint, MapHackDraw.MobPoint> _mobScratch = new(256);
    private readonly List<(MapHackDraw.MobPoint Mob, float DistSq)> _mobSortScratch = new(256);
    private MapHackDraw.MobPoint[] _mobs = [];
    private MapHackDraw.MobPack[] _packs = [];
    private long _lastMobRefreshMs;

    // Red Star loot: the filter's minimap-icon codes for "MinimapIcon 0|1|2 Red Star", asked from the game's own
    // filter parser once (null = not known yet), and a per-area cache of which ground items carry one.
    private int[]? _redStarCodes;
    private long _redStarRetryAtMs;
    private readonly Dictionary<uint, bool> _redStarCache = [];
    private volatile bool _filterReloaded;
    private MapTarget[] _loot = [];
    private long _lastLootRefreshMs;

    // Map icons (minimap icons of the whole area, hidden ones too, plus strongbox chests), refreshed every 500 ms.
    private const long IconRefreshIntervalMs = 500;
    private MapIcon[] _icons = [];
    private long _lastIconRefreshMs;
    private readonly Dictionary<uint, string?> _strongboxCache = [];

    // Phase 2 server monster snapshot state.
    private readonly Lock _serverGate = new();
    private MapMobsSnapshot? _serverSnapshot;
    private long _serverSnapshotAtMs;
    private bool _serverSubscribed;
    private long _lastSubscribeSendMs;

    // Large Overlay Map detection & UI options.
    private bool _largeMapOpen;
    private long _lastLargeMapProbeMs;

    // Live render telemetry (displayed in Insert settings menu and control action).
    private double _drawMsLast;
    private double _drawMsAvg;
    private double _drawMsPeak;
    private float _lastOverlayFps;
    private int _framesMeasured;

    public MapHack()
    {
        Description = "Works in the world view and on the large map (Tab).";
        Order = -10;
    }

    private IGameServices Game => GameController.Game;
    private INetChannel Net => GameController.Context.Net;

    public override void OnLoad()
    {
        Settings.Hotkey.OnPressed += () => Settings.Enable.Value = !Settings.Enable;
        Game.Lifecycle.AreaLeft += OnAreaLeft;
        Net.HandshakeCompleted += OnHandshakeCompleted;
        Game.ItemFilter.FilterReloaded += OnFilterReloaded;
        _disposables.Add(Net.On<MapMobsSnapshot>(OnServerMobsSnapshot, "MapMobsSnapshot"));
        _disposables.Add(Game.Overlay.RegisterControlAction("filthy-cheater-mod", "maphack_status", HandleStatusAction));
        SyncServerSubscription(force: false);
    }

    public override void OnUnload()
    {
        _disposed = true;
        _cts.Cancel();
        if (_serverSubscribed) SendServerSubscribe(false);
        Game.Lifecycle.AreaLeft -= OnAreaLeft;
        Net.HandshakeCompleted -= OnHandshakeCompleted;
        Game.ItemFilter.FilterReloaded -= OnFilterReloaded;
        foreach (IDisposable d in _disposables) d.Dispose();
        _cts.Dispose();
    }

    /// <summary>Everything is read again at once with the new settings.</summary>
    public override void OnSettingsChanged()
    {
        if (!Settings.Enable) _tracePaths = [];
        _lastPathLaunchMs = 0;
        _lastTargetRefreshMs = 0;
        _lastMobRefreshMs = 0;
        _lastIconRefreshMs = 0;
        SyncServerSubscription(force: false);
    }

    public override void AreaChange(AreaInfo area)
    {
        InvalidateAreaState(keepAreaId: area.AreaId);
        SyncServerSubscription(force: true);
    }

    private void OnAreaLeft(string _) => InvalidateAreaState();

    private void OnHandshakeCompleted(ServerHandshake _) => SyncServerSubscription(force: true);

    // Game thread: only flag it, the render thread owns the cache.
    private void OnFilterReloaded(ItemFilterReloadedEventArgs _) => _filterReloaded = true;

    private void OnServerMobsSnapshot(MapMobsSnapshot snapshot)
    {
        if (snapshot is null || string.IsNullOrEmpty(snapshot.AreaId)) return;
        lock (_serverGate)
        {
            _serverSnapshot = snapshot;
            _serverSnapshotAtMs = Environment.TickCount64;
        }
    }

    private void InvalidateAreaState(string? keepAreaId = null)
    {
        _areaId = string.Empty;
        _areaTileHash = 0;
        _heightSignCalibrated = false;
        _heightSign = 1f;
        _walkGrid = null;
        _contours = [];
        _targets = [];
        _tracePaths = [];
        _mobs = [];
        _packs = [];
        _displayNameCache.Clear();
        _redStarCache.Clear();
        _loot = [];
        _icons = [];
        _strongboxCache.Clear();
        _lastIconRefreshMs = 0;
        _lastLootRefreshMs = 0;
        _lastPathPlayerGx = float.NaN;
        _lastPathPlayerGy = float.NaN;
        _lastPathLaunchMs = 0;
        _lastTargetRefreshMs = 0;
        _lastMobRefreshMs = 0;
        _nextTerrainRetryMs = 0;
        lock (_serverGate)
        {
            if (keepAreaId is null
                || _serverSnapshot is null
                || !string.Equals(_serverSnapshot.AreaId, keepAreaId, StringComparison.Ordinal))
            {
                _serverSnapshot = null;
                _serverSnapshotAtMs = 0;
            }
        }
    }

    private void SyncServerSubscription(bool force)
    {
        MapHackSettings s = Settings;
        bool want = !_disposed
            && s.Enable
            && (s.MobDisplay || s.MobPacks || (s.TraceLines && s.IsTargetEnabled(MapTargetKind.Boss)));

        if (!force && want == _serverSubscribed) return;

        long now = Environment.TickCount64;
        // Rate-limit only redundant forced re-sends; always deliver genuine state transitions immediately.
        if (want == _serverSubscribed && now - _lastSubscribeSendMs < 500) return;

        SendServerSubscribe(want);
    }

    private void SendServerSubscribe(bool enabled)
    {
        try
        {
            if (!Net.Transport.IsConnected)
            {
                _serverSubscribed = false;
                return;
            }
            Net.Send(new MapMobsSubscribe(enabled), "MapMobsSubscribe");
            _serverSubscribed = enabled;
            _lastSubscribeSendMs = Environment.TickCount64;
        }
        catch
        {
            _serverSubscribed = false;
        }
    }

    public override void Render()
    {
        MapHackSettings s = Settings;
        IOverlayDraw ui = Graphics.LowLevel;
        long now = Environment.TickCount64;

        string currentArea = Game.World.CurrentAreaId;
        if (string.IsNullOrEmpty(currentArea)) return;

        // Area change check (covers hot-reload and cases where AreaEntered already fired before Load).
        if (!string.Equals(currentArea, _areaId, StringComparison.Ordinal))
        {
            InvalidateAreaState(keepAreaId: currentArea);
            _areaId = currentArea;
            SyncServerSubscription(force: false);
        }
        else if (!_serverSubscribed && now - _lastSubscribeSendMs >= 2000)
        {
            SyncServerSubscription(force: false);
        }

        WorldEntitySnapshot? localPlayer = Game.World.GetLocalPlayer();
        if (localPlayer is null) return;

        float playerGx = localPlayer.GridX;
        float playerGy = localPlayer.GridY;
        float playerWx = localPlayer.Position.X;
        float playerWy = localPlayer.Position.Y;
        float playerWz = localPlayer.Position.Z;
        if (playerWx == 0f && playerWy == 0f)
        {
            playerWx = playerGx * MapHackPath.GridToWorld;
            playerWy = playerGy * MapHackPath.GridToWorld;
        }

        // Load terrain & extract contours ONCE per area (never per frame).
        if (_walkGrid is null && now >= _nextTerrainRetryMs)
        {
            TryBuildAreaTerrain(currentArea, playerGx, playerGy, playerWz, now);
        }

        // Probe Tab Large Map open state every 200 ms.
        if (now - _lastLargeMapProbeMs >= LargeMapProbeIntervalMs)
        {
            _lastLargeMapProbeMs = now;
            _largeMapOpen = DetectLargeMapOpen();
        }

        // Refresh hostile mobs & pack clusters every 100 ms.
        bool needMobs = s.MobDisplay || s.MobPacks || (s.TraceLines && s.IsTargetEnabled(MapTargetKind.Boss));
        if (needMobs && now - _lastMobRefreshMs >= MobRefreshIntervalMs)
        {
            _lastMobRefreshMs = now;
            RefreshMobsAndPacks(currentArea, playerGx, playerGy, playerWz, (byte)s.MobMinRarity.Index, s.MobPacks, now);
        }

        // Refresh map targets every 500 ms.
        if (s.TraceLines && s.TraceTargets != 0 && now - _lastTargetRefreshMs >= TargetRefreshIntervalMs)
        {
            _lastTargetRefreshMs = now;
            RefreshTargets((byte)s.TraceTargets.Value, playerGx, playerGy, playerWz);
        }

        if (s.MapIcons && now - _lastIconRefreshMs >= IconRefreshIntervalMs)
        {
            _lastIconRefreshMs = now;
            RefreshIcons(s.HiddenIcons, s.IconKinds, playerWz);
        }

        if (s.RedStarLoot && now - _lastLootRefreshMs >= LootRefreshIntervalMs)
        {
            _lastLootRefreshMs = now;
            RefreshRedStarLoot(playerGx, playerGy, playerWz, now);
        }

        // Recompute A* trace lines on a background Task only when moved > 10 cells or >= 500 ms elapsed.
        if (s.TraceLines && s.TraceTargets != 0 && _walkGrid is not null && _targets.Length > 0)
        {
            float dpx = playerGx - _lastPathPlayerGx;
            float dpy = playerGy - _lastPathPlayerGy;
            bool movedFar = float.IsNaN(_lastPathPlayerGx) || (dpx * dpx + dpy * dpy >= PathRecomputeMoveCells * PathRecomputeMoveCells);
            bool timerDue = now - _lastPathLaunchMs >= PathRefreshIntervalMs;
            bool spaced = now - _lastPathLaunchMs >= PathMinIntervalMs;
            if ((movedFar || timerDue || _targetsChanged) && spaced && Interlocked.CompareExchange(ref _pathJobRunning, 1, 0) == 0)
            {
                _lastPathPlayerGx = playerGx;
                _lastPathPlayerGy = playerGy;
                _lastPathLaunchMs = now;
                _targetsChanged = false;
                LaunchPathfindingTask(_walkGrid, _targets, playerGx, playerGy, playerWz);
            }
        }

        // Measure pure per-frame render work (target < 1 ms).
        long t0 = Stopwatch.GetTimestamp();

        CameraState cam = Game.Camera.GetState();
        OverlayState ovState = ui.State;
        float screenW = ovState.DisplayWidth > 0 ? ovState.DisplayWidth : cam.ViewportWidth;
        float screenH = ovState.DisplayHeight > 0 ? ovState.DisplayHeight : cam.ViewportHeight;
        if (screenW <= 1f || screenH <= 1f) return;

        var proj = new MapHackDraw.FrameProjector(
            cam,
            screenW, screenH,
            playerGx, playerGy,
            playerWx, playerWy, playerWz,
            largeMapMode: _largeMapOpen,
            largeMapZoom: s.LargeMapZoom);

        if (!proj.Valid) return;

        ui.BeginScreenDraw(OverlayDrawLayer.Background);
        try
        {
            if (s.Reveal && _contours.Length > 0)
            {
                MapHackDraw.DrawReveal(ui, in proj, _contours);
            }

            if (s.MapIcons && _icons.Length > 0)
            {
                MapIcons.Draw(ui, in proj, _icons, s.IconSize / 100f, s.IconLabels);
            }

            if (s.TraceLines && s.TraceTargets != 0)
            {
                MapHackPath.TracePath[] paths = _tracePaths;
                if (paths.Length > 0)
                {
                    MapHackDraw.DrawTraceLines(ui, in proj, paths);
                }
                if (_targets.Length > 0)
                {
                    MapHackDraw.DrawTargets(ui, in proj, _targets);
                }
            }

            if (s.MobDisplay && _mobs.Length > 0)
            {
                MapHackDraw.DrawMobs(ui, in proj, _mobs, (byte)s.MobMinRarity.Index);
            }

            if (s.MobPacks && _packs.Length > 0)
            {
                MapHackDraw.DrawPacks(ui, in proj, _packs);
            }

            if (s.RedStarLoot && _loot.Length > 0)
            {
                MapHackDraw.DrawTargets(ui, in proj, _loot);
            }
        }
        finally
        {
            ui.EndScreenDraw();
        }

        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        _drawMsLast = ms;
        _drawMsAvg = _framesMeasured == 0 ? ms : (_drawMsAvg * 0.94 + ms * 0.06);
        if (ms > _drawMsPeak) _drawMsPeak = ms;
        _lastOverlayFps = ovState.Fps;
        _framesMeasured++;
    }

    private void TryBuildAreaTerrain(string areaId, float playerGx, float playerGy, float playerWz, long now)
    {
        TerrainGridSnapshot? snap = Game.Terrain.GetTerrainGrid(includeMinimapIcons: false, includeProjectileLayer: false);
        if (snap is null || snap.Info.Width < 4 || snap.Info.Height < 4 || snap.Layer0WalkabilityBytes.Length == 0)
        {
            _nextTerrainRetryMs = now + 500;
            return;
        }

        // Self-calibrate terrain height sign against live player Z once per area.
        if (!_heightSignCalibrated && Game.Terrain.TryGetHeight(playerGx, playerGy, out float rawH, isGridCoords: true))
        {
            if (MathF.Abs(rawH) > 1f && MathF.Abs(playerWz) > 1f)
            {
                float diffPos = MathF.Abs(rawH - playerWz);
                float diffNeg = MathF.Abs(-rawH - playerWz);
                _heightSign = diffNeg < diffPos ? -1f : 1f;
            }
            _heightSignCalibrated = true;
        }

        _areaTileHash = snap.Info.TileHash;
        MapHackPath.WalkGrid grid = MapHackPath.BuildWalkGrid(snap);
        MapHackPath.ContourSegment[] contours = MapHackPath.ExtractContours(grid, (gx, gy) => SampleHeight(gx, gy, playerWz));
        _walkGrid = grid;
        _contours = contours;
    }

    private float SampleHeight(float gx, float gy, float fallbackZ)
    {
        if (Game.Terrain.TryGetHeight(gx, gy, out float h, isGridCoords: true) && float.IsFinite(h))
        {
            return h * _heightSign;
        }
        return fallbackZ;
    }

    private bool DetectLargeMapOpen()
    {
        if (Settings.ForceLargeMap) return true;
        try
        {
            IUiControl? minimap = Game.Screens.GetPanelControl(GamePanel.Minimap);
            if (minimap is null) return false;

            IReadOnlyList<IUiControl> children = minimap.GetChildren();
            for (int i = 0; i < children.Count; i++)
            {
                IUiControl c = children[i];
                if (!c.Visible) continue;
                UiRect r = c.Rect;
                if (r.Width >= 900f && r.Height >= 500f) return true;
            }

            if (minimap.Visible && minimap.Rect.Width >= 900f && minimap.Rect.Height >= 500f)
            {
                return true;
            }
        }
        catch
        {
            // Ignore transient UI tree teardown during area switches.
        }
        return false;
    }

    private void RefreshMobsAndPacks(
        string areaId,
        float playerGx,
        float playerGy,
        float playerWz,
        byte minRarity,
        bool buildPacks,
        long now)
    {
        _mobScratch.Clear();
        _deployedIds.Clear();

        // Collect player's deployed minions/totems/traps/mines so they are never shown as enemies.
        IReadOnlyList<DeployedObjectInfo> deployed = Game.Player.GetDeployedObjects(0);
        for (int i = 0; i < deployed.Count; i++)
        {
            _deployedIds.Add(deployed[i].EntityId);
        }

        // Phase 1: live client entities around the player.
        IReadOnlyList<WorldEntitySnapshot> entities = Game.World.GetEntities(new WorldEntityQuery(
            RequiredKind: WorldEntityKind.Monster | WorldEntityKind.Alive,
            ExcludedKind: WorldEntityKind.Player | WorldEntityKind.Npc | WorldEntityKind.ClientOnly));

        for (int i = 0; i < entities.Count; i++)
        {
            WorldEntitySnapshot e = entities[i];
            if (e.Hp <= 0 || _deployedIds.Contains(e.EntityId)) continue;
            if (!IsHostileMonster(e)) continue;

            byte rarity = ToRarityByte(e.Rarity);
            if (rarity < minRarity) continue;

            float gx = e.GridX;
            float gy = e.GridY;
            float wx = e.Position.X;
            float wy = e.Position.Y;
            float wz = e.Position.Z;
            if (wx == 0f && wy == 0f)
            {
                wx = gx * MapHackPath.GridToWorld;
                wy = gy * MapHackPath.GridToWorld;
                wz = SampleHeight(gx, gy, playerWz);
            }

            bool isBoss = rarity >= 3 && IsBossMetadata(e.MetadataPath);
            _mobScratch[e.EntityId] = new MapHackDraw.MobPoint(e.EntityId, gx, gy, wx, wy, wz, rarity, isBoss, FromServer: false);
        }

        // Phase 2: merge whole-area server monster snapshot (fills monsters outside client wake radius).
        MapMobsSnapshot? serverSnap = null;
        long serverAt = 0;
        lock (_serverGate)
        {
            serverSnap = _serverSnapshot;
            serverAt = _serverSnapshotAtMs;
        }

        if (serverSnap is not null
            && now - serverAt <= ServerSnapshotStaleMs
            && string.Equals(serverSnap.AreaId, areaId, StringComparison.Ordinal)
            && serverSnap.Mobs is { Count: > 0 } serverMobs)
        {
            for (int i = 0; i < serverMobs.Count; i++)
            {
                MapMobWire sm = serverMobs[i];
                if (sm.Rarity < minRarity || _deployedIds.Contains(sm.Id)) continue;
                // Client snapshot already has exact live sub-cell 3D position for awake monsters.
                if (_mobScratch.ContainsKey(sm.Id)) continue;

                float gx = sm.X;
                float gy = sm.Y;
                float wx = gx * MapHackPath.GridToWorld;
                float wy = gy * MapHackPath.GridToWorld;
                float wz = SampleHeight(gx, gy, playerWz);
                bool isBoss = sm.Rarity >= 3 && IsBossMetadata(sm.VarietyId);
                _mobScratch[sm.Id] = new MapHackDraw.MobPoint(sm.Id, gx, gy, wx, wy, wz, sm.Rarity, isBoss, FromServer: true);
            }
        }

        if (_mobScratch.Count == 0)
        {
            _mobs = [];
            _packs = [];
            return;
        }

        // Sort once on the 100 ms refresh: higher rarity first, then closest to player.
        _mobSortScratch.Clear();
        foreach (MapHackDraw.MobPoint m in _mobScratch.Values)
        {
            float dx = m.Gx - playerGx;
            float dy = m.Gy - playerGy;
            _mobSortScratch.Add((m, dx * dx + dy * dy));
        }
        _mobSortScratch.Sort(static (a, b) =>
        {
            int cmp = b.Mob.Rarity.CompareTo(a.Mob.Rarity);
            return cmp != 0 ? cmp : a.DistSq.CompareTo(b.DistSq);
        });

        var sorted = new MapHackDraw.MobPoint[_mobSortScratch.Count];
        for (int i = 0; i < sorted.Length; i++) sorted[i] = _mobSortScratch[i].Mob;
        _mobs = sorted;

        _packs = buildPacks ? MapHackDraw.ClusterMobs(sorted, playerGx, playerGy) : [];
    }

    private bool IsHostileMonster(WorldEntitySnapshot e) => GameController.EntityListWrapper.IsHostile(e);

    private static bool IsBossMetadata(string? path)
    {
        if (string.IsNullOrEmpty(path)) return true; // Any unique hostile monster qualifies if no path excludes it.
        return !path.Contains("Exile", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Boss", StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshTargets(byte targetMask, float playerGx, float playerGy, float playerWz)
    {
        var found = new List<MapTarget>(24);

        // 1. Minimap icons (covers waypoints, checkpoints, exits, objectives, bosses across the area).
        IReadOnlyList<MinimapIconInfo> icons = Game.Terrain.GetMinimapIcons();
        for (int i = 0; i < icons.Count; i++)
        {
            MinimapIconInfo icon = icons[i];
            if (icon.IsHidden || string.IsNullOrEmpty(icon.IconId)) continue;
            if (!TryClassifyMinimapIcon(icon.IconId, out MapTargetKind kind, out string fallbackLabel)) continue;
            if ((targetMask & (1 << (int)kind)) == 0) continue;

            float gx = icon.GridX;
            float gy = icon.GridY;
            float wx = icon.WorldX != 0f ? icon.WorldX : gx * MapHackPath.GridToWorld;
            float wy = icon.WorldY != 0f ? icon.WorldY : gy * MapHackPath.GridToWorld;
            if (gx == 0f && gy == 0f && (wx != 0f || wy != 0f))
            {
                gx = wx / MapHackPath.GridToWorld;
                gy = wy / MapHackPath.GridToWorld;
            }
            float wz = SampleHeight(gx, gy, playerWz);
            string label = ResolveDisplayName(icon.EntityId, fallbackLabel);
            AddTargetDeduped(found, new MapTarget(kind, label, gx, gy, wx, wy, wz));
        }

        // 2. Area transitions (exits/doors that may not carry a separate MinimapIcon).
        if ((targetMask & (1 << (int)MapTargetKind.Exit)) != 0)
        {
            IReadOnlyList<WorldEntitySnapshot> transitions = Game.World.GetEntities(new WorldEntityQuery(
                RequiredKind: WorldEntityKind.AreaTransition,
                ExcludedKind: WorldEntityKind.ClientOnly));
            for (int i = 0; i < transitions.Count; i++)
            {
                WorldEntitySnapshot tr = transitions[i];
                if (tr.MetadataPath.Contains("TownPortal", StringComparison.OrdinalIgnoreCase)) continue;
                float gx = tr.GridX;
                float gy = tr.GridY;
                float wx = tr.Position.X != 0f ? tr.Position.X : gx * MapHackPath.GridToWorld;
                float wy = tr.Position.Y != 0f ? tr.Position.Y : gy * MapHackPath.GridToWorld;
                float wz = tr.Position.Z != 0f ? tr.Position.Z : SampleHeight(gx, gy, playerWz);
                string label = ResolveDisplayName(tr.EntityId, "Exit");
                AddTargetDeduped(found, new MapTarget(MapTargetKind.Exit, label, gx, gy, wx, wy, wz));
            }
        }

        // 3. Unique/Boss hostile monsters (both Phase 1 client entities and Phase 2 map-wide snapshot).
        if ((targetMask & (1 << (int)MapTargetKind.Boss)) != 0)
        {
            MapHackDraw.MobPoint[] mobs = _mobs;
            for (int i = 0; i < mobs.Length; i++)
            {
                ref readonly MapHackDraw.MobPoint m = ref mobs[i];
                if (m.Rarity < 3) break; // _mobs is sorted by rarity descending!
                string label = ResolveDisplayName(m.EntityId, "Boss");
                AddTargetDeduped(found, new MapTarget(MapTargetKind.Boss, label, m.Gx, m.Gy, m.Wx, m.Wy, m.Wz));
            }
        }

        if (found.Count == 0)
        {
            _targets = [];
            _tracePaths = [];
            return;
        }

        // Prioritize key navigation targets (Waypoint, Boss, Exit, Checkpoint, then nearest Objectives).
        found.Sort((a, b) =>
        {
            int pa = TargetPriority(a.Kind);
            int pb = TargetPriority(b.Kind);
            if (pa != pb) return pa.CompareTo(pb);
            float da = (a.Gx - playerGx) * (a.Gx - playerGx) + (a.Gy - playerGy) * (a.Gy - playerGy);
            float db = (b.Gx - playerGx) * (b.Gx - playerGx) + (b.Gy - playerGy) * (b.Gy - playerGy);
            return da.CompareTo(db);
        });

        int take = Math.Min(found.Count, Settings.MaxTraceTargets);
        var trimmed = new MapTarget[take];
        for (int i = 0; i < take; i++) trimmed[i] = found[i];
        if (!SameTargets(_targets, trimmed)) _targetsChanged = true;
        _targets = trimmed;
    }

    private void RefreshIcons(bool includeHidden, uint mask, float playerWz)
    {
        var found = new List<MapIcon>(64);
        IReadOnlyList<MinimapIconInfo> icons = Game.Terrain.GetMinimapIcons();
        for (int i = 0; i < icons.Count; i++)
        {
            MinimapIconInfo icon = icons[i];
            if (string.IsNullOrEmpty(icon.IconId) || (icon.IsHidden && !includeHidden)) continue;
            if (!MapIcons.TryClassify(icon.IconId, out MapIconKind kind, out string label)) continue;
            if ((mask & (1u << (int)kind)) == 0) continue;
            float gx = icon.GridX, gy = icon.GridY;
            float wx = icon.WorldX != 0f ? icon.WorldX : gx * MapHackPath.GridToWorld;
            float wy = icon.WorldY != 0f ? icon.WorldY : gy * MapHackPath.GridToWorld;
            if (gx == 0f && gy == 0f && (wx != 0f || wy != 0f))
            {
                gx = wx / MapHackPath.GridToWorld;
                gy = wy / MapHackPath.GridToWorld;
            }
            MapIcons.AddDeduped(found, new MapIcon(kind, label, gx, gy, wx, wy, SampleHeight(gx, gy, playerWz)));
        }

        if ((mask & (1u << (int)MapIconKind.Strongbox)) == 0)
        {
            _icons = [.. found];
            return;
        }

        // Strongboxes among the chests the client knows (named: "Arcanist's Strongbox"); opened ones drop out.
        IReadOnlyList<WorldEntitySnapshot> chests = Game.World.GetEntities(new WorldEntityQuery(
            RequiredKind: WorldEntityKind.Chest, ExcludedKind: WorldEntityKind.ClientOnly));
        for (int i = 0; i < chests.Count; i++)
        {
            WorldEntitySnapshot c = chests[i];
            if (!_strongboxCache.TryGetValue(c.EntityId, out string? name))
            {
                WorldEntityExtraInfo? extra = Game.World.GetEntityExtra(c.EntityId);
                name = extra is { IsStrongbox: true, IsDestroyed: false }
                    ? (string.IsNullOrWhiteSpace(extra.DisplayName) ? "Strongbox" : extra.DisplayName.Trim())
                    : null;
                // Only "not a strongbox" is final; an unopened one is asked again so it drops out once opened.
                if (name is null) _strongboxCache[c.EntityId] = null;
            }
            if (name is null) continue;
            float wx = c.Position.X != 0f ? c.Position.X : c.GridX * MapHackPath.GridToWorld;
            float wy = c.Position.Y != 0f ? c.Position.Y : c.GridY * MapHackPath.GridToWorld;
            MapIcons.AddDeduped(found, new MapIcon(MapIconKind.Strongbox, name, c.GridX, c.GridY, wx, wy,
                c.Position.Z != 0f ? c.Position.Z : SampleHeight(c.GridX, c.GridY, playerWz)));
        }
        if (_strongboxCache.Count > 4096) _strongboxCache.Clear();
        _icons = [.. found];
    }

    // Same kinds at (nearly) the same cells: a moving boss within 3 cells does not restart the path search.
    private static bool SameTargets(MapTarget[] a, MapTarget[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Kind != b[i].Kind || MathF.Abs(a[i].Gx - b[i].Gx) > 3f || MathF.Abs(a[i].Gy - b[i].Gy) > 3f) return false;
        }
        return true;
    }

    private void RefreshRedStarLoot(float playerGx, float playerGy, float playerWz, long now)
    {
        if (_filterReloaded)
        {
            _filterReloaded = false;
            _redStarCache.Clear();
        }

        IItemFilterService filter = Game.ItemFilter;
        IReadOnlyList<WorldEntitySnapshot> items = filter.GetVisibleGroundItems();
        if (items.Count == 0)
        {
            _loot = [];
            return;
        }

        if (_redStarCodes is null)
        {
            if (now < _redStarRetryAtMs) return;
            _redStarCodes = CalibrateRedStar(filter, items[0].EntityId);
            if (_redStarCodes is null)
            {
                _redStarRetryAtMs = now + 5000;
                return;
            }
        }

        var found = new List<MapTarget>();
        for (int i = 0; i < items.Count; i++)
        {
            WorldEntitySnapshot it = items[i];
            if (!_redStarCache.TryGetValue(it.EntityId, out bool star))
            {
                ItemFilterResult r = filter.GetWorldItemResult(it.EntityId);
                if (!r.Evaluated) continue; // label style not ready yet: ask again next refresh
                star = r.MinimapIconShape >= 0 && Array.IndexOf(_redStarCodes, r.MinimapIconShape) >= 0;
                _redStarCache[it.EntityId] = star;
            }
            if (!star) continue;

            float gx = it.GridX;
            float gy = it.GridY;
            float wx = it.Position.X != 0f ? it.Position.X : gx * MapHackPath.GridToWorld;
            float wy = it.Position.Y != 0f ? it.Position.Y : gy * MapHackPath.GridToWorld;
            float wz = it.Position.Z != 0f ? it.Position.Z : SampleHeight(gx, gy, playerWz);
            HoveredItemInfo? info = it.WorldItem;
            string label = string.IsNullOrEmpty(info?.BaseName) ? "Item"
                : info.StackSize > 1 ? $"{info.StackSize}x {info.BaseName}" : info.BaseName;
            found.Add(new MapTarget(MapTargetKind.Loot, label, gx, gy, wx, wy, wz));
        }

        found.Sort((a, b) =>
        {
            float da = (a.Gx - playerGx) * (a.Gx - playerGx) + (a.Gy - playerGy) * (a.Gy - playerGy);
            float db = (b.Gx - playerGx) * (b.Gx - playerGx) + (b.Gy - playerGy) * (b.Gy - playerGy);
            return da.CompareTo(db);
        });
        if (found.Count > MaxLootStars) found.RemoveRange(MaxLootStars, found.Count - MaxLootStars);
        _loot = [.. found];
    }

    // The filter stores MinimapIcon as one game-internal code; let the game's own parser say which codes mean Red Star.
    private static int[]? CalibrateRedStar(IItemFilterService filter, uint entityId)
    {
        var codes = new int[3];
        for (int size = 0; size < codes.Length; size++)
        {
            ItemFilterResult r = filter.ParseAndEvaluate($"Show\n    MinimapIcon {size} Red Star\n", entityId, out _);
            if (!r.Evaluated || r.MinimapIconShape < 0) return null;
            codes[size] = r.MinimapIconShape;
        }
        return codes;
    }

    private static int TargetPriority(MapTargetKind kind) => kind switch
    {
        MapTargetKind.Boss => 0,
        MapTargetKind.Exit => 1,
        MapTargetKind.Waypoint => 2,
        MapTargetKind.Checkpoint => 3,
        _ => 4,
    };

    private static void AddTargetDeduped(List<MapTarget> list, MapTarget candidate)
    {
        const float dedupeDistSq = 10f * 10f;
        for (int i = 0; i < list.Count; i++)
        {
            MapTarget existing = list[i];
            if (existing.Kind != candidate.Kind) continue;
            float dx = existing.Gx - candidate.Gx;
            float dy = existing.Gy - candidate.Gy;
            if (dx * dx + dy * dy <= dedupeDistSq)
            {
                // Keep the more descriptive label if one was generic.
                if (existing.Label is "Exit" or "Boss" or "Objective" && candidate.Label.Length > existing.Label.Length)
                {
                    list[i] = candidate;
                }
                return;
            }
        }
        list.Add(candidate);
    }

    private string ResolveDisplayName(uint entityId, string fallback)
    {
        if (entityId == 0) return fallback;
        if (_displayNameCache.TryGetValue(entityId, out string? cached))
        {
            return string.IsNullOrEmpty(cached) ? fallback : cached;
        }

        string resolved = string.Empty;
        try
        {
            WorldEntityExtraInfo? extra = Game.World.GetEntityExtra(entityId);
            if (!string.IsNullOrWhiteSpace(extra?.DisplayName))
            {
                resolved = extra.DisplayName.Trim();
            }
        }
        catch { }

        if (_displayNameCache.Count > 512) _displayNameCache.Clear();
        _displayNameCache[entityId] = resolved;
        return resolved.Length > 0 ? resolved : fallback;
    }

    private static bool TryClassifyMinimapIcon(string iconId, out MapTargetKind kind, out string label)
    {
        // Waypoints & Checkpoints (yellow).
        if (iconId.Contains("Waypoint", StringComparison.OrdinalIgnoreCase))
        {
            kind = MapTargetKind.Waypoint;
            label = "Waypoint";
            return true;
        }
        if (iconId.Contains("Checkpoint", StringComparison.OrdinalIgnoreCase))
        {
            kind = MapTargetKind.Checkpoint;
            label = "Checkpoint";
            return true;
        }

        // Bosses (purple).
        if (iconId.Contains("Boss", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("IncursionArchitect", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("FaridunComander", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Commander", StringComparison.OrdinalIgnoreCase))
        {
            kind = MapTargetKind.Boss;
            label = "Boss";
            return true;
        }

        // Area Exits / Doors / Entrances (purple).
        if (iconId.Equals("EntrancePortal", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("LabyrinthDoor", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("IncursionDoorOpen", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("HeistEscapeRoute", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("ExpeditionCavernEntrance", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("AncestralArenaEntrance", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("HarvestPortal", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("AreaTransition", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Stairs", StringComparison.OrdinalIgnoreCase))
        {
            kind = MapTargetKind.Exit;
            label = FormatIconLabel(iconId, "Exit");
            return true;
        }

        // Skip noisy player/NPC/stash/town-portal/item icons.
        if (iconId.Contains("Player", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Party", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("NPC", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Vendor", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Stash", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("TownPortal", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("Portal", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Crafting", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("MapDevice", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Minion", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Monster", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Pet", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Item", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Currency", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Divination", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Hideout", StringComparison.OrdinalIgnoreCase))
        {
            kind = default;
            label = string.Empty;
            return false;
        }

        // Map & League Objectives (purple).
        if (iconId.Contains("Shrine", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Breach", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Abyss", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Ritual", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Essence", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Strongbox", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Harvest", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Expedition", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Legion", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Blight", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Ultimatum", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Labyrinth", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Incursion", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Heist", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Betrayal", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Delirium", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Valdo", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Quest", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("OreType", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Smuggler", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Sumggler", StringComparison.OrdinalIgnoreCase) // GGG typo in MinimapIcons.datc64
            || iconId.Contains("Altar", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Switch", StringComparison.OrdinalIgnoreCase)
            || iconId.Contains("Lever", StringComparison.OrdinalIgnoreCase))
        {
            kind = MapTargetKind.Objective;
            label = FormatIconLabel(iconId, "Objective");
            return true;
        }

        kind = default;
        label = string.Empty;
        return false;
    }

    private static string FormatIconLabel(string iconId, string fallback)
    {
        if (iconId.Contains("Shrine", StringComparison.OrdinalIgnoreCase)) return "Shrine";
        if (iconId.Contains("Breach", StringComparison.OrdinalIgnoreCase)) return "Breach";
        if (iconId.Contains("Abyss", StringComparison.OrdinalIgnoreCase)) return "Abyss";
        if (iconId.Contains("Ritual", StringComparison.OrdinalIgnoreCase)) return "Ritual";
        if (iconId.Contains("Essence", StringComparison.OrdinalIgnoreCase)) return "Essence";
        if (iconId.Contains("Strongbox", StringComparison.OrdinalIgnoreCase)) return "Strongbox";
        if (iconId.Contains("Harvest", StringComparison.OrdinalIgnoreCase)) return "Harvest";
        if (iconId.Contains("Expedition", StringComparison.OrdinalIgnoreCase)) return "Expedition";
        if (iconId.Contains("Legion", StringComparison.OrdinalIgnoreCase)) return "Legion";
        if (iconId.Contains("Blight", StringComparison.OrdinalIgnoreCase)) return "Blight";
        if (iconId.Contains("Ultimatum", StringComparison.OrdinalIgnoreCase)) return "Ultimatum";
        if (iconId.Contains("Heist", StringComparison.OrdinalIgnoreCase) || iconId.Contains("Sumggler", StringComparison.OrdinalIgnoreCase)) return "Heist";
        if (iconId.Contains("Betrayal", StringComparison.OrdinalIgnoreCase)) return "Betrayal";
        if (iconId.Contains("Delirium", StringComparison.OrdinalIgnoreCase)) return "Delirium";
        if (iconId.Contains("Labyrinth", StringComparison.OrdinalIgnoreCase)) return "Lab";
        if (iconId.Contains("Quest", StringComparison.OrdinalIgnoreCase)) return "Quest";
        if (iconId.Contains("OreType", StringComparison.OrdinalIgnoreCase)) return "Ore";
        return fallback;
    }

    private void LaunchPathfindingTask(
        MapHackPath.WalkGrid grid,
        MapTarget[] targetsSnapshot,
        float playerGx,
        float playerGy,
        float playerWz)
    {
        CancellationToken ct = _cts.Token;
        string expectedArea = grid.AreaId;

        _ = Task.Run(() =>
        {
            try
            {
                if (ct.IsCancellationRequested) return;
                long pathStart = Stopwatch.GetTimestamp();

                var results = new MapHackPath.TracePath[targetsSnapshot.Length];
                for (int i = 0; i < targetsSnapshot.Length; i++)
                {
                    if (ct.IsCancellationRequested) return;
                    ref readonly MapTarget t = ref targetsSnapshot[i];
                    // Linear Z interpolation along the route keeps background worker 100% off native game threads.
                    float startGx = playerGx, startGy = playerGy, startZ = playerWz;
                    float goalGx = t.Gx, goalGy = t.Gy, goalZ = t.Wz;
                    float totalDist = MathF.Max(1f, MathF.Sqrt((goalGx - startGx) * (goalGx - startGx) + (goalGy - startGy) * (goalGy - startGy)));

                    results[i] = _astar.ComputePath(
                        grid,
                        t.Kind,
                        t.Label,
                        startGx, startGy, startZ,
                        goalGx, goalGy, goalZ,
                        (x, y) =>
                        {
                            float d = MathF.Sqrt((x - startGx) * (x - startGx) + (y - startGy) * (y - startGy));
                            float frac = Math.Clamp(d / totalDist, 0f, 1f);
                            return startZ + (goalZ - startZ) * frac;
                        });
                }

                if (!ct.IsCancellationRequested && string.Equals(_areaId, expectedArea, StringComparison.Ordinal))
                {
                    _tracePaths = results;
                }
                _pathMsLast = Stopwatch.GetElapsedTime(pathStart).TotalMilliseconds;
            }
            catch
            {
                // Background pathfinder must never fault the process.
            }
            finally
            {
                Volatile.Write(ref _pathJobRunning, 0);
            }
        }, ct);
    }

    public override void DrawSettings()
    {
        base.DrawSettings();
        IOverlayDraw ui = Graphics.LowLevel;
        ui.SeparatorText("Diagnostics");

        bool hasServerSnap;
        int serverMobCount = 0;
        lock (_serverGate)
        {
            hasServerSnap = _serverSnapshot is not null && Environment.TickCount64 - _serverSnapshotAtMs <= ServerSnapshotStaleMs;
            serverMobCount = _serverSnapshot?.Mobs.Count ?? 0;
        }

        string modeStr = _largeMapOpen ? "Large Map" : "World View";
        string p2Str = hasServerSnap ? $"active ({serverMobCount} mobs)" : (_serverSubscribed ? "waiting" : "off");
        ui.TextDisabled($"Area: {(_areaId.Length > 0 ? _areaId : "-")} | Mode: {modeStr} | Phase 2: {p2Str}");
        ui.TextDisabled(FormattableString.Invariant(
            $"Render: {_drawMsLast:0.00} ms (avg {_drawMsAvg:0.00} ms, peak {_drawMsPeak:0.00} ms) | FPS: {_lastOverlayFps:0.0} | Paths: {_pathMsLast:0.0} ms (background)"));
        ui.TextDisabled($"Contours: {_contours.Length} | Targets: {_targets.Length} | Mobs: {_mobs.Length} | Packs: {_packs.Length}");
        string starCodes = _redStarCodes is null ? "not calibrated" : string.Join("/", _redStarCodes);
        ui.TextDisabled($"Red Star loot: {_loot.Length} | filter codes: {starCodes}");
    }

    private string HandleStatusAction(string? _)
    {
        bool p2Active;
        int p2Count;
        lock (_serverGate)
        {
            p2Active = _serverSnapshot is not null && Environment.TickCount64 - _serverSnapshotAtMs <= ServerSnapshotStaleMs;
            p2Count = _serverSnapshot?.Mobs.Count ?? 0;
        }

        using var ms = new MemoryStream(256);
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteBoolean("enabled", Settings.Enable);
            w.WriteString("areaId", _areaId);
            w.WriteNumber("tileHash", _areaTileHash);
            w.WriteString("mode", _largeMapOpen ? "large_map" : "world");
            w.WriteString("hotkey", Settings.Hotkey.Name);
            w.WriteNumber("contours", _contours.Length);
            w.WriteNumber("targets", _targets.Length);
            w.WriteNumber("paths", _tracePaths.Length);
            w.WriteNumber("mobs", _mobs.Length);
            w.WriteNumber("packs", _packs.Length);
            w.WriteNumber("redStarLoot", _loot.Length);
            w.WriteNumber("icons", _icons.Length);
            w.WriteBoolean("phase2Active", p2Active);
            w.WriteNumber("phase2Mobs", p2Count);
            w.WriteNumber("drawMsLast", Math.Round(_drawMsLast, 3));
            w.WriteNumber("drawMsAvg", Math.Round(_drawMsAvg, 3));
            w.WriteNumber("drawMsPeak", Math.Round(_drawMsPeak, 3));
            w.WriteNumber("fps", Math.Round(_lastOverlayFps, 1));
            w.WriteNumber("pathMsLast", Math.Round(_pathMsLast, 2));
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static byte ToRarityByte(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Magic => 1,
        ItemRarity.Rare => 2,
        ItemRarity.Unique => 3,
        _ => 0,
    };
}
