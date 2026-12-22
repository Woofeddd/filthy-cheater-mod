using System.Globalization;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Core > Show debug window: what the mod's parts, the plugins and the coroutines cost.</summary>
internal sealed class PerformanceWindow(CoreSettings settings, GameController game)
{
    static readonly uint Green = OverlayColors.Rgba(0, 200, 0), Yellow = OverlayColors.Rgba(255, 255, 0),
        Orange = OverlayColors.Rgba(255, 165, 0), Red = OverlayColors.Rgba(255, 0, 0), Chosen = OverlayColors.Rgba(255, 69, 0);
    readonly DebugInformation _debug = new("DebugWindow", "This window.", main: false);
    DebugInformation? _selected;

    /// <summary>All of the mod's work in a frame.</summary>
    public DebugInformation Program { get; } = new("Main", "Everything the mod does in a frame, on the game's thread and in the overlay.");

    public DebugInformation AllPlugins { get; } = new("All plugins", "Tick and Render of every plugin.");

    public void Draw(IOverlayDraw ui)
    {
        if (settings.ShowDebugWindow) _debug.TickAction(() => DrawWindow(ui));
    }

    void DrawWindow(IOverlayDraw ui)
    {
        bool open = true;
        ui.SetNextWindowSize(900f, 500f, OverlayCond.FirstUseEver);
        if (ui.BeginWindow("Debug window", ref open))
        {
            ui.Text($"Program work: {Ms(Program.Average, "0.0000")} ms");
            ui.BeginTabBar("pages");
            ui.BeginTabItem("MainDebugs");
            Table(ui, "main", Program, [.. DebugInformation.All.Where(d => d.Main && !IsPlugin(d))]);
            ui.EndTabItem();
            ui.BeginTabItem("NotMainDebugs");
            Table(ui, "other", null, [.. DebugInformation.All.Where(d => !d.Main)]);
            ui.EndTabItem();
            ui.BeginTabItem("Plugins");
            Table(ui, "plugins", AllPlugins, [AllPlugins, .. DebugInformation.All.Where(IsPlugin)]);
            ui.EndTabItem();
            ui.BeginTabItem("Coroutines");
            DrawCoroutines(ui, game.MainRunner);
            ui.EndTabItem();
            ui.BeginTabItem("Caches");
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
        string[] columns = whole is null ? ["Name", "Tick", "Total"] : ["Name", "%", "Tick", "Total", "Total %"];
        ui.BeginTable(id, columns.Length + 1, OverlayTableFlags.Resizable | OverlayTableFlags.Borders | OverlayTableFlags.SizingFixedFit);
        foreach (string column in columns) ui.TableSetupColumn(column);
        ui.TableSetupColumn($"Data for {Ms(DebugInformation.SizeArray / fps, "0")} sec.");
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
            Cell($"Min: {Ms(min)} Max: {Ms(max, "00.000")} Avg: {Ms(average)} TAMax: {Ms(d.TotalMaxAverage, "00.000")}");
            if (average >= settings.LimitDrawPlot)
            {
                ui.BeginPlot("##plot", 250f, 60f, OverlayPlotFlags.CanvasOnly | OverlayPlotFlags.NoInputs);
                ui.PlotLine("ms", d.Ticks, OverlayColors.Text);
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
        ui.Text($"{d.Name}: {d.Count} calls, index {d.Index}, total {Ms(d.Total)} ms");
        ui.BeginPlot($"##{d.Name}", -1f, 160f, OverlayPlotFlags.NoLegend, "call", "ms");
        ui.PlotBars("ms", d.Ticks, OverlayColors.Gold);
        ui.EndPlot();
        if (ui.Button("Close")) _selected = null;
    }

    static void DrawCoroutines(IOverlayDraw ui, Runner runner)
    {
        ui.Text(runner.Name);
        string[] columns = ["Name", "Owner", "Ticks", "Time ms", "Started", "Timeout", "DoWork", "Done", "Priority", "DO"];
        ui.BeginTable("coroutines", columns.Length, OverlayTableFlags.Resizable | OverlayTableFlags.Borders | OverlayTableFlags.SizingStretchProp);
        foreach (string column in columns) ui.TableSetupColumn(column);
        ui.TableHeadersRow();
        int i = 0;
        foreach (Coroutine c in runner.Coroutines.ToArray())
        {
            ui.PushId(i++);
            ui.TableNextRow();
            foreach (string text in (string[])[c.Name, c.OwnerName, $"{c.Ticks}", Ms(c.Milliseconds), $"{c.Started:HH:mm:ss}", c.Timeout, $"{c.Running}", $"{c.IsDone}", $"{c.Priority}"])
            {
                ui.TableNextColumn();
                ui.Text(text);
            }
            ui.TableNextColumn();
            if (ui.SmallButton(c.Running ? "Pause" : "Start"))
            {
                if (c.Running) c.Pause();
                else c.Resume();
            }
            ui.SameLine();
            if (ui.SmallButton("Done")) c.Done();
            ui.PopId();
        }
        ui.EndTable();
        ui.BeginCollapsingHeader("Finished coroutines");
        foreach (Coroutine c in runner.FinishedCoroutines) ui.Text($"{c.Name} - {c.Ticks} - {c.OwnerName} - {c.Started:HH:mm:ss} - {c.Finished:HH:mm:ss}");
        ui.EndCollapsingHeader();
    }

    void DrawCaches(IOverlayDraw ui)
    {
        ui.Text($"Area: {game.Area?.AreaId ?? "-"}");
        ui.Text($"Entities: {game.Entities.Count}, version {game.EntityListWrapper.EntitiesVersion}");
        ui.Text($"Names: {game.EntityListWrapper.CachedNames}   hostility: {game.EntityListWrapper.CachedHostility}");
        ui.Text($"Images: {Graphics.LoadedImages}");
        ui.Text($"Managed memory: {GC.GetTotalMemory(false) / 1048576} MB, collections {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
    }
}
