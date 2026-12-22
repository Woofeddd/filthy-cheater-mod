using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class AdvancedUberLabLayoutSettings : ISettings
{
    [Menu("迷宫类型")]
    public ListNode LabType { get; set; } = new("uber", "normal", "cruel", "merciless", "uber") { DisplayNames = ["普通迷宫", "残酷迷宫", "无情迷宫", "终极迷宫"] };
    [Menu("自动识别迷宫类型", "进入迷宫时自动选择其类型。")]
    public ToggleNode AutoLabDetection { get; set; } = new(true);
    [Menu("X 坐标")]
    public RangeNode<float> X { get; set; } = new(500f, 0f, 2000f);
    [Menu("Y 坐标")]
    public RangeNode<float> Y { get; set; } = new(0f, 0f, 2000f);
    [Menu("不透明度")]
    public RangeNode<float> Transparency { get; set; } = new(255f, 0f, 255f);
    [Menu("大小")]
    public RangeNode<float> Size { get; set; } = new(100f, 10f, 300f);
    [Menu("切换显示")]
    public HotkeyNode ToggleDraw { get; set; } = new("Delete");
    [Menu("强制重新加载", "原版使用 Insert 键，但该键会打开 LECE 的菜单。")]
    public HotkeyNode Reload { get; set; } = new("None");
    [Menu("显示布局图")]
    public ToggleNode ShowImage { get; set; } = new(false);
    public ToggleNode Enable { get; set; } = new(true);
}

/// <summary>The day's Labyrinth: rooms, ways, Izaro, keys, doors and secret passages. The original loads poelab.com's picture,
/// which shows the official servers' Labyrinth; this one draws the layout of the server you play on.</summary>
internal sealed class AdvancedUberLabLayout : BaseSettingsPlugin<AdvancedUberLabLayoutSettings>
{
    public override bool WantsEntitySnapshots => false;

    const float Width = 841f, Height = 270f, Margin = 45f, Top = 40f;
    static readonly (string Secret, string Text)[] Names =
    [
        ("gold_key", "黄金钥匙"), ("gold_door", "黄金门"), ("gold_door_modal", "黄金门"), ("silver_key", "白银钥匙"),
        ("silver_door", "白银门"), ("trinket", "饰品"), ("secret_passage", "秘密通道"), ("secret_minotaur", "阿格斯"),
        ("secret_gauntlet", "陷阱挑战"), ("secret_hidden", "隐藏宝箱"), ("secret_puzzle", "谜题"), ("secret_payload", "护送"),
    ];

    public AdvancedUberLabLayout()
    {
        Name = "高级迷宫布局";
        Description = "显示你所玩游戏服务器当天的迷宫布局。在迷宫及其广场中会自动显示；按快捷键可在任意位置显示。";
    }

    public override void OnLoad()
    {
        Settings.ToggleDraw.OnPressed += () => Settings.ShowImage.Value = !Settings.ShowImage;
        Settings.Reload.OnPressed += GameController.Server.ForgetLabyrinth;
        Settings.LabType.OnValueChanged += ChooseType;
        ChooseType();
    }

    void ChooseType() => GameController.Server.LabyrinthDifficulty = Settings.LabType.Index + 1;

    public override void AreaChange(AreaInfo area)
    {
        if (Settings.AutoLabDetection && Difficulty(area.AreaId) is int difficulty) Settings.LabType.Value = Settings.LabType.Values[difficulty - 1];
    }

    internal static int? Difficulty(string areaId) =>
        !areaId.Contains("_Labyrinth", StringComparison.Ordinal) ? null : areaId[0] switch { '1' => 1, '2' => 2, '3' => 3, 'E' => 4, _ => null };

    bool Wanted => Settings.ShowImage || (GameController.Area is { } area && Difficulty(area.AreaId) is not null);

    public override void Tick()
    {
        if (Wanted) GameController.Server.Want(ServerTopic.Labyrinth);
    }

    public override void Render()
    {
        const GamePanel Sides = GamePanel.LeftSide | GamePanel.RightSide | GamePanel.Inventory | GamePanel.Stash;
        if (!Wanted || (GameController.Game.Screens.ActivePanels & Sides) != 0) return;
        byte alpha = (byte)Settings.Transparency;
        float size = Settings.Size / 100f;
        var min = new Vector2(Settings.X, Settings.Y);
        Vector2 max = min + new Vector2(Width, Height) * size;
        uint white = OverlayColors.Rgba(255, 255, 255, alpha);
        Graphics.DrawBox(min, max, OverlayColors.Rgba(12, 12, 14, alpha));
        float scale = Graphics.Scale(15);
        TimeSpan reset = DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow;
        Graphics.DrawText("距重置：" + reset.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture), min + new Vector2(10f, 5f), white, scale);
        string labName = Settings.LabType.DisplayNames is { } labNames && Settings.LabType.Index >= 0 ? labNames[Settings.LabType.Index] : Settings.LabType.Value;
        Graphics.DrawText($"{DateTime.UtcNow:yyyy-MM-dd}_{labName}", new Vector2(max.X - 10f, min.Y + 5f), white, scale, FontAlign.Right);
        if (GameController.Server.Labyrinth is not { Rooms.Count: > 0 } layout || layout.Difficulty != Settings.LabType.Index + 1)
        {
            Graphics.DrawText("正在等待服务器发送布局", (min + max) / 2f, white, scale, FontAlign.Center);
            return;
        }

        Vector2[] places = Place(layout.Rooms);
        for (int i = 0; i < places.Length; i++) places[i] = min + (new Vector2(Margin, Top) + places[i] * new Vector2(Width - 2 * Margin, Height - Top - Margin)) * size;
        uint line = OverlayColors.Rgba(150, 140, 110, alpha), secret = OverlayColors.Rgba(90, 200, 90, alpha);
        for (int i = 0; i < places.Length; i++)
        {
            foreach (int to in layout.Rooms[i].Links.Where(l => l > i && l < places.Length))
            {
                bool passage = layout.Rooms[i].Secrets.Contains("secret_passage") && layout.Rooms[to].Secrets.Contains("secret_passage");
                Graphics.DrawLine(places[i], places[to], 2f, passage ? secret : line);
            }
        }
        float small = Graphics.Scale(Math.Max(8, (int)(11 * size)));
        for (int i = 0; i < places.Length; i++)
        {
            LabyrinthRoom room = layout.Rooms[i];
            bool here = GameController.Area?.AreaId == room.Area;
            uint color = here ? OverlayColors.Rgba(80, 255, 120, alpha) : room.Izaro > 0 ? OverlayColors.Rgba(220, 60, 50, alpha) : OverlayColors.Rgba(190, 165, 100, alpha);
            Graphics.DrawCircle(places[i], (room.Izaro > 0 ? 9f : 7f) * size, color, filled: true);
            if (here) Graphics.DrawCircle(places[i], 13f * size, color, thickness: 2f);
            float y = places[i].Y + 10f * size;
            foreach (string text in Texts(room))
            {
                y += Graphics.DrawText(text, new Vector2(places[i].X, y), text == room.Name ? white : OverlayColors.Rgba(235, 200, 90, alpha), small, FontAlign.Center).Y;
            }
        }
    }

    internal static IEnumerable<string> Texts(LabyrinthRoom room)
    {
        if (room.Izaro > 0) yield return $"伊泽洛 {room.Izaro}";
        if (room.Name.Length > 0) yield return room.Name;
        foreach (string s in room.Secrets)
        {
            if (Array.Find(Names, n => n.Secret == s).Text is { } name) yield return name;
        }
    }

    /// <summary>Each room's place in a box of 1 x 1; the sections follow each other.</summary>
    internal static Vector2[] Place(IReadOnlyList<LabyrinthRoom> rooms)
    {
        var places = new Vector2[rooms.Count];
        float from = 0f;
        foreach (int section in rooms.Select(r => r.Section).Distinct().Order())
        {
            int[] mine = [.. Enumerable.Range(0, rooms.Count).Where(i => rooms[i].Section == section)];
            float left = mine.Min(i => rooms[i].X), right = mine.Max(i => rooms[i].X);
            foreach (int i in mine) places[i] = new Vector2(from + rooms[i].X - left, rooms[i].Y);
            from += right - left + 1f;
        }
        float width = MathF.Max(1f, from - 1f), top = places.Min(p => p.Y), height = places.Max(p => p.Y) - top;
        for (int i = 0; i < places.Length; i++) places[i] = new Vector2(places[i].X / width, height > 0f ? (places[i].Y - top) / height : 0.5f);
        return places;
    }
}
