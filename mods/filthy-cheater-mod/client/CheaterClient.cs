using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>The one <see cref="IClientMod"/> LECE loads from this assembly; each cheat hangs off it. Its menu (shown with
/// LECE's overlay, Insert) has one tab per cheat.</summary>
public sealed class CheaterClient : IClientMod
{
    AutoKeys? _autoKeys;
    Combat? _combat;
    IDisposable? _menu;
    bool _menuOpen = true;

    public void Load(IClientContext context)
    {
        MapHack.Load(context);
        _autoKeys = new AutoKeys(context);
        _combat = new Combat(context);
        _menu = context.Game.Overlay.RegisterRenderer("filthy-cheater.menu", Menu, priority: 49, drawWhenHidden: false);
    }

    public void Unload()
    {
        _menu?.Dispose();
        _combat?.Dispose();
        _autoKeys?.Dispose();
        MapHack.Unload();
    }

    void Menu(IOverlayDraw ui)
    {
        if (!_menuOpen) return;
        ui.SetNextWindowSize(460f, 560f, OverlayCond.FirstUseEver);
        if (ui.BeginWindow("Filthy Cheater", ref _menuOpen))
        {
            ui.TextDisabled($"Hotkeys: {MapHack.HotkeyName} MapHack   {_autoKeys?.HotkeyName} Auto Keys   Insert this menu");
            ui.BeginTabBar("filthy-cheater.tabs");
            Tab(ui, "MapHack", MapHack.DrawSettings);
            Tab(ui, "Auto Keys", u => _autoKeys?.DrawSettings(u));
            Tab(ui, "Combat & Info", u => _combat?.DrawSettings(u));
            ui.EndTabBar();
        }
        ui.EndWindow();
    }

    // Every tab's content always goes out: LECE skips an inactive tab's commands natively, and BeginTabItem's return
    // value stays false (gating on it showed empty tabs; LE.trade's price menu has the same note).
    static void Tab(IOverlayDraw ui, string label, Action<IOverlayDraw> body)
    {
        ui.BeginTabItem(label);
        body(ui);
        ui.EndTabItem();
    }
}
