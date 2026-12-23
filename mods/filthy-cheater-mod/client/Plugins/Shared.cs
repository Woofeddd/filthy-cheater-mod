using System.Globalization;
using System.Numerics;
using System.Text;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>What several plugins draw and ask the same way.</summary>
internal static class Hud
{
    public static readonly uint White = Rgb(255, 255, 255), Magic = Rgb(136, 136, 255), Rare = Rgb(255, 255, 119), Unique = Rgb(175, 96, 37);

    static uint Rgb(byte r, byte g, byte b) => OverlayColors.Rgba(r, g, b);

    /// <summary>Plain display text from the game's rich-text markup, e.g. "&lt;rgb(255,0,128)&gt;{走私者秘藏}" to "走私者秘藏".</summary>
    public static string PlainLabel(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOfAny(['<', '{', '}']) < 0) return text;
        var plain = new StringBuilder(text.Length);
        bool markup = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '<' && i + 2 < text.Length)
            {
                char after = text[i + 1];
                int close = text.IndexOf('>', i + 2);
                if ((after == '/' || char.IsLetter(after)) && close > 0 && close - i <= 64)
                {
                    markup = true;
                    i = close;
                    continue;
                }
            }
            if (markup && (c == '{' || c == '}')) continue;
            plain.Append(c);
        }
        return plain.ToString();
    }

    public static uint RarityColor(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Magic => Magic,
        ItemRarity.Rare => Rare,
        ItemRarity.Unique => Unique,
        _ => White,
    };

    /// <summary>12345 to "12.35K".</summary>
    public static string ToShorten(double value, string format = "0.##")
    {
        var (unit, end) = Math.Abs(value) switch { >= 1e9 => (1e9, "B"), >= 1e6 => (1e6, "M"), >= 1e3 => (1e3, "K"), _ => (1.0, "") };
        return (value / unit).ToString(format, CultureInfo.InvariantCulture) + end;
    }

    const GamePanel Fullscreen = GamePanel.PassiveTree | GamePanel.AtlasPassiveTree | GamePanel.EscapeMenu | GamePanel.Cosmetics,
        Large = GamePanel.MapDevice | GamePanel.CraftingBench | GamePanel.TradeMarket | GamePanel.VendorSell | GamePanel.PlayerTrade;

    /// <summary>One of the panels that cover the whole screen (<paramref name="fullscreen"/>) or its middle (<paramref name="large"/>).</summary>
    public static bool CoversScreen(GameController game, bool fullscreen = true, bool large = true) =>
        (game.Game.Screens.ActivePanels & ((fullscreen ? Fullscreen : 0) | (large ? Large : 0))) != 0;

    /// <summary>World positions to pixels on the screen.</summary>
    public static bool TryProjector(GameController game, Graphics graphics, out MapHackDraw.FrameProjector projector)
    {
        projector = default;
        if (game.Player is not { } player) return false;
        CameraState camera = game.Game.Camera.GetState();
        Vector2 screen = graphics.ScreenSize;
        if (screen.X <= 1f || screen.Y <= 1f) screen = new Vector2(camera.ViewportWidth, camera.ViewportHeight);
        projector = new MapHackDraw.FrameProjector(camera, screen.X, screen.Y, player.GridX, player.GridY,
            player.Position.X, player.Position.Y, player.Position.Z, largeMapMode: false, largeMapZoom: 1f);
        return projector.Valid;
    }

    /// <summary>The player's picture behind the panels beside the minimap.</summary>
    public const string PanelTexture = "preload-new.png";

    /// <summary>The game's item tooltip lies where the panels beside the minimap are: they would be drawn over it.</summary>
    public static bool IsTooltipOverPanels(GameController game)
    {
        const float Width = 250f, Height = 150f;
        Vector2 at = game.LeftPanel.StartDrawPoint;
        return game.TryGetItemTooltip(out Vector2 min, out Vector2 max) && max.X > at.X - Width && min.Y < at.Y + Height && max.Y > at.Y;
    }

    /// <summary>Lines that end at the panel's point, on one box; the panel's next drawing starts below.</summary>
    public static void DrawLines(Graphics graphics, PluginPanel panel, uint background, float scale, params ReadOnlySpan<(string Text, uint Color)> lines)
    {
        Vector2 at = panel.StartDrawPoint;
        float width = 0f, height = graphics.MeasureText("0", scale).Y;
        foreach (var (text, _) in lines) width = MathF.Max(width, graphics.MeasureText(text, scale).X);
        graphics.DrawBackground(PanelTexture, at - new Vector2(width + 10f, 0f), at + new Vector2(4f, height * lines.Length + 6f), background);
        for (int i = 0; i < lines.Length; i++) graphics.DrawText(lines[i].Text, at + new Vector2(0f, 3f + i * height), lines[i].Color, scale, FontAlign.Right);
        panel.StartDrawPoint = at + new Vector2(0f, height * lines.Length + 10f);
    }
}
