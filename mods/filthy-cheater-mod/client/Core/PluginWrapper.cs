using System.Diagnostics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Runs one plugin: one that keeps throwing is stopped, the others go on.</summary>
public sealed class PluginWrapper
{
    const int MaxErrors = 10;
    const long ErrorWindowMs = 5000;
    readonly GameController _game;
    readonly Graphics _graphics;
    readonly byte[] _defaults;
    readonly Node[] _nodes;
    IDisposable? _renderer;
    bool _initialised, _dirty, _menuBroken;
    int _errors;
    long _lastError;

    internal PluginWrapper(IPlugin plugin, string internalName, GameController game, PluginManager manager)
    {
        Plugin = plugin;
        InternalName = internalName;
        _game = game;
        _graphics = new Graphics(game.Game.Overlay, manager.Style);
        _defaults = System.Text.Encoding.UTF8.GetBytes(SettingsContainer.ToJson(plugin._Settings).ToJsonString());
        plugin.SetApi(game, _graphics, manager);
        _nodes = [.. SettingsParser.Nodes(plugin._Settings)];
        Hotkeys = [.. _nodes.OfType<HotkeyNode>()];
        TickDebugInformation = new($"{plugin.Name} [P]", "Tick");
        RenderDebugInformation = new($"{plugin.Name} [R]", "Render");
    }

    public IPlugin Plugin { get; }
    public string Name => Plugin.Name;

    /// <summary>The settings file's name.</summary>
    public string InternalName { get; }

    public bool IsEnable => Plugin._Settings.Enable;

    /// <summary>Why the plugin was stopped; null while it runs.</summary>
    public string? Error { get; private set; }

    public DebugInformation TickDebugInformation { get; }
    public DebugInformation RenderDebugInformation { get; }

    internal HotkeyNode[] Hotkeys { get; }

    bool Running => IsEnable && Error is null && _game.InGame && _initialised;

    internal void Load()
    {
        _game.Settings.Load(InternalName, Plugin._Settings);
        foreach (Node node in _nodes) node.OnValueChanged += SettingChanged;
        Call("OnLoad", Plugin.OnLoad);
        _renderer = _game.Game.Overlay.RegisterRenderer("filthy-cheater." + InternalName, Render, 100 + Plugin.Order, drawWhenHidden: true);
    }

    internal void Unload()
    {
        _renderer?.Dispose();
        foreach (Node node in _nodes) node.OnValueChanged -= SettingChanged;
        Call("OnUnload", Plugin.OnUnload);
        Save();
        _game.MainRunner.StopAll(Plugin);
        TickDebugInformation.Remove();
        RenderDebugInformation.Remove();
        _graphics.DisposeImages();
    }

    /// <summary>The menu's checkbox; turning a stopped plugin on tries it again.</summary>
    public void TurnOnOffPlugin(bool enable)
    {
        _errors = 0;
        _menuBroken = false;
        Error = null;
        Plugin._Settings.Enable.Value = enable;
    }

    /// <summary>Defaults, then the current profile's file over them.</summary>
    internal void ReloadSettings()
    {
        using (var defaults = System.Text.Json.JsonDocument.Parse(_defaults)) SettingsContainer.FromJson(Plugin._Settings, defaults.RootElement);
        _game.Settings.Load(InternalName, Plugin._Settings);
        _dirty = false;
    }

    internal void Save(bool force = false)
    {
        if (!_dirty && !force) return;
        _dirty = false;
        try { _game.Settings.Save(InternalName, Plugin._Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { DebugWindow.LogError($"{Name}: settings not saved: {e.Message}"); }
    }

    void SettingChanged()
    {
        _dirty = true;
        Call("OnSettingsChanged", Plugin.OnSettingsChanged);
    }

    internal void Tick()
    {
        if (IsEnable && Error is null && !_initialised && _game.InGame)
        {
            Call("Initialise", () =>
            {
                _initialised = Plugin.Initialise();
                if (!_initialised) Error = "Initialise said no";
            });
        }
        if (!Running) return;
        long start = Stopwatch.GetTimestamp();
        Call("Tick", Plugin.Tick);
        Measured(TickDebugInformation, start);
    }

    void Render(IOverlayDraw ui)
    {
        if (!Running) return;
        long start = Stopwatch.GetTimestamp();
        _graphics.Begin(ui);
        try
        {
            Plugin.Render();
            _graphics.End();
        }
        catch (Exception e)
        {
            Failed("Render", e);
            Discard(ui);
            return;
        }
        Measured(RenderDebugInformation, start);
    }

    void Measured(DebugInformation debug, long start)
    {
        if (!_game.Core.CollectDebugInformation) return;
        debug.Add(start);
        _game.PluginMilliseconds += debug.Tick;
        if (debug.Tick > _game.Core.CriticalTimeForPlugin)
        {
            DebugWindow.LogError($"{debug.Name}: {debug.Tick:0} ms in one frame (Core > Performance)", 3f);
        }
    }

    internal void DrawSettings(IOverlayDraw ui)
    {
        if (Error is not null) ui.TextColored(OverlayColors.Bad, $"Stopped: {Error}. Turn it off and on to try again.");
        if (Plugin.Description.Length > 0) ui.TextWrapped(Plugin.Description, OverlayColors.Muted);
        if (_menuBroken) return;
        _graphics.Begin(ui);
        try
        {
            Plugin.DrawSettings();
            _graphics.End();
        }
        catch (Exception e)
        {
            _menuBroken = true;
            Failed("DrawSettings", e);
            Discard(ui);
        }
    }

    /// <summary>An open scope makes LECE take back everything this renderer drew in the frame. An exception would do that too,
    /// but LECE turns the whole mod off after three.</summary>
    static void Discard(IOverlayDraw ui) => ui.PushId("discard");

    /// <summary>Calls into the plugin; an exception is counted, not passed on.</summary>
    internal void Call(string what, Action call)
    {
        try { call(); }
        catch (Exception e) { Failed(what, e); }
    }

    void Failed(string what, Exception e)
    {
        DebugWindow.LogError($"{Name}.{what}: {e.GetType().Name}: {e.Message}");
        long now = Environment.TickCount64;
        if (now - _lastError > ErrorWindowMs) _errors = 0;
        _lastError = now;
        if (++_errors >= MaxErrors) Error = $"{what} threw {e.GetType().Name}: {e.Message}";
    }
}
