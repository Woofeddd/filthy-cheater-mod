using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class MiscInformationSettings : ISettings
{
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0);
    public ColorNode AreaTextColor { get; set; } = new(140, 200, 255);
    public ColorNode XphTextColor { get; set; } = new(220, 190, 130);
    public ColorNode TimeLeftColor { get; set; } = new(220, 190, 130);
    public ColorNode FpsTextColor { get; set; } = new(220, 190, 130);
    public ColorNode TimerTextColor { get; set; } = new(220, 190, 130);
    [Menu("Toggle key", "F10 in ExileApi, which is Auto Keys' here.")]
    public HotkeyNode ToggleKey { get; set; } = new("");
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>Area, time in it, fps, ping and experience per hour with the level and party penalty.</summary>
internal sealed class MiscInformation : BaseSettingsPlugin<MiscInformationSettings>
{
    // Areas above level 70 count as less for experience.
    static readonly double[] EffectiveFrom71 = [70.94, 71.82, 72.64, 73.4, 74.1, 74.74, 75.32, 75.84, 76.3, 76.7, 77.04, 77.32, 77.54, 77.7, 77.85, 77.99];
    TimeCache<string[]>? _lines;
    long _areaSince, _startedAt;
    string? _character;
    uint _startXp;

    public MiscInformation()
    {
        Description = "Left of the minimap: area, time, fps, ping, experience per hour. Hidden while the inventory is open.";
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
        if (me.Level >= ExperienceTable.MaxLevel) return [clock, "--h--m--s", "0.00 xp/h", ""];
        double got = me.Experience - _startXp, rate = got / Math.Max(1.0 / 3600, (Environment.TickCount64 - _startedAt) / 3_600_000.0);
        double next = ExperienceTable.At(me.Level + 1), left = next - me.Experience;
        var toLevel = TimeSpan.FromHours(Math.Min(9999, left / Math.Max(rate, 1)));
        string timeLeft = rate > 1 ? $"{(int)toLevel.TotalHours}h {toLevel.Minutes:00}m {toLevel.Seconds:00}s to level up" : "-h -m -s  to level up";
        double penalty = LevelPenalty(me.Level, GameController.Area?.AreaLevel ?? me.Level) * PartyPenalty(me.Level, GameController.Server.OtherLevels);
        double percent = got / Math.Max(1, next - ExperienceTable.At(me.Level));
        return
        [
            clock, timeLeft, $"{Hud.ToShorten(rate, "0.00")} xp/h  *{(penalty * 100).ToString("0", CultureInfo.InvariantCulture)}%",
            $"Got: {Hud.ToShorten(got, "0.00")} ({(percent * 100).ToString("0.000", CultureInfo.InvariantCulture)}%)  Left: {Hud.ToShorten(left, "0.00")}",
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
            (lines[0], Settings.TimerTextColor), ($"fps:({Graphics.LowLevel.State.Fps:0})", Settings.FpsTextColor),
            ($"ping:({(ping is null ? "-" : ping)})", Settings.FpsTextColor),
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
