using System.Numerics;

namespace HelloPlugin;

public sealed class HelloSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);

    [Menu("Range (cells)", "Only chests this near.")]
    public RangeNode<int> Range { get; set; } = new(100, 10, 300);

    public ColorNode Color { get; set; } = new(255, 200, 60);

    [Menu("Say hello")]
    public HotkeyNode HelloKey { get; set; } = new("F8");
}

/// <summary>Circles the unopened chests near you.</summary>
public sealed class HelloPlugin : BaseSettingsPlugin<HelloSettings>
{
    public override void Tick()
    {
        if (Settings.HelloKey.PressedOnce()) LogMessage($"Hello, {GameController.Entities.Count} entities here");
    }

    public override void Render()
    {
        EntityListWrapper entities = GameController.EntityListWrapper;
        foreach (WorldEntitySnapshot chest in entities.Entities)
        {
            if ((chest.Kind & (WorldEntityKind.Chest | WorldEntityKind.Opened)) != WorldEntityKind.Chest) continue;
            if (entities.Distance(chest) > Settings.Range) continue;
            if (!GameController.Game.Camera.TryWorldToScreen(chest.Position, out float x, out float y)) continue;
            Graphics.DrawCircle(new Vector2(x, y), 14f, Settings.Color, thickness: 2f);
        }
    }
}
