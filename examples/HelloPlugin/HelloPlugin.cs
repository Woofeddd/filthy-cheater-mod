using System.Numerics;

namespace HelloPlugin;

public sealed class HelloSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);

    [Menu("范围（格）", "只显示这个距离内的宝箱。")]
    public RangeNode<int> Range { get; set; } = new(100, 10, 300);

    [Menu("颜色")]
    public ColorNode Color { get; set; } = new(255, 200, 60);

    [Menu("打个招呼")]
    public HotkeyNode HelloKey { get; set; } = new("F8");
}

/// <summary>圈出你附近尚未开启的宝箱。</summary>
public sealed class HelloPlugin : BaseSettingsPlugin<HelloSettings>
{
    public override void Tick()
    {
        if (Settings.HelloKey.PressedOnce()) LogMessage($"你好，这里有 {GameController.Entities.Count} 个实体");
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
