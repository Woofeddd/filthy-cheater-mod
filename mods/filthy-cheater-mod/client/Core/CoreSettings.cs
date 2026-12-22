namespace FilthyCheater.Core;

/// <summary>The menu's "Core" page. Enable: the menu window is open.</summary>
internal sealed class CoreSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);

    [Menu("刷新区域", "通知所有插件当前区域已重新开始。")]
    public ButtonNode RefreshArea { get; set; } = new();
    [Menu("显示调试窗口", "显示 mod 各部分、各插件、协程和缓存的毫秒耗时。")]
    public ToggleNode ShowDebugWindow { get; set; } = new(false);
    [Menu("配置档案", "每个配置档案都有独立的插件设置。新建档案：在 config 下新建文件夹。")]
    public ListNode Profiles { get; set; } = new("global", "global");
    [Menu("当前菜单主题")]
    public ListNode Theme { get; set; } = new("Default", "Default");

    [Menu("按键设置", 1)]
    public EmptyNode KeyRoot { get; set; } = new();
    [Menu("主菜单开关按键", 10, 1)]
    public HotkeyNode MainMenuKeyToggle { get; set; } = new("F12");

    [Menu("性能", 2)]
    public EmptyNode PerformanceRoot { get; set; } = new();
    [Menu("调试信息", "开启后可查看每个插件的耗时。", parentIndex: 2)]
    public ToggleNode CollectDebugInformation { get; set; } = new(true);
    [Menu("插件单帧耗时超过 X 毫秒时提示", 20, 2)]
    public RangeNode<int> CriticalTimeForPlugin { get; set; } = new(100, 1, 2000);
    [Menu("实体刷新频率（每秒）", "每秒读取实体的次数。", parentIndex: 2)]
    public RangeNode<int> EntitiesUpdate { get; set; } = new(60, 5, 200);
    [Menu("绘制曲线阈值（毫秒）", "平均值达到该值后才在调试窗口绘制曲线。", parentIndex: 2)]
    public RangeNode<float> LimitDrawPlot { get; set; } = new(0.2f, 0.05f, 20f);

    [Menu("字体", "将 .ttf 字体文件放入本 mod 的 \"fonts\" 文件夹可添加更多选择。")]
    public ListNode Font { get; set; } = new(Fonts.Default, Fonts.Default);
    [Menu("调试日志", "记录本 mod 自身的运行信息：区域、插件、协程。")]
    public ToggleNode DebugLog { get; set; } = new(false);
    [Menu("音量")]
    public RangeNode<int> Volume { get; set; } = new(100, 0, 100);

    [Menu("插件", 3)]
    public EmptyNode PluginsRoot { get; set; } = new();
    [Menu("重载已更改的插件", "游戏运行时加载 Plugins\\Compiled 中新增或更改的 DLL。", parentIndex: 3)]
    public ToggleNode HotReload { get; set; } = new(true);
    [Menu("立即编译源码", "构建 Plugins\\Source 中已更改的项目（每次启动也会自动执行）。需要 .NET 10 SDK。", parentIndex: 3)]
    public ButtonNode CompileSource { get; set; } = new();
}
