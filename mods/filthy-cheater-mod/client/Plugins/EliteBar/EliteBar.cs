using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class EliteBarSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("生命条间距")]
    public RangeNode<int> Space { get; set; } = new(20, -100, 100);
    [Menu("X")]
    public RangeNode<int> X { get; set; } = new(60, 0, 3000);
    [Menu("Y")]
    public RangeNode<int> Y { get; set; } = new(100, 0, 3000);
    [Menu("宽度")]
    public RangeNode<int> Width { get; set; } = new(100, 1, 1000);
    [Menu("高度")]
    public RangeNode<int> Height { get; set; } = new(20, 1, 200);
    [Menu("边框颜色")]
    public ColorNode BorderColor { get; set; } = new(0, 0, 0);
    [Menu("刷新")]
    public ButtonNode RefreshEntities { get; set; } = new();
    [Menu("文字 X 偏移")]
    public RangeNode<int> StartTextX { get; set; } = new(0, -50, 350);
    [Menu("文字 Y 偏移")]
    public RangeNode<int> StartTextY { get; set; } = new(0, -50, 350);
    [Menu("普通怪物颜色")]
    public ColorNode NormalMonster { get; set; } = new(255, 0, 0);
    [Menu("魔法怪物颜色")]
    public ColorNode MagicMonster { get; set; } = new(0, 0, 205);
    [Menu("稀有怪物颜色")]
    public ColorNode RareMonster { get; set; } = new(255, 255, 0);
    [Menu("传奇怪物颜色")]
    public ColorNode UniqueMonster { get; set; } = new(255, 165, 0);
    [Menu("显示普通怪物")]
    public ToggleNode ShowWhite { get; set; } = new(false);
    [Menu("显示魔法怪物")]
    public ToggleNode ShowMagic { get; set; } = new(false);
    [Menu("显示稀有怪物")]
    public ToggleNode ShowRare { get; set; } = new(true);
    [Menu("显示传奇怪物")]
    public ToggleNode ShowUnique { get; set; } = new(true);
    [Menu("文字颜色")]
    public ColorNode TextColor { get; set; } = new(255, 255, 255);
    [Menu("使用 ImGui 绘制", "以 ImGui 进度条绘制生命条。")]
    public ToggleNode UseImguiForDraw { get; set; } = new(false);
    [Menu("ImGui 背景颜色")]
    public ColorNode ImguiDrawBg { get; set; } = new(0, 0, 0);
}

/// <summary>A life bar for every elite around, one below the other, with its direction and distance.</summary>
internal sealed class EliteBar : BaseSettingsPlugin<EliteBarSettings>
{
    static readonly string[] Ignored = ["VaalSaucerTurret", "AvariusCasticusStatue"];
    static readonly NumberFormatInfo Grouped = new() { NumberGroupSeparator = " " };
    readonly SortedDictionary<uint, (string Name, long Life, float Percent, uint Color, float X, float Y, float Distance)> _bars = [];
    uint _version;

    public EliteBar()
    {
        Name = "精英列表";
        Description = "在 X / Y 处以生命条、方向和距离（格）显示周围的稀有与传奇敌人。";
    }

    public override void OnLoad() => Settings.RefreshEntities.OnPressed += () => _version = 0;

    public override void Tick()
    {
        EntityListWrapper entities = GameController.EntityListWrapper;
        if (_version == entities.EntitiesVersion || GameController.Player is not { } player) return;
        _version = entities.EntitiesVersion;
        _bars.Clear();
        foreach (WorldEntitySnapshot e in entities.Enemies(float.MaxValue))
        {
            var (show, color) = e.Rarity switch
            {
                ItemRarity.Normal => (Settings.ShowWhite.Value, Settings.NormalMonster.Value),
                ItemRarity.Magic => (Settings.ShowMagic.Value, Settings.MagicMonster.Value),
                ItemRarity.Rare => (Settings.ShowRare.Value, Settings.RareMonster.Value),
                ItemRarity.Unique => (Settings.ShowUnique.Value, Settings.UniqueMonster.Value),
                _ => (false, 0u),
            };
            if (!show || Ignored.Any(e.MetadataPath.Contains)) continue;
            LifePoolSnapshot? shield = GameController.Game.World.GetEntityLifePools(e.EntityId)?.EnergyShield;
            long life = e.Hp + (shield?.Current ?? 0), max = e.MaxHp + (shield?.Maximum ?? 0);
            _bars[e.EntityId] = (entities.GetName(e), life, max > 0 ? Math.Clamp(life / (float)max, 0f, 1f) : 0f, color,
                e.GridX - player.GridX, e.GridY - player.GridY, entities.Distance(e));
        }
    }

    public override void Render()
    {
        int index = 0;
        foreach (var (name, life, percent, color, x, y, distance) in _bars.Values)
        {
            var min = new Vector2(Settings.X, Settings.Y + Settings.Space * index);
            var size = new Vector2(Settings.Width, Settings.Height);
            string text = $"{name} => {life.ToString("#,0", Grouped)} | {(percent * 100f).ToString("0.##", CultureInfo.InvariantCulture)}%";
            if (Settings.UseImguiForDraw) DrawImgui(index, min, size, percent, color, text);
            else
            {
                Graphics.DrawBackground("healthbar_bg.png", min, min + size, OverlayColors.Rgba(0, 0, 0));
                Graphics.DrawBackground("healthbar.png", min, min + size with { X = size.X * percent }, color);
                Graphics.DrawFrame(min - Vector2.One, min + size + Vector2.One, Settings.BorderColor);
                Graphics.DrawText(text, min + new Vector2(Settings.StartTextX, Settings.StartTextY), Settings.TextColor);
            }
            Graphics.DrawDirection(min - new Vector2(size.Y + 5f, 0f), size.Y, new Vector2(x, y), Hud.White);
            Graphics.DrawText($"{MathF.Floor(distance):0}", min + new Vector2(-size.Y - 10f, Settings.StartTextY), Settings.TextColor, align: FontAlign.Right);
            index++;
        }
    }

    void DrawImgui(int index, Vector2 min, Vector2 size, float percent, uint color, string text)
    {
        IOverlayDraw ui = Graphics.LowLevel;
        ui.SetNextWindowPos(min.X, min.Y, OverlayCond.Always);
        ui.SetNextWindowSize(size.X, size.Y, OverlayCond.Always);
        ui.PushStyleVar(OverlayStyleVar.WindowPadding, 0f, 0f);
        ui.BeginWindow($"##Progress bar{index}", OverlayWindowFlags.HudStrip);
        ui.PushStyleColor(OverlayStyleColor.PlotHistogram, color);
        ui.PushStyleColor(OverlayStyleColor.Text, Settings.TextColor);
        ui.PushStyleColor(OverlayStyleColor.FrameBg, Settings.ImguiDrawBg);
        ui.ProgressBar(percent, size.X, size.Y, text);
        ui.PopStyleColor(3);
        ui.EndWindow();
        ui.PopStyleVar();
    }
}
