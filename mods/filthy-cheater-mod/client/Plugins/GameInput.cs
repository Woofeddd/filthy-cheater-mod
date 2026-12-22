using System.Collections;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>Moves and clicks the mouse in the game's window, for coroutines (screen pixels).</summary>
internal sealed class GameInput(GameController game)
{
    public const uint Shift = 0x10, Ctrl = 0x11, Enter = 0x0D, Left = 0x25, Right = 0x27;
    readonly HashSet<uint> _held = [];

    public Vector2 Position => new(game.Game.Input.MousePosition.X, game.Game.Input.MousePosition.Y);

    /// <summary>In <paramref name="steps"/> steps, one per frame; 0: at once.</summary>
    public IEnumerator Move(Vector2 to, int steps = 0)
    {
        Vector2 from = Position;
        for (int i = 1; i < steps; i++)
        {
            MoveNow(Vector2.Lerp(from, to, (float)i / steps));
            yield return null;
        }
        MoveNow(to);
        yield return new WaitTime(10);
    }

    void MoveNow(Vector2 to) => Send(OverlaySyntheticInputKind.MouseMove, 0, to);

    public void Click(Vector2 at, bool left = true) => Send(OverlaySyntheticInputKind.MouseClick, left ? 1u : 2u, at);

    public void Press(uint key) => Send(OverlaySyntheticInputKind.KeyPress, key);

    public void Type(string text)
    {
        foreach (char c in text) Send(OverlaySyntheticInputKind.Char, c);
    }

    /// <summary>Holds a modifier for the next clicks. <see cref="ReleaseAll"/> must follow on every way out.</summary>
    public void Hold(uint key)
    {
        if (_held.Add(key)) Send(OverlaySyntheticInputKind.KeyDown, key);
    }

    public void ReleaseAll()
    {
        foreach (uint key in _held) Send(OverlaySyntheticInputKind.KeyUp, key);
        _held.Clear();
    }

    void Send(OverlaySyntheticInputKind kind, uint code, Vector2 at = default) => game.Game.Overlay.SendSyntheticInput(kind, code, (int)at.X, (int)at.Y);

    /// <summary>Where an item of an open inventory or stash tab is on the screen.</summary>
    public bool TryItemRect(HoveredItemInfo item, out Vector2 min, out Vector2 max)
    {
        if (item.ControlHandle != 0 && game.Game.Ui.WrapControl(item.ControlHandle) is { Rect: { Width: > 0f } rect } && game.TryGetScreenRect(rect, out min, out max)) return true;
        return TryCellRect(item.InventoryId, item.GridX, item.GridY, item.Width, item.Height, out min, out max);
    }

    /// <summary>Cells of an inventory's grid, found as the largest visible part of its panel with the grid's proportions.</summary>
    public bool TryCellRect(uint inventoryId, int x, int y, int width, int height, out Vector2 min, out Vector2 max)
    {
        const uint MainInventory = 1;
        const int DeepestLevel = 8;
        min = max = default;
        if (game.Game.Inventory.GetInventory(inventoryId) is not { Width: > 0, Height: > 0 } inventory
            || game.Game.Screens.GetPanelControl(inventoryId == MainInventory ? GamePanel.Inventory : GamePanel.Stash) is not { } panel) return false;
        float shape = (float)inventory.Width / inventory.Height;
        IUiControl? grid = null;
        Search(panel, 0);
        if (grid is null || !game.TryGetScreenRect(grid.Rect, out Vector2 gridMin, out Vector2 gridMax)) return false;
        Vector2 cell = (gridMax - gridMin) / new Vector2(inventory.Width, inventory.Height);
        min = gridMin + cell * new Vector2(x, y);
        max = min + cell * new Vector2(width, height);
        return true;

        void Search(IUiControl control, int level)
        {
            if (!control.Visible) return;
            UiRect r = control.Rect;
            if (r.Height > 100f && MathF.Abs(r.Width / r.Height - shape) < 0.03f * shape && (grid is null || r.Width > grid.Rect.Width)) grid = control;
            if (level < DeepestLevel) foreach (IUiControl child in control.GetChildren()) Search(child, level + 1);
        }
    }
}
