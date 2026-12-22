using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class MiscInformationSettings : ISettings
{
    [Menu("背景颜色")]
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0);
    [Menu("区域文字颜色")]
    public ColorNode AreaTextColor { get; set; } = new(140, 200, 255);
    [Menu("每小时经验文字颜色")]
    public ColorNode XphTextColor { get; set; } = new(220, 190, 130);
    [Menu("升级剩余时间颜色")]
    public ColorNode TimeLeftColor { get; set; } = new(220, 190, 130);
    [Menu("帧率文字颜色")]
    public ColorNode FpsTextColor { get; set; } = new(220, 190, 130);
    [Menu("计时器文字颜色")]
    public ColorNode TimerTextColor { get; set; } = new(220, 190, 130);
    [Menu("切换键", "在 ExileApi 中为 F10；在本 mod 中该键属于自动按键。")]
    public HotkeyNode ToggleKey { get; set; } = new("");
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>Area, time in it, fps, ping and experience per hour with the level and party penalty.</summary>
internal sealed class MiscInformation : BaseSettingsPlugin<MiscInformationSettings>
{
    public override bool WantsEntitySnapshots => false;

    // Areas above level 70 count as less for experience.
    static readonly double[] EffectiveFrom71 = [70.94, 71.82, 72.64, 73.4, 74.1, 74.74, 75.32, 75.84, 76.3, 76.7, 77.04, 77.32, 77.54, 77.7, 77.85, 77.99];
    TimeCache<string[]>? _lines;
    long _areaSince, _startedAt;
    string? _character;
    uint _startXp;

    public MiscInformation()
    {
        Name = "杂项信息";
        Description = "小地图左侧：区域、时间、帧率、延迟、每小时经验。打开背包时隐藏。";
        Order = -50;
    }

    public override void OnLoad()
    {
        Settings.ToggleKey.OnPressed += () => Settings.Enable.Value = !Settings.Enable;
        _lines = new TimeCache<string[]>(ReadLines, 1000);
    }

    public override void AreaChange(AreaInfo area)
    {
        _areaSince = Environment.TickCount64;
        _lines?.ForceUpdate();
    }

    public override void Tick() => GameController.Server.Want(ServerTopic.Ping);

    /// <summary>Time in the area, time to level, rate, got and left.</summary>
    string[] ReadLines()
    {
        var time = TimeSpan.FromMilliseconds(Environment.TickCount64 - _areaSince);
        string clock = time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture);
        if (GameController.Game.Player.GetIdentity() is not { } me) return [clock, "", "", ""];
        if (_character != me.CharacterName || me.Experience < _startXp)
        {
            (_character, _startXp, _startedAt) = (me.CharacterName, me.Experience, Environment.TickCount64);
        }
        if (me.Level >= ExperienceTable.MaxLevel) return [clock, "--时--分--秒", "0.00 经验/小时", ""];
        double got = me.Experience - _startXp, rate = got / Math.Max(1.0 / 3600, (Environment.TickCount64 - _startedAt) / 3_600_000.0);
        double next = ExperienceTable.At(me.Level + 1), left = next - me.Experience;
        var toLevel = TimeSpan.FromHours(Math.Min(9999, left / Math.Max(rate, 1)));
        string timeLeft = rate > 1 ? $"{(int)toLevel.TotalHours}时 {toLevel.Minutes:00}分 {toLevel.Seconds:00}秒后升级" : "-时 -分 -秒  后升级";
        double penalty = LevelPenalty(me.Level, GameController.Area?.AreaLevel ?? me.Level) * PartyPenalty(me.Level, GameController.Server.OtherLevels);
        double percent = got / Math.Max(1, next - ExperienceTable.At(me.Level));
        return
        [
            clock, timeLeft, $"{Hud.ToShorten(rate, "0.00")} 经验/小时  *{(penalty * 100).ToString("0", CultureInfo.InvariantCulture)}%",
            $"已获取：{Hud.ToShorten(got, "0.00")}（{(percent * 100).ToString("0.000", CultureInfo.InvariantCulture)}%）  剩余：{Hud.ToShorten(left, "0.00")}",
        ];
    }

    /// <summary>The share of experience a character gets in an area of another level.</summary>
    internal static double LevelPenalty(int character, int area)
    {
        double effective = area < 71 ? area : EffectiveFrom71[Math.Min(area - 71, EffectiveFrom71.Length - 1)];
        double difference = Math.Max(Math.Abs(character - effective) - (character / 16 + 3), 0);
        double share = Math.Pow((character + 5) / (character + 5 + Math.Pow(difference, 2.5)), 1.5);
        if (character >= 95) share /= 1 + 0.1 * (character - 94);
        return Math.Max(share, 0.01);
    }

    /// <summary>Experience is shared by level; 1 for equal levels.</summary>
    internal static double PartyPenalty(int character, IReadOnlyCollection<int> others)
    {
        double mine = Weight(character);
        return mine / (mine + others.Sum(Weight)) * (others.Count + 1);

        static double Weight(int level) => Math.Pow(level + 10, 2.71);
    }

    public override void Render()
    {
        if (GameController.Area is not { } area || _lines is null || (GameController.Game.Screens.ActivePanels & GamePanel.Inventory) != 0 || Hud.IsTooltipOverPanels(GameController)) return;
        string[] lines = _lines.Value;
        int? ping = GameController.Server.Ping;
        (string Text, uint Color)[] left =
        [
            (lines[0], Settings.TimerTextColor), ($"帧率：({Graphics.LowLevel.State.Fps:0})", Settings.FpsTextColor),
            ($"延迟：({(ping is null ? "-" : ping)})", Settings.FpsTextColor),
        ];
        (string Text, uint Color)[] right =
        [
            (area.AreaName, GameController.AreaColorName ?? Settings.AreaTextColor), (lines[1], Settings.TimeLeftColor), (lines[2], Settings.XphTextColor), (lines[3], Settings.XphTextColor),
        ];
        Vector2 at = GameController.LeftPanel.StartDrawPoint;
        float line = Graphics.MeasureText("0").Y;
        float width = right.Max(r => Graphics.MeasureText(r.Text).X) + left.Max(l => Graphics.MeasureText(l.Text).X) + 25f;
        Graphics.DrawBackground(Hud.PanelTexture, at - new Vector2(width + 10f, 2f), at + new Vector2(4f, line * 4f + 4f), Settings.BackgroundColor);
        for (int i = 0; i < left.Length; i++) Graphics.DrawText(left[i].Text, at + new Vector2(-width, i * line), left[i].Color);
        for (int i = 0; i < right.Length; i++) Graphics.DrawText(right[i].Text, at + new Vector2(0f, i * line), right[i].Color, align: FontAlign.Right);
        GameController.LeftPanel.StartDrawPoint = at + new Vector2(0f, line * 4f + 10f);
    }
}
