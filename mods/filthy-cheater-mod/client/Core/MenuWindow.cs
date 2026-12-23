using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>The settings window: Core, the ThemeEditor and the plugins with their switches left, the chosen page right.</summary>
internal sealed class MenuWindow(CoreSettings settings, PluginManager plugins, ThemeEditor themes)
{
    const string CorePage = "Core", ThemePage = "ThemeEditor";
    const string CoreLabel = "核心", ThemeLabel = "主题编辑器";
    readonly List<SettingsHolder> _core = SettingsParser.Parse(settings);
    readonly DebugInformation _debug = new("菜单窗口", "此设置窗口。", main: false);
    string _selected = CorePage; // a page above, or a plugin's internal name

    public void Draw(IOverlayDraw ui)
    {
        if (settings.Enable) _debug.TickAction(() => DrawWindow(ui));
    }

    void DrawWindow(IOverlayDraw ui)
    {
        bool open = true;
        ui.SetNextWindowSize(800f, 600f, OverlayCond.FirstUseEver);
        if (ui.BeginWindow("污秽作弊模组设置", ref open))
        {
            PluginWrapper[] byName = [.. plugins.Plugins.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
            ui.BeginChild("Left menu window", 200f, 0f, OverlayChildFlags.Borders);
            if (ui.Selectable(CoreLabel, _selected == CorePage)) _selected = CorePage;
            ui.Separator();
            if (ui.Selectable(ThemeLabel, _selected == ThemePage)) _selected = ThemePage;
            ui.Separator();
            foreach (PluginWrapper plugin in byName)
            {
                ui.PushId(plugin.InternalName);
                bool on = plugin.IsEnable && plugin.Error is null;
                if (ui.Checkbox("##on", ref on)) plugin.TurnOnOffPlugin(on);
                ui.SameLine();
                string stopped = plugin.Error is null ? string.Empty : "（已停止）";
                if (ui.Selectable($"{plugin.Name}{stopped}###name", _selected == plugin.InternalName)) _selected = plugin.InternalName;
                ui.PopId();
            }
            ui.EndChild();
            ui.SameLine();
            ui.BeginChild("Options", 0f, 0f, OverlayChildFlags.Borders);
            ui.PushId(_selected); // two plugins' settings may have the same name
            if (_selected == ThemePage) themes.DrawPage(ui);
            else if (byName.FirstOrDefault(p => p.InternalName == _selected) is { } chosen) chosen.DrawSettings(ui);
            else foreach (SettingsHolder line in _core) line.Draw(ui);
            ui.PopId();
            ui.EndChild();
        }
        ui.EndWindow();
        settings.Enable.Value = open;
    }
}
