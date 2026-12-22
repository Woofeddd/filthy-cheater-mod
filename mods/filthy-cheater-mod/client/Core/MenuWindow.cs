using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>The settings window: Core, the ThemeEditor and the plugins with their switches left, the chosen page right.</summary>
internal sealed class MenuWindow(CoreSettings settings, PluginManager plugins, ThemeEditor themes)
{
    const string CorePage = "Core", ThemePage = "ThemeEditor";
    readonly List<SettingsHolder> _core = SettingsParser.Parse(settings);
    readonly DebugInformation _debug = new("MenuWindow", "This settings window.", main: false);
    string _selected = CorePage; // a page above, or a plugin's internal name

    public void Draw(IOverlayDraw ui)
    {
        if (settings.Enable) _debug.TickAction(() => DrawWindow(ui));
    }

    void DrawWindow(IOverlayDraw ui)
    {
        bool open = true;
        ui.SetNextWindowSize(800f, 600f, OverlayCond.FirstUseEver);
        if (ui.BeginWindow("HUD S3ttings", ref open))
        {
            PluginWrapper[] byName = [.. plugins.Plugins.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
            ui.BeginChild("Left menu window", 200f, 0f, OverlayChildFlags.Borders);
            if (ui.Selectable(CorePage, _selected == CorePage)) _selected = CorePage;
            ui.Separator();
            if (ui.Selectable(ThemePage, _selected == ThemePage)) _selected = ThemePage;
            ui.Separator();
            foreach (PluginWrapper plugin in byName)
            {
                ui.PushId(plugin.InternalName);
                bool on = plugin.IsEnable && plugin.Error is null;
                if (ui.Checkbox("##on", ref on)) plugin.TurnOnOffPlugin(on);
                ui.SameLine();
                string stopped = plugin.Error is null ? string.Empty : " (stopped)";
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
