using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal enum IconShape { Circle, Square, Diamond, Triangle, Hexagon, Star }

internal enum IconPriority { Low, Medium, High, VeryHigh, Critical }

/// <summary>What the map shows for an entity; built by IconsBuilder, drawn by MinimapIcons.</summary>
internal sealed class BaseIcon(WorldEntitySnapshot entity)
{
    public const int SpriteColumns = 7, SpriteRows = 8;

    /// <summary>As last seen; stays when the entity is out of sight.</summary>
    public WorldEntitySnapshot Entity { get; set; } = entity;

    /// <summary>Id in the game's MinimapIcons table: its picture is drawn, with <see cref="Tint"/>. Without one: Shape and Color.</summary>
    public string? GameIcon { get; set; }
    public uint Tint { get; set; } = Hud.White;

    /// <summary>Cell (from 1) of the player's "sprites.png", drawn in <see cref="Color"/> before all else; 0: none.</summary>
    public int Sprite { get; set; }

    public IconShape Shape { get; set; }
    public uint Color { get; set; } = Hud.White;
    public float Size { get; set; } = 10f;
    public string Text { get; set; } = string.Empty;
    public IconPriority Priority { get; set; } = IconPriority.Medium;

    /// <summary>The game has an icon of its own for it: MinimapIcons leaves it to the game.</summary>
    public bool HasIngameIcon { get; set; }

    public Func<WorldEntitySnapshot, bool> Show { get; set; } = _ => true;

    /// <summary>A monster that is there but not yet visible: gets a dot on its icon.</summary>
    public Func<bool> Hidden { get; set; } = () => false;

    /// <summary>False: this icon has none, or the player has no such file.</summary>
    public bool TryDrawSprite(Graphics graphics, Vector2 at)
    {
        if (Sprite <= 0) return false;
        Vector2 half = new(Size / 2f), cell = new((Sprite - 1) % SpriteColumns, (Sprite - 1) / SpriteColumns), all = new(SpriteColumns, SpriteRows);
        return graphics.TryDrawTexture("sprites.png", at - half, at + half, cell / all, (cell + Vector2.One) / all, Color);
    }

    public static void Draw(Graphics graphics, IconShape shape, Vector2 at, float size, uint color)
    {
        DrawShape(graphics, shape, at, size / 2f + 1f, OverlayColors.Rgba(0, 0, 0, 220));
        DrawShape(graphics, shape, at, size / 2f, color);
    }

    static void DrawShape(Graphics graphics, IconShape shape, Vector2 at, float r, uint color)
    {
        if (shape == IconShape.Circle)
        {
            graphics.DrawCircle(at, r, color, filled: true);
            return;
        }
        var (count, turn) = shape switch
        {
            IconShape.Square => (4, MathF.PI / 4f),
            IconShape.Diamond => (4, 0f),
            IconShape.Triangle => (3, -MathF.PI / 2f),
            IconShape.Star => (10, -MathF.PI / 2f),
            _ => (6, 0f),
        };
        Span<Vector2> points = stackalloc Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float angle = turn + i * MathF.Tau / count, length = shape == IconShape.Star && i % 2 == 1 ? r * 0.45f : r;
            points[i] = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * length;
        }
        if (shape != IconShape.Star)
        {
            graphics.DrawPolygon(points, color);
            return;
        }
        // A star has dents, which DrawPolygon cannot: its points as triangles around a pentagon.
        for (int i = 0; i < 10; i += 2) graphics.DrawTriangle(points[(i + 9) % 10], points[i], points[i + 1], color);
        graphics.DrawPolygon([points[1], points[3], points[5], points[7], points[9]], color);
    }
}
