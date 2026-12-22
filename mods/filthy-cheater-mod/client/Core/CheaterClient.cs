using System.Numerics;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>The one <see cref="IClientMod"/> LECE loads from this assembly: runs the plugins and the menu.</summary>
public sealed class CheaterClient : IClientMod
{
    const long HousekeepingMs = 1000;
    readonly CoreSettings _settings = new();
    IClientContext _context = null!;
    SettingsContainer _container = null!;
    GameController _game = null!;
    PluginManager _plugins = null!;
    MenuWindow _menu = null!;
    PerformanceWindow _performance = null!;
    ThemeEditor _themes = null!;
    Fonts _fonts = null!;
    readonly DebugInformation _entities = new("实体", "读取实体列表。"), _coroutines = new("协程", "每个协程的步骤。"),
        _ticks = new("插件 Tick", "依次执行各插件的 Tick。");
    double _frameMs;
    IDisposable? _first, _last;
    long _nextEntities, _nextHousekeeping, _nextConsumerCheck;
    bool _entityConsumersWanted;
    (string, uint) _lastArea;
    bool _coreDirty, _capturing, _areaChanged = true;

    public void Load(IClientContext context)
    {
        _context = context;
        DebugWindow.Logger = context.Logger;
        _container = new SettingsContainer(Path.Combine(context.ModDataDirectory, "config"));
        ReadProfiles();
        _themes = new ThemeEditor(_container.ConfigDirectory, _settings);
        _fonts = new Fonts(context.Game.Overlay, Path.Combine(context.ModDataDirectory, "fonts"), _settings, _themes);
        _fonts.ReadList();
        _container.Load(_settings);
        _container.Profile = _settings.Profiles;
        _game = new GameController(context, _container, _settings);
        _plugins = new PluginManager(_game, new GraphicsStyle(_themes, _fonts, Path.Combine(context.ModDataDirectory, "textures")));
        _menu = new MenuWindow(_settings, _plugins, _themes);
        _performance = new PerformanceWindow(_settings, _game);
        _game.Refresh();
        _plugins.LoadAll();
        if (_container.IsNew) ImportOldSettings(context.Settings);

        foreach (Node node in SettingsParser.Nodes(_settings)) node.OnValueChanged += () => _coreDirty = true;
        _settings.MainMenuKeyToggle.OnPressed += () => _settings.Enable.Value = !_settings.Enable;
        _settings.Profiles.OnValueChanged += SwitchProfile;
        _settings.CompileSource.OnPressed += _plugins.CompileSources;
        _settings.RefreshArea.OnPressed += () => _areaChanged = true;
        _game.EntityListWrapper.EntityAdded += e => ForRunning("EntityAdded", p => p.EntityAdded(e));
        _game.EntityListWrapper.EntityRemoved += e => ForRunning("EntityRemoved", p => p.EntityRemoved(e));

        IOverlayService overlay = context.Game.Overlay;
        context.Game.Lifecycle.Frame += OnFrame;
        context.Game.Lifecycle.AreaEntered += OnAreaEntered;
        overlay.PassthroughHotkeyPressed += OnHotkey;
        overlay.HotkeyCaptured += OnCaptured;
        overlay.ShortcutPressed += OnShortcut;
        overlay.VisibilityChanged += OnOverlayVisible;
        // Plugins draw between the two (PluginWrapper: 100 + Order).
        _first = overlay.RegisterRenderer("filthy-cheater.first", DrawFirst, priority: int.MinValue, drawWhenHidden: true);
        _last = overlay.RegisterRenderer("filthy-cheater.menu", DrawLast, priority: int.MaxValue, drawWhenHidden: true);

        _plugins.CompileSources();
    }

    public void Unload()
    {
        IOverlayService overlay = _context.Game.Overlay;
        _context.Game.Lifecycle.Frame -= OnFrame;
        _context.Game.Lifecycle.AreaEntered -= OnAreaEntered;
        overlay.PassthroughHotkeyPressed -= OnHotkey;
        overlay.HotkeyCaptured -= OnCaptured;
        overlay.ShortcutPressed -= OnShortcut;
        overlay.VisibilityChanged -= OnOverlayVisible;
        _first?.Dispose();
        _last?.Dispose();
        HotkeyNode.Capturing = null;
        _plugins.UnloadAll();
        _game.Dispose();
        _fonts.Dispose();
        SaveCore();
        DebugWindow.Logger = null;
        DebugInformation.All.Clear();
    }

    // Insert opens and closes the menu together with LECE's overlay; the menu key works on its own.
    void OnOverlayVisible(bool visible) => _settings.Enable.Value = visible;

    void OnAreaEntered(AreaEventArgs _) => _areaChanged = true;

    void OnFrame(float seconds)
    {
        _game.DeltaTime = seconds;
        _game.Refresh();
        long now = Environment.TickCount64;
        if (now >= _nextHousekeeping)
        {
            _nextHousekeeping = now + HousekeepingMs;
            Housekeeping();
        }
        if (!_game.InGame) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();

        // The event alone is not enough: the same area again is a new one, and the event may come before Area is.
        if (_game.Area is { } area && (_areaChanged || _lastArea != (area.AreaId, area.AreaSeed)))
        {
            _areaChanged = false;
            _lastArea = (area.AreaId, area.AreaSeed);
            _nextEntities = 0;
            _game.EntityListWrapper.Clear();
            _game.Server.AreaChange();
            _game.AreaColorName = null;
            if (_settings.DebugLog) DebugWindow.LogMsg($"区域 {area.AreaName}（{area.AreaId}），等级 {area.AreaLevel}");
            foreach (PluginWrapper plugin in _plugins.Plugins) plugin.Call("AreaChange", () => plugin.Plugin.AreaChange(area));
        }
        if (now >= _nextEntities)
        {
            // The shared snapshot is expensive (a full native read + dictionary copy). Update it only for an
            // enabled plugin that actually consumes it; e.g. MapHack has its own adaptive World queries and must
            // not keep the 60 Hz all-entity read alive by itself.
            // Scanning every plugin is cheap but not free; IconsBuilder's answer also depends on MinimapIcons, so a
            // short cache is simpler than wiring setting-change notifications. 250 ms changes are invisible to users.
            if (now >= _nextConsumerCheck)
            {
                _nextConsumerCheck = now + 250;
                bool wanted = false;
                foreach (PluginWrapper plugin in _plugins.Plugins)
                {
                    if (plugin.IsEnable && plugin.Error is null && plugin.Plugin.WantsEntitySnapshots)
                    {
                        wanted = true;
                        break;
                    }
                }
                _entityConsumersWanted = wanted;
            }
            if (_entityConsumersWanted)
            {
                _nextEntities = now + 1000 / _settings.EntitiesUpdate;
                _entities.TickAction(_game.EntityListWrapper.Update);
            }
        }
        _coroutines.TickAction(_game.MainRunner.Update);
        _ticks.TickAction(() => { foreach (PluginWrapper plugin in _plugins.Plugins) plugin.Tick(); });
        _frameMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    void Housekeeping()
    {
        foreach (PluginWrapper plugin in _plugins.Plugins) plugin.Save();
        if (_coreDirty) SaveCore();
        if (_game.InGame) _game.Server.Update();
        try
        {
            if (_settings.HotReload) _plugins.CheckExternal();
            if (_settings.Enable)
            {
                ReadProfiles();
                _themes.ReadList();
                _fonts.ReadList();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { DebugWindow.LogError($"插件文件夹：{e.Message}", 1f); }
    }

    void ForRunning(string what, Action<IPlugin> call)
    {
        foreach (PluginWrapper plugin in _plugins.Plugins)
        {
            if (plugin.IsEnable && plugin.Error is null) plugin.Call(what, () => call(plugin.Plugin));
        }
    }

    void DrawFirst(IOverlayDraw ui)
    {
        _game.Refresh(); // this frame's player position: what is drawn must not lag behind
        PlacePanels(ui.State.DisplayWidth);
        ui.SetPassthroughHotkeys([_settings.MainMenuKeyToggle, .. _plugins.Plugins.SelectMany(p => p.Hotkeys).Select(h => h.Value)]);
    }

    void DrawLast(IOverlayDraw ui)
    {
        bool capturing = HotkeyNode.Capturing is not null;
        if (capturing || _capturing) ui.SetHotkeyCapture(capturing);
        _capturing = capturing;
        // What the plugins drew, and what the game thread did: this frame's whole work.
        _performance.AllPlugins.Add(_game.PluginMilliseconds);
        _performance.Program.Add(_frameMs + _game.PluginMilliseconds - _ticks.Tick);
        _game.PluginMilliseconds = 0;
        _fonts.Push(ui, panel: false);
        DebugWindow.Draw(ui);
        ui.PopFont();
        if (_settings.Enable || _settings.ShowDebugWindow)
        {
            _fonts.Push(ui, panel: true);
            _themes.Push(ui);
            _menu.Draw(ui);
            _performance.Draw(ui);
            _themes.Pop(ui);
            ui.PopFont();
        }
        if (!_settings.Enable) HotkeyNode.Capturing = null;
    }

    /// <summary>The plugins' panels start left of the small minimap and below it.</summary>
    void PlacePanels(float width)
    {
        // Without a small minimap (hidden, or the large map open): where it usually is.
        Vector2 min = new(width * 0.86f, 10f), max = new(width - 8f, width * 0.14f);
        if (_game.Game.Screens.GetPanelControl(GamePanel.Minimap) is { } map && _game.TryGetScreenRect(map.Rect, out Vector2 mapMin, out Vector2 mapMax)
            && mapMin.X > width * 0.5f && mapMax.X - mapMin.X < width * 0.3f) (min, max) = (mapMin, mapMax);
        _game.LeftPanel.StartDrawPoint = new Vector2(min.X - 10f, min.Y + 5f);
        _game.UnderPanel.StartDrawPoint = new Vector2(max.X, max.Y + 8f);
    }

    void OnHotkey(ushort vk)
    {
        if (HotkeyNode.Capturing is not null) return;
        if (_settings.MainMenuKeyToggle == vk) _settings.MainMenuKeyToggle.Press();
        foreach (PluginWrapper plugin in _plugins.Plugins)
        {
            foreach (HotkeyNode key in plugin.Hotkeys.Where(h => h.Value == vk)) plugin.Call("Hotkey", key.Press);
        }
    }

    void OnCaptured(ushort vk)
    {
        const ushort Escape = 0x1B;
        if (HotkeyNode.Capturing is not { } node) return;
        HotkeyNode.Capturing = null;
        if (vk != Escape) node.Value = vk;
    }

    void OnShortcut(OverlayShortcut shortcut)
    {
        if (shortcut == OverlayShortcut.Escape) HotkeyNode.Capturing = null;
    }

    /// <summary>First start after 0.2.0: takes the player's settings over from LECE's list, keeps a copy of that file and
    /// empties the list, so that LECE's own menu does not show switches without effect.</summary>
    void ImportOldSettings(IModSettingsService old)
    {
        IReadOnlyDictionary<string, object?> values = old.GetRawValues();
        if (values.Count == 0) return;
        SettingsContainer.Import("core", _settings, values);
        SaveCore();
        foreach (PluginWrapper plugin in _plugins.Plugins.Where(p => p.Plugin.GetType().Assembly == typeof(CheaterClient).Assembly))
        {
            // Two of 0.2.0's plugins live on in these.
            string before = plugin.InternalName switch { "EliteBar" => "eliteList", "KillCounter" => "runInfo", var same => same };
            SettingsContainer.Import(before, plugin.Plugin._Settings, values);
            plugin.Save(force: true);
        }
        if (!File.Exists(old.UserSettingsPath)) return;
        File.Copy(old.UserSettingsPath, Path.Combine(_container.ConfigDirectory, "settings-0.2.0.json"), true);
        old.Reset();
    }

    void ReadProfiles()
    {
        _settings.Profiles.Values.Clear();
        _settings.Profiles.Values.AddRange(_container.Profiles());
    }

    void SwitchProfile()
    {
        foreach (PluginWrapper plugin in _plugins.Plugins) plugin.Save();
        _container.Profile = _settings.Profiles;
        foreach (PluginWrapper plugin in _plugins.Plugins) plugin.ReloadSettings();
    }

    void SaveCore()
    {
        _coreDirty = false;
        try { _container.Save(_settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { DebugWindow.LogError($"核心设置未保存：{e.Message}"); }
    }
}
