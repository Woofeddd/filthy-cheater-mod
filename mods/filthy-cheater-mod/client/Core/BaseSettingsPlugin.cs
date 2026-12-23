using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>A plugin. Derive from <see cref="BaseSettingsPlugin{TSettings}"/>, which has an empty default for everything.
/// All calls come on the game thread.</summary>
public interface IPlugin
{
    string Name { get; }
    string Description { get; }

    /// <summary>Lower ones tick and draw first.</summary>
    int Order { get; }

    /// <summary>
    /// Whether an enabled instance needs the shared entity list and its EntityAdded/EntityRemoved events refreshed.
    /// Plugins that only use their own World queries should override this to false; unknown plugins keep the old default.
    /// </summary>
    bool WantsEntitySnapshots => true;

    ISettings _Settings { get; }

    /// <summary>The plugin's own folder (built-in plugins: the framework's data folder).</summary>
    string DirectoryFullName { get; set; }

    void SetApi(GameController gameController, Graphics graphics, PluginManager pluginManager);

    /// <summary>Once, with the settings loaded; also when the plugin is off.</summary>
    void OnLoad();

    /// <summary>Before the first Tick. False turns the plugin off.</summary>
    bool Initialise();

    /// <summary>The mod closes or the plugin is reloaded: give back what OnLoad and Initialise took.</summary>
    void OnUnload();

    /// <summary>Every frame in game while the plugin is on.</summary>
    void Tick();

    /// <summary>Every overlay frame in game while the plugin is on; the only place to draw.</summary>
    void Render();

    /// <summary>The plugin's page in the menu.</summary>
    void DrawSettings();

    /// <summary>A setting changed, in the menu or by the plugin.</summary>
    void OnSettingsChanged();

    /// <summary>A new area; also when the plugin is off.</summary>
    void AreaChange(AreaInfo area);

    void EntityAdded(WorldEntitySnapshot entity);
    void EntityRemoved(WorldEntitySnapshot entity);

    /// <summary>Another plugin called PublishEvent.</summary>
    void ReceiveEvent(string eventId, object? args);
}

/// <summary>Base class of plugins: <c>class MyPlugin : BaseSettingsPlugin&lt;MySettings&gt;</c>, then override what you need.</summary>
public abstract class BaseSettingsPlugin<TSettings> : IPlugin where TSettings : ISettings, new()
{
    PluginManager? _pluginManager;
    List<SettingsHolder>? _drawers;

    protected BaseSettingsPlugin() => Name = GetType().Name;

    public TSettings Settings { get; } = new();
    public ISettings _Settings => Settings;
    public string Name { get; protected set; }
    public string Description { get; protected set; } = string.Empty;
    public int Order { get; protected set; }
    public virtual bool WantsEntitySnapshots => true;
    public string DirectoryFullName { get; set; } = string.Empty;
    public GameController GameController { get; private set; } = null!;
    public Graphics Graphics { get; private set; } = null!;

    public void SetApi(GameController gameController, Graphics graphics, PluginManager pluginManager) =>
        (GameController, Graphics, _pluginManager) = (gameController, graphics, pluginManager);

    public virtual void OnLoad() { }
    public virtual bool Initialise() => true;
    public virtual void OnUnload() { }
    public virtual void Tick() { }
    public virtual void Render() { }
    public virtual void OnSettingsChanged() { }
    public virtual void AreaChange(AreaInfo area) { }
    public virtual void EntityAdded(WorldEntitySnapshot entity) { }
    public virtual void EntityRemoved(WorldEntitySnapshot entity) { }
    public virtual void ReceiveEvent(string eventId, object? args) { }

    public virtual void DrawSettings()
    {
        foreach (SettingsHolder drawer in _drawers ??= SettingsParser.Parse(Settings)) drawer.Draw(Graphics.LowLevel);
    }

    /// <summary>All plugins, the built-in ones and the player's.</summary>
    public IReadOnlyList<PluginWrapper> Plugins => _pluginManager?.Plugins ?? [];

    public void PublishEvent(string eventId, object? args = null) => _pluginManager?.ReceivePluginEvent(eventId, args, this);

    public void LogMessage(string text, float seconds = 3f) => DebugWindow.LogMsg($"{Name}：{text}", seconds);

    public void LogError(string text, float seconds = 6f) => DebugWindow.LogError($"{Name}：{text}", seconds);
}
