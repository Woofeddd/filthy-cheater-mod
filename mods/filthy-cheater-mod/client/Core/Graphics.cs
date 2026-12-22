using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

public enum FontAlign { Left, Center, Right }

/// <param name="Textures">Folder for the player's pictures.</param>
internal sealed record GraphicsStyle(ThemeEditor Themes, Fonts Fonts, string Textures);

/// <summary>Draws over the game, click-through. Colors are ABGR (<see cref="OverlayColors"/>.Rgba, <see cref="ColorNode"/>).
/// Only valid inside Render.</summary>
public sealed class Graphics
{
    readonly IOverlayService _overlay;
    readonly GraphicsStyle _style;
    readonly Dictionary<string, OverlayTextureHandle> _images = new(StringComparer.OrdinalIgnoreCase), _gameImages = new(StringComparer.OrdinalIgnoreCase),
        _textures = new(StringComparer.OrdinalIgnoreCase);
    IOverlayDraw? _ui;
    bool _onScreen;

    internal Graphics(IOverlayService overlay, GraphicsStyle style) => (_overlay, _style) = (overlay, style);

    internal static int LoadedImages { get; private set; }

    /// <summary>LECE's own drawing interface: ImGui windows and widgets, plots, tables.</summary>
    public IOverlayDraw LowLevel
    {
        get
        {
            IOverlayDraw ui = Ui;
            if (_onScreen) ui.EndScreenDraw();
            _onScreen = false;
            return ui;
        }
    }

    IOverlayDraw Ui => _ui ?? throw new InvalidOperationException("Graphics 只能在 Render 中使用。");

    IOverlayDraw Screen
    {
        get
        {
            IOverlayDraw ui = Ui;
            if (!_onScreen) ui.BeginScreenDraw(OverlayDrawLayer.Background);
            _onScreen = true;
            return ui;
        }
    }

    internal void Begin(IOverlayDraw ui, bool panel = false)
    {
        (_ui, _onScreen) = (ui, false);
        _style.Fonts.Push(ui, panel);
    }

    internal void End()
    {
        LowLevel.PopFont();
        _ui = null;
    }

    /// <summary>A window in the menu's theme; then always <see cref="EndWindow"/>. Draw its content with <see cref="LowLevel"/>
    /// if this is true.</summary>
    public bool BeginWindow(string title, ref bool open, float width, float height, OverlayWindowFlags flags = OverlayWindowFlags.None)
    {
        IOverlayDraw ui = LowLevel;
        _style.Themes.Push(ui);
        ui.SetNextWindowSize(width, height, OverlayCond.FirstUseEver);
        return ui.BeginWindow(title, ref open, flags);
    }

    public void EndWindow()
    {
        IOverlayDraw ui = LowLevel;
        ui.EndWindow();
        _style.Themes.Pop(ui);
    }

    public Vector2 ScreenSize => new(Ui.State.DisplayWidth, Ui.State.DisplayHeight);

    public Vector2 MeasureText(string text, float scale = 1f)
    {
        OverlayVec2 size = Ui.CalcTextSize(text);
        return new Vector2(size.X, size.Y) * scale;
    }

    /// <summary>The <c>scale</c> that makes text this many pixels high.</summary>
    public float Scale(int pixels) => pixels / MathF.Max(1f, Ui.CalcTextSize("0").Y);

    /// <summary>Returns the size of the text.</summary>
    public Vector2 DrawText(string text, Vector2 position, uint color, float scale = 1f, FontAlign align = FontAlign.Left)
    {
        Vector2 size = MeasureText(text, scale);
        float x = position.X - align switch { FontAlign.Center => size.X / 2f, FontAlign.Right => size.X, _ => 0f };
        Screen.DrawText(x, position.Y, color, text, scale);
        return size;
    }

    public void DrawLine(Vector2 from, Vector2 to, float width, uint color) => Screen.DrawLine(from.X, from.Y, to.X, to.Y, color, width);

    /// <summary>A filled rectangle.</summary>
    public void DrawBox(Vector2 min, Vector2 max, uint color, float rounding = 0f) =>
        Screen.DrawRect(min.X, min.Y, max.X, max.Y, color, filled: true, rounding: rounding);

    /// <summary>A rectangle's outline.</summary>
    public void DrawFrame(Vector2 min, Vector2 max, uint color, float thickness = 1f, float rounding = 0f) =>
        Screen.DrawRect(min.X, min.Y, max.X, max.Y, color, filled: false, thickness, rounding);

    public void DrawCircle(Vector2 center, float radius, uint color, bool filled = false, float thickness = 1f) =>
        Screen.DrawCircle(center.X, center.Y, radius, color, filled, thickness);

    public void DrawTriangle(Vector2 a, Vector2 b, Vector2 c, uint color, bool filled = true) =>
        Screen.DrawTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, color, filled);

    /// <summary>A filled shape without dents.</summary>
    public void DrawPolygon(ReadOnlySpan<Vector2> points, uint color)
    {
        Span<float> xs = stackalloc float[points.Length], ys = stackalloc float[points.Length];
        for (int i = 0; i < points.Length; i++) (xs[i], ys[i]) = (points[i].X, points[i].Y);
        Screen.DrawConvexPolyFilled(xs, ys, color);
    }

    /// <summary>A part of a picture from the player's folder "textures" (ExileApi's own fit). False if it is not there: then draw shapes.</summary>
    public bool TryDrawTexture(string name, Vector2 min, Vector2 max, Vector2 uv0, Vector2 uv1, uint tint = 0xFFFFFFFF)
    {
        if (!_textures.TryGetValue(name, out OverlayTextureHandle image))
        {
            // A miss is kept too, until the plugin is loaded again: no look at the disk in every frame.
            string file = Path.Combine(_style.Textures, name);
            try { if (File.Exists(file)) image = Image(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { DebugWindow.LogError($"{file}：{e.Message}"); }
            _textures[name] = image;
        }
        if (!image.IsValid) return false;
        Screen.DrawImage(image, min.X, min.Y, max.X, max.Y, tint, uv0.X, uv0.Y, uv1.X, uv1.Y);
        return true;
    }

    /// <summary>A panel's background: the player's texture in this color, or a box.</summary>
    public void DrawBackground(string texture, Vector2 min, Vector2 max, uint color)
    {
        if (!TryDrawTexture(texture, min, max, Vector2.Zero, Vector2.One, color)) DrawBox(min, max, color);
    }

    /// <summary>Where something is, seen from the player: (cells to the east, cells to the north) of the grid. One arrow head within 60 cells, two within
    /// 120, else three.</summary>
    public void DrawDirection(Vector2 min, float size, Vector2 cells, uint color)
    {
        const string Texture = "directions.png";
        var (column, row) = DirectionCell(cells);
        var uv = new Vector2(column / 8f, row / 3f);
        if (TryDrawTexture(Texture, min, min + new Vector2(size), uv, uv + new Vector2(1f / 8f, 1f / 3f), color)) return;
        var direction = new Vector2(cells.X - cells.Y, -(cells.X + cells.Y));
        Vector2 along = direction == default ? -Vector2.UnitY : Vector2.Normalize(direction), middle = min + new Vector2(size / 2f);
        for (int i = 0; i <= row; i++) DrawArrow(middle + along * (i - row / 2f) * size * 0.3f, along, size * (1f - 0.2f * row), color);
    }

    /// <summary>Column: from the right, against the clock, in eighths. Row: how far.</summary>
    internal static (int Column, int Row) DirectionCell(Vector2 cells)
    {
        float distance = cells.Length(), turn = MathF.Atan2(cells.Y, cells.X) / MathF.Tau + 1f / 8f; // the map lies askew
        return (((int)MathF.Round(turn * 8f) + 8) % 8, distance > 120f ? 2 : distance > 60f ? 1 : 0);
    }

    /// <summary>An arrow head at <paramref name="center"/> that points along <paramref name="direction"/> (screen axes).</summary>
    public void DrawArrow(Vector2 center, Vector2 direction, float size, uint color)
    {
        Vector2 d = direction == default ? -Vector2.UnitY : Vector2.Normalize(direction), side = new(-d.Y, d.X);
        DrawTriangle(center + d * size * 0.5f, center - d * size * 0.4f + side * size * 0.35f, center - d * size * 0.4f - side * size * 0.35f, color);
    }

    /// <summary>A PNG file, loaded once.</summary>
    public void DrawImage(string pngFile, Vector2 min, Vector2 max, uint tint = 0xFFFFFFFF) => DrawImage(pngFile, min, max, Vector2.Zero, Vector2.One, tint);

    /// <summary>The part of it from <paramref name="uv0"/> to <paramref name="uv1"/> (0 to 1).</summary>
    public void DrawImage(string pngFile, Vector2 min, Vector2 max, Vector2 uv0, Vector2 uv1, uint tint = 0xFFFFFFFF) =>
        Screen.DrawImage(Image(pngFile), min.X, min.Y, max.X, max.Y, tint, uv0.X, uv0.Y, uv1.X, uv1.Y);

    /// <summary>A picture made by the plugin (4 bytes a pixel: red, green, blue, alpha; at most 4096 wide and high), then drawn by
    /// its name like a file.</summary>
    public void SetImage(string name, int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (!_images.TryGetValue(name, out OverlayTextureHandle old)) LoadedImages++;
        _images[name] = _overlay.CreateOrUpdateTexture((uint)width, (uint)height, rgba, old);
    }

    /// <summary>One cell of a texture of the installed game that is a grid of square cells, numbered row by row from 0.
    /// False if the game has no such texture or cell.</summary>
    public bool TryDrawGameCell(string gameFile, int columns, int cell, Vector2 min, Vector2 max, uint tint = 0xFFFFFFFF)
    {
        // A miss is kept too: asking again would search the game's archive every frame.
        if (!_gameImages.TryGetValue(gameFile, out OverlayTextureHandle image)) _gameImages[gameFile] = image = _overlay.LoadGameTexture(gameFile);
        if (!image.IsValid || !_overlay.TryGetTextureSize(image, out uint width, out uint height)
            || !TryGetCell(width, height, columns, cell, out Vector2 uv0, out Vector2 uv1)) return false;
        Screen.DrawImage(image, min.X, min.Y, max.X, max.Y, tint, uv0.X, uv0.Y, uv1.X, uv1.Y);
        return true;
    }

    internal static bool TryGetCell(uint width, uint height, int columns, int cell, out Vector2 uv0, out Vector2 uv1)
    {
        float rows = height / (width / (float)columns);
        uv0 = new Vector2(cell % columns / (float)columns, cell / columns / rows);
        uv1 = uv0 + new Vector2(1f / columns, 1f / rows);
        return cell >= 0 && uv1.Y <= 1.0001f;
    }

    public Vector2 ImageSize(string pngFile)
    {
        _overlay.TryGetTextureSize(Image(pngFile), out uint width, out uint height);
        return new Vector2(width, height);
    }

    OverlayTextureHandle Image(string pngFile)
    {
        if (_images.TryGetValue(pngFile, out OverlayTextureHandle image)) return image;
        LoadedImages++;
        return _images[pngFile] = _overlay.CreateTextureFromPng(File.ReadAllBytes(pngFile));
    }

    /// <summary>Loads the file again at its next use.</summary>
    public void ForgetImage(string pngFile)
    {
        if (!_images.Remove(pngFile, out OverlayTextureHandle image)) return;
        LoadedImages--;
        _overlay.DestroyTexture(image);
    }

    internal void DisposeImages()
    {
        foreach (string file in _images.Keys.ToArray()) ForgetImage(file);
        _textures.Clear();
    }
}
