using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>Finds how the game shows a net of nodes (the Atlas) right now. Two nodes far apart and the controls the game draws
/// them with then tell pan and zoom in every frame.</summary>
internal sealed class NodesOnScreen(GameController game)
{
    public const int ScaleAt = 0x168; // of every control: the UI's units (1600 on the screen's height) for one of its own (Game.exe 3.29.3d)

    IUiControl? _panel;
    (IUiControl Control, Vector2 Node)? _first, _second;
    Task<(IUiControl Panel, (IUiControl, Vector2) First, (IUiControl, Vector2) Second)?>? _search;

    public bool IsFound => _first is not null;

    public bool IsSearching => _search is not null;

    public void Forget() => (_panel, _first, _second, _search) = (null, null, null, null);

    /// <summary>The control with by far the most children is the net itself: one or more for each node.</summary>
    public static IReadOnlyList<IUiControl> MostChildren(IUiControl panel, int nodesOwnParts)
    {
        const int DeepestLevel = 5;
        IReadOnlyList<IUiControl> most = [];
        Search(panel, 0);
        return most;

        void Search(IUiControl control, int level)
        {
            IReadOnlyList<IUiControl> children = [.. control.GetChildren()];
            if (children.Count > most.Count) most = children;
            if (level < DeepestLevel && children.Count < nodesOwnParts) foreach (IUiControl child in children) Search(child, level + 1);
        }
    }

    /// <summary>
    /// Bounded variant for unknown-panel probing. The loot-label layer under HUD has 50-60 direct children but a
    /// huge descendant tree; the old unbounded MostChildren took ~0.5 s on the game thread when Z showed labels.
    /// Returns null if the visit budget runs out. Atlas candidates need only a few dozen visits.
    /// </summary>
    public static IReadOnlyList<IUiControl>? MostChildrenWithin(IUiControl panel, int nodesOwnParts, int maxVisits)
    {
        const int DeepestLevel = 5;
        IReadOnlyList<IUiControl>? most = null;
        int visited = 0;
        return Search(panel, 0) ? most : null;

        bool Search(IUiControl control, int level)
        {
            if (++visited > maxVisits) return false;
            try
            {
                IReadOnlyList<IUiControl> children = control.GetChildren();
                if (most is null || children.Count > most.Count) most = children;
                if (level < DeepestLevel && children.Count < nodesOwnParts)
                    foreach (IUiControl child in children)
                        if (!Search(child, level + 1)) return false;
                return true;
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>Lays the nodes over the controls beside the game; the answer is there some frames later.</summary>
    public void Find(IUiControl panel, IReadOnlyList<IUiControl> parts, IReadOnlyList<Vector2> nodes, Func<IReadOnlyList<Vector2>, IReadOnlyList<Vector2>, List<(int Node, int Control)>?> align)
    {
        List<(IUiControl Control, Vector2 At)> controls = [.. parts.Select(c => (c, Center(c))).Where(c => c.Item2 is not null).Select(c => (c.c, c.Item2!.Value))];
        Vector2[] places = [.. controls.Select(c => c.At)];
        _search = Task.Run<(IUiControl, (IUiControl, Vector2), (IUiControl, Vector2))?>(() =>
        {
            if (align(nodes, places) is not { } pairs) return null;
            var left = pairs.MinBy(p => nodes[p.Node].X + nodes[p.Node].Y);
            var right = pairs.MaxBy(p => nodes[p.Node].X + nodes[p.Node].Y);
            return (panel, (controls[left.Control].Control, nodes[left.Node]), (controls[right.Control].Control, nodes[right.Node]));
        });
    }

    /// <summary>Null: not found, or no longer shown.</summary>
    public PassiveTree.Fit? Current()
    {
        if (_search is { IsCompleted: true } done)
        {
            _search = null;
            if (done.IsCompletedSuccessfully && done.Result is { } found) (_panel, _first, _second) = found;
        }
        if (_panel is not { Visible: true } || _first is not { } a || _second is not { } b || Center(a.Control) is not { } atA || Center(b.Control) is not { } atB) return null;
        float scale = Vector2.Distance(atA, atB) / Vector2.Distance(a.Node, b.Node);
        if (scale > 0f) return new PassiveTree.Fit(scale, atA - scale * a.Node);
        Forget();
        return null;
    }

    Vector2? Center(IUiControl control)
    {
        UiRect r = control.Rect;
        if (r is not { Width: > 0f, Height: > 0f }) return null;
        // The rect is in the control's own units, which the net's zoom changes: without the scale every place would be wrong.
        if (!game.TryReadMemory(control.NativeHandle + ScaleAt, out float scale) || scale is not (> 0.001f and < 100f)) return null;
        return game.Game.Camera.TryVirtualUiToClientPixels(scale * (r.X + r.Width / 2f), scale * (r.Y + r.Height / 2f), out float x, out float y) ? new Vector2(x, y) : null;
    }
}
