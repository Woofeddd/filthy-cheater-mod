namespace FilthyCheater.Core;

/// <summary>The menu's "Core" page. Enable: the menu window is open.</summary>
internal sealed class CoreSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);

    [Menu("Refresh area", "Tells every plugin that the area is new.")]
    public ButtonNode RefreshArea { get; set; } = new();
    [Menu("Show debug window", "Milliseconds of the mod's parts and of every plugin, coroutines, caches.")]
    public ToggleNode ShowDebugWindow { get; set; } = new(false);
    [Menu("List profiles", "Each profile has its own plugin settings. New one: a new folder in config.")]
    public ListNode Profiles { get; set; } = new("global", "global");
    [Menu("Current Menu Theme")]
    public ListNode Theme { get; set; } = new("Default", "Default");

    [Menu("Key Settings", 1)]
    public EmptyNode KeyRoot { get; set; } = new();
    [Menu("Main Menu Key Toggle", 10, 1)]
    public HotkeyNode MainMenuKeyToggle { get; set; } = new("F12");

    [Menu("Performance", 2)]
    public EmptyNode PerformanceRoot { get; set; } = new();
    [Menu("Debug information", "With this option you can check how much every plugin works.", parentIndex: 2)]
    public ToggleNode CollectDebugInformation { get; set; } = new(true);
    [Menu("Message if plugin render work more than X ms", 20, 2)]
    public RangeNode<int> CriticalTimeForPlugin { get; set; } = new(100, 1, 2000);
    [Menu("Entites FPS", "How often a second the entities are read.", parentIndex: 2)]
    public RangeNode<int> EntitiesUpdate { get; set; } = new(60, 5, 200);
    [Menu("Limit draw plot in ms", "The debug window draws a curve from this average on.", parentIndex: 2)]
    public RangeNode<float> LimitDrawPlot { get; set; } = new(0.2f, 0.05f, 20f);

    [Menu("Font", "Put .ttf files into the mod's folder \"fonts\" for more.")]
    public ListNode Font { get; set; } = new(Fonts.Default, Fonts.Default);
    [Menu("Debug log", "Logs what the mod itself does: areas, plugins, coroutines.")]
    public ToggleNode DebugLog { get; set; } = new(false);
    [Menu("Volume")]
    public RangeNode<int> Volume { get; set; } = new(100, 0, 100);

    [Menu("Plugins", 3)]
    public EmptyNode PluginsRoot { get; set; } = new();
    [Menu("Reload changed plugins", "Loads new and changed DLLs in Plugins\\Compiled while you play.", parentIndex: 3)]
    public ToggleNode HotReload { get; set; } = new(true);
    [Menu("Compile Source now", "Builds the changed projects in Plugins\\Source (also done at every start). Needs the .NET 10 SDK.", parentIndex: 3)]
    public ButtonNode CompileSource { get; set; } = new();
}
