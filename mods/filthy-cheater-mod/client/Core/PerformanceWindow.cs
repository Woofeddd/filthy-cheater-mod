using System.Globalization;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Core > Show debug window: what the mod's parts, the plugins and the coroutines cost.</summary>
internal sealed class PerformanceWindow(CoreSettings settings, GameController game)
{
    static readonly uint Green = OverlayColors.Rgba(0, 200, 0), Yellow = OverlayColors.Rgba(255, 255, 0),
        Orange = OverlayColors.Rgba(255, 165, 0), Red = OverlayColors.Rgba(255, 0, 0), Chosen = OverlayColors.Rgba(255, 69, 0);
    readonly DebugInformation _debug = new("调试窗口", "此窗口。", main: false);
    DebugInformation? _selected;

    /// <summary>All of the mod's work in a frame.</summary>
    public DebugInformation Program { get; } = new("主流程", "本模组在一帧内、在游戏线程和叠加层中执行的全部工作。");

    public DebugInformation AllPlugins { get; } = new("所有插件", "每个插件的 Tick 与渲染。");

    public void Draw(IOverlayDraw ui)
    {
        if (settings.ShowDebugWindow) _debug.TickAction(() => DrawWindow(ui));
    }

    void DrawWindow(IOverlayDraw ui)
    {
        bool open = true;
        ui.SetNextWindowSize(900f, 500f, OverlayCond.FirstUseEver);
        if (ui.BeginWindow("调试窗口", ref open))
        {
            ui.Text($"程序耗时：{Ms(Program.Average, "0.0000")} 毫秒");
            ui.BeginTabBar("pages");
            ui.BeginTabItem("主调试项");
            Table(ui, "main", Program, [.. DebugInformation.All.Where(d => d.Main && !IsPlugin(d))]);
            ui.EndTabItem();
            ui.BeginTabItem("其他调试项");
            Table(ui, "other", null, [.. DebugInformation.All.Where(d => !d.Main)]);
            ui.EndTabItem();
            ui.BeginTabItem("插件");
            Table(ui, "plugins", AllPlugins, [AllPlugins, .. DebugInformation.All.Where(IsPlugin)]);
            ui.EndTabItem();
            ui.BeginTabItem("协程");
            DrawCoroutines(ui, game.MainRunner);
            ui.EndTabItem();
            ui.BeginTabItem("缓存");
            DrawCaches(ui);
            ui.EndTabItem();
            ui.EndTabBar();
            if (_selected is not null) Details(ui, _selected);
        }
        ui.EndWindow();
        settings.ShowDebugWindow.Value = open;
    }

    static bool IsPlugin(DebugInformation d) => d.Name.EndsWith("[P]", StringComparison.Ordinal) || d.Name.EndsWith("[R]", StringComparison.Ordinal);

    static string Ms(double ms, string format = "0.000") => ms.ToString(format, CultureInfo.InvariantCulture);

    void Table(IOverlayDraw ui, string id, DebugInformation? whole, DebugInformation[] lines)
    {
        float fps = MathF.Max(1f, ui.State.Fps);
        string[] columns = whole is null ? ["名称", "本次耗时", "累计耗时"] : ["名称", "%", "本次耗时", "累计耗时", "累计占比"];
        ui.BeginTable(id, columns.Length + 1, OverlayTableFlags.Resizable | OverlayTableFlags.Borders | OverlayTableFlags.SizingFixedFit);
        foreach (string column in columns) ui.TableSetupColumn(column);
        ui.TableSetupColumn($"近 {Ms(DebugInformation.SizeArray / fps, "0")} 秒的数据");
        ui.TableHeadersRow();
        (float wholeSum, _, _) = whole?.Stats() ?? default;
        float share = whole is null ? 0f : whole.Average / Math.Max(1, lines.Length);
        foreach (DebugInformation d in lines)
        {
            var (sum, min, max) = d.Stats();
            float average = d.Count == 0 ? 0f : sum / d.Count;
            uint color = whole is null ? OverlayColors.Text : average <= share * 0.5f ? Green : average >= share * 4f ? Red : average >= share * 1.5f ? Orange : Yellow;
            ui.PushId(d.Name);
            ui.TableNextRow();
            ui.TableNextColumn();
            if (_selected == d) ui.PushStyleColor(OverlayStyleColor.Text, Chosen);
            if (ui.Selectable(d.Name, false)) _selected = _selected == d ? null : d;
            if (_selected == d) ui.PopStyleColor();
            if (d.Description.Length > 0)
            {
                ui.BeginItemTooltip();
                ui.Text(d.Description);
                ui.EndTooltip();
            }
            if (whole is not null) Cell($"{Ms(wholeSum > 0f ? sum / wholeSum * 100f : 0f, "0.00")} %");
            Cell(Ms(d.Tick, "0.0000"));
            Cell(Ms(d.Total));
            if (whole is not null) Cell($"{Ms(whole.Total > 0 ? d.Total / whole.Total * 100 : 0, "0.00")} %");
            Cell($"最小：{Ms(min)} 最大：{Ms(max, "00.000")} 平均：{Ms(average)} 最高均值：{Ms(d.TotalMaxAverage, "00.000")}");
            if (average >= settings.LimitDrawPlot)
            {
                ui.BeginPlot("##plot", 250f, 60f, OverlayPlotFlags.CanvasOnly | OverlayPlotFlags.NoInputs);
                ui.PlotLine("毫秒", d.Ticks, OverlayColors.Text);
                ui.EndPlot();
            }
            ui.PopId();

            void Cell(string text)
            {
                ui.TableNextColumn();
                ui.TextColored(color, text);
            }
        }
        ui.EndTable();
    }

    void Details(IOverlayDraw ui, DebugInformation d)
    {
        ui.Separator();
        ui.Text($"{d.Name}：{d.Count} 次调用，索引 {d.Index}，累计 {Ms(d.Total)} 毫秒");
        ui.BeginPlot($"##{d.Name}", -1f, 160f, OverlayPlotFlags.NoLegend, "调用", "毫秒");
        ui.PlotBars("毫秒", d.Ticks, OverlayColors.Gold);
        ui.EndPlot();
        if (ui.Button("关闭")) _selected = null;
    }

    static void DrawCoroutines(IOverlayDraw ui, Runner runner)
    {
        ui.Text(runner.Name);
        string[] columns = ["名称", "所有者", "更新次数", "耗时（毫秒）", "开始时间", "超时", "运行中", "已完成", "优先级", "操作"];
        ui.BeginTable("coroutines", columns.Length, OverlayTableFlags.Resizable | OverlayTableFlags.Borders | OverlayTableFlags.SizingStretchProp);
        foreach (string column in columns) ui.TableSetupColumn(column);
        ui.TableHeadersRow();
        int i = 0;
        foreach (Coroutine c in runner.Coroutines.ToArray())
        {
            ui.PushId(i++);
            ui.TableNextRow();
            foreach (string text in (string[])[c.Name, c.OwnerName, $"{c.Ticks}", Ms(c.Milliseconds), $"{c.Started:HH:mm:ss}", c.Timeout, c.Running ? "是" : "否", c.IsDone ? "是" : "否", $"{c.Priority}"])
            {
                ui.TableNextColumn();
                ui.Text(text);
            }
            ui.TableNextColumn();
            if (ui.SmallButton(c.Running ? "暂停" : "开始"))
            {
                if (c.Running) c.Pause();
                else c.Resume();
            }
            ui.SameLine();
            if (ui.SmallButton("完成")) c.Done();
            ui.PopId();
        }
        ui.EndTable();
        ui.BeginCollapsingHeader("已结束的协程");
        foreach (Coroutine c in runner.FinishedCoroutines) ui.Text($"{c.Name} - {c.Ticks} - {c.OwnerName} - {c.Started:HH:mm:ss} - {c.Finished:HH:mm:ss}");
        ui.EndCollapsingHeader();
    }

    void DrawCaches(IOverlayDraw ui)
    {
        ui.Text($"区域：{game.Area?.AreaId ?? "-"}");
        ui.Text($"实体：{game.Entities.Count}，版本 {game.EntityListWrapper.EntitiesVersion}");
        ui.Text($"名称：{game.EntityListWrapper.CachedNames}   敌对：{game.EntityListWrapper.CachedHostility}");
        ui.Text($"图像：{Graphics.LoadedImages}");
        ui.Text($"托管内存：{GC.GetTotalMemory(false) / 1048576} MB，GC 回收次数 {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
    }
}
