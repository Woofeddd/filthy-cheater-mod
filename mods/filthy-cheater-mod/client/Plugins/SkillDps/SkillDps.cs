using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class SkillDpsSettings : ISettings
{
    [Menu("Font Size")]
    public RangeNode<int> FontSize { get; set; } = new(15, 1, 50);
    [Menu("Font Color")]
    public ColorNode FontColor { get; set; } = new(216, 216, 216);
    [Menu("Background Color")]
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0);
    [Menu("Border Color")]
    public ColorNode BorderColor { get; set; } = new(146, 107, 43);
    public RangeNode<int> UpdateInterval { get; set; } = new(1000, 100, 3000);
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>The character panel's damage of each skill, over its place on the skill bar.</summary>
internal sealed class SkillDps : BaseSettingsPlugin<SkillDpsSettings>
{
    const float BoxHeight = 15f;
    (string Text, Vector2 Min, Vector2 Max)[] _boxes = [];
    long _next;

    public SkillDps()
    {
        Name = "Skill DPS";
        Description = "Damage over each skill on the bar, as the character panel shows it (from the mod's server half).";
    }

    public override void Tick()
    {
        GameController.Server.Want(ServerTopic.SkillDps);
        long now = Environment.TickCount64;
        if (now < _next) return;
        _next = now + Settings.UpdateInterval;
        _boxes = [];
        // The names of the game's own HUD.ui.
        if (GameController.Server.SkillDps.Count == 0 || GameController.Game.Screens.GetPanelControl(GamePanel.Hud) is not { } hud
            || hud.Find("skills_bar") is not { Visible: true } bar) return;
        IReadOnlyList<IUiControl> slots = bar.GetChildren();
        var boxes = new List<(string, Vector2, Vector2)>();
        foreach (SkillDpsLine skill in GameController.Server.SkillDps)
        {
            float value = Value(skill);
            if (value <= 0f || skill.Slot >= slots.Count || !slots[skill.Slot].Visible) continue;
            if (!GameController.TryGetScreenRect(slots[skill.Slot].Rect, out Vector2 min, out Vector2 max)) continue;
            boxes.Add((ToKmb(value), new Vector2(min.X, min.Y - 2f - BoxHeight), new Vector2(max.X, min.Y - 2f)));
        }
        _boxes = [.. boxes];
    }

    internal static float Value(SkillDpsLine s) => s.ShowPerUse && s.PerUse > 0f ? s.PerUse
        : s.Dps > 0f ? s.Dps : s.UsesPerSecond > 0f ? s.UsesPerSecond : s.PerUse > 0f ? s.PerUse : s.FireDot;

    static string ToKmb(float value) => Hud.ToShorten(value, value >= 1e9f ? "0.###" : value >= 1e3f ? "0.##" : "0.#");

    public override void Render()
    {
        float scale = Graphics.Scale(Settings.FontSize);
        bool tooltip = GameController.TryGetItemTooltip(out Vector2 tipMin, out Vector2 tipMax);
        foreach (var (text, min, max) in _boxes)
        {
            if (tooltip && min.X < tipMax.X && max.X > tipMin.X && min.Y < tipMax.Y && max.Y > tipMin.Y) continue;
            Graphics.DrawBox(min, max, Settings.BackgroundColor);
            Graphics.DrawFrame(min, max, Settings.BorderColor);
            Graphics.DrawText(text, new Vector2((min.X + max.X) / 2f, (min.Y + max.Y - Settings.FontSize) / 2f), Settings.FontColor, scale, FontAlign.Center);
        }
    }
}
