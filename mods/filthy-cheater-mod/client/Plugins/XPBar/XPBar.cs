using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class XPBarSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>Level and percent to the next one, on the game's experience bar.</summary>
internal sealed class XPBar : BaseSettingsPlugin<XPBarSettings>
{
    public override bool WantsEntitySnapshots => false;

    public XPBar()
    {
        Name = "经验条";
        Description = "在屏幕底部以文字显示等级和经验条百分比。";
    }

    public override void Render()
    {
        if (GameController.Game.Player.GetIdentity() is not { } me) return;
        string text = Text(me.Level, me.Experience);
        Vector2 size = Graphics.MeasureText(text), screen = Graphics.ScreenSize;
        var center = new Vector2(screen.X / 2f, screen.Y - 15f);
        Vector2 half = size / 2f + new Vector2(5f, 0f);
        Graphics.DrawBox(center - half, center + half, OverlayColors.Rgba(0, 0, 0));
        Graphics.DrawText(text, center - new Vector2(0f, size.Y / 2f), Hud.White, align: FontAlign.Center);
    }

    internal static string Text(int level, uint experience)
    {
        double from = ExperienceTable.At(level), to = ExperienceTable.At(level + 1);
        double percent = to > from ? (experience - from) / (to - from) * 100 : 0;
        return $"{level}: {Math.Round(percent, 3).ToString(CultureInfo.InvariantCulture)}%";
    }
}
