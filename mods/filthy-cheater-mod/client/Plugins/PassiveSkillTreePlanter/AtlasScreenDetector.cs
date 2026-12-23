using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>
/// Shared Atlas (the map screen) finder used by MapHack and MapsExchange. The Atlas has no GamePanel flag and its
/// nodes are plain controls; alignment against the server's Atlas node table is the reliable proof. The wide-child
/// search is bounded because the loot-label layer can have 50+ children and a very large subtree.
/// </summary>
internal sealed class AtlasScreenDetector(GameController game)
{
    const long LookMs = 500;
    const int FewestParts = 80, MostTries = 3, VisitBudget = 300;
    readonly NodesOnScreen _shown = new(game);
    readonly Dictionary<(nint Handle, int Parts), int> _tried = [];
    long _nextLookMs;

    public void Forget()
    {
        _shown.Forget();
        _tried.Clear();
        _nextLookMs = 0;
    }

    /// <summary>Returns the visible Atlas fit, or null while it is closed, still searching, or throttled.</summary>
    public PassiveTree.Fit? Find(AtlasSnapshot? atlas, IScreensService screens, Vector2 screen)
    {
        try
        {
            if (_shown.Current() is { } fit) return fit;
            if (_shown.IsSearching) return null;
            long now = Environment.TickCount64;
            if (now < _nextLookMs) return null;
            _nextLookMs = now + LookMs;
            if (_shown.IsFound)
            {
                // It was closed.
                _shown.Forget();
                _tried.Clear();
            }
            if (atlas?.Nodes is not { Count: >= 50 } allNodes) return null;
            List<Vector2> nodes = [.. allNodes.Where(n => n.Tier > 0 || n.Unique).Select(n => new Vector2(n.X, n.Y))];
            if (nodes.Count < FewestParts) return null;
            if (screen.X <= 1f || screen.Y <= 1f) return null;
            if ((screens.GetPanelControl(GamePanel.Minimap)?.Parent ?? game.Game.Ui.GetRootControl()) is not { } hud) return null;
            foreach (IUiControl panel in hud.GetChildren())
            {
                if (!panel.Visible || !game.TryGetScreenRect(panel.Rect, out Vector2 min, out Vector2 max)) continue;
                if (max.X - min.X < screen.X * 0.8f || max.Y - min.Y < screen.Y * 0.8f) continue;
                // Stop descending once a list already reaches FewestParts: with the old 100 threshold an 80-99-child
                // Atlas node list was walked into, exhausting VisitBudget before Find() was ever called (regression).
                IReadOnlyList<IUiControl>? parts = NodesOnScreen.MostChildrenWithin(panel, FewestParts, VisitBudget);
                if (parts is null || parts.Count < FewestParts) continue;
                var key = (panel.NativeHandle, parts.Count);
                if (_tried.GetValueOrDefault(key) >= MostTries) continue;
                _tried[key] = _tried.GetValueOrDefault(key) + 1;
                _shown.Find(panel, parts, nodes, (n, c) => PassiveTree.AlignAtlas(n, c, out var pairs) is null ? null : pairs);
                break;
            }
        }
        catch
        {
            // Ignore transient UI tree teardown while changing areas or panels.
        }
        return null;
    }
}
