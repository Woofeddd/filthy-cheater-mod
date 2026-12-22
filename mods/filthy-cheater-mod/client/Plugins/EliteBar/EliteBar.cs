using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class EliteBarSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("Space between bar")]
    public RangeNode<int> Space { get; set; } = new(20, -100, 100);
    [Menu("X")]
    public RangeNode<int> X { get; set; } = new(60, 0, 3000);
    [Menu("Y")]
    public RangeNode<int> Y { get; set; } = new(100, 0, 3000);
    [Menu("Width")]
    public RangeNode<int> Width { get; set; } = new(100, 1, 1000);
    [Menu("Height")]
    public RangeNode<int> Height { get; set; } = new(20, 1, 200);
    [Menu("Border color")]
    public ColorNode BorderColor { get; set; } = new(0, 0, 0);
    [Menu("Refresh")]
    public ButtonNode RefreshEntities { get; set; } = new();
    [Menu("Offset X for text")]
    public RangeNode<int> StartTextX { get; set; } = new(0, -50, 350);
    [Menu("Offset Y for text")]
    public RangeNode<int> StartTextY { get; set; } = new(0, -50, 350);
    [Menu("Normal monster color")]
    public ColorNode NormalMonster { get; set; } = new(255, 0, 0);
    [Menu("Magic monster color")]
    public ColorNode MagicMonster { get; set; } = new(0, 0, 205);
    [Menu("Rare monster color")]
    public ColorNode RareMonster { get; set; } = new(255, 255, 0);
    [Menu("Unique monster color")]
    public ColorNode UniqueMonster { get; set; } = new(255, 165, 0);
    [Menu("Show normal monster")]
    public ToggleNode ShowWhite { get; set; } = new(false);
    [Menu("Show magic monster")]
    public ToggleNode ShowMagic { get; set; } = new(false);
    [Menu("Show rare monster")]
    public ToggleNode ShowRare { get; set; } = new(true);
    [Menu("Show unique monster")]
    public ToggleNode ShowUnique { get; set; } = new(true);
    [Menu("Text Color")]
    public ColorNode TextColor { get; set; } = new(255, 255, 255);
    [Menu("Use imgui for draw", "The bars as ImGui progress bars.")]
    public ToggleNode UseImguiForDraw { get; set; } = new(false);
    [Menu("BG for imgui")]
    public ColorNode ImguiDrawBg { get; set; } = new(0, 0, 0);
}

/// <summary>A life bar for every elite around, one below the other, with its direction and distance.</summary>
internal sealed class EliteBar : BaseSettingsPlugin<EliteBarSettings>
{
    static readonly string[] Ignored = ["VaalSaucerTurret", "AvariusCasticusStatue"];
    static readonly NumberFormatInfo Grouped = new() { NumberGroupSeparator = " " };
    readonly SortedDictionary<uint, (string Name, long Life, float Percent, uint Color, float X, float Y, float Distance)> _bars = [];
    uint _version;

    public EliteBar() => Description = "Life, direction and distance (in cells) of the rare and unique enemies around, at X / Y.";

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
