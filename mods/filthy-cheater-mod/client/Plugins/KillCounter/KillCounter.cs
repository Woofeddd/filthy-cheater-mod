using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class KillCounterSettings : ISettings
{
    public ToggleNode ShowInTown { get; set; } = new(false);
    public ToggleNode ShowDetail { get; set; } = new(true);
    public ColorNode TextColor { get; set; } = new(220, 190, 130);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0);
    public RangeNode<int> LabelTextSize { get; set; } = new(16, 10, 20);
    public RangeNode<int> KillsTextSize { get; set; } = new(16, 10, 20);
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>Dead enemies of the area by rarity, and of the session.</summary>
internal sealed class KillCounter : BaseSettingsPlugin<KillCounterSettings>
{
    const int F10 = 0x79;
    static readonly ItemRarity[] Rarities = [ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare, ItemRarity.Unique];
    readonly HashSet<uint> _counted = [];
    readonly int[] _byRarity = new int[Rarities.Length];
    int _kills, _before;
    uint _version;

    public KillCounter()
    {
        Description = "Left of the minimap: kills by rarity, in the area and (in the session). Hidden while F10 is held.";
        Order = -10;
    }

    public override void AreaChange(AreaInfo area)
    {
        _before += _kills;
        _kills = 0;
        _counted.Clear();
        Array.Clear(_byRarity);
    }

    public override void Tick()
    {
        EntityListWrapper entities = GameController.EntityListWrapper;
        if (_version == entities.EntitiesVersion) return;
        _version = entities.EntitiesVersion;
        foreach (WorldEntitySnapshot e in entities.Enemies(float.MaxValue, dead: true))
        {
            int rarity = Array.IndexOf(Rarities, e.Rarity);
            if (rarity < 0 || e.MaxHp <= 0 || (e.IsAlive && e.Hp > 0) || !_counted.Add(e.EntityId)) continue;
            _byRarity[rarity]++;
            _kills++;
        }
    }

    public override void Render()
    {
        if ((!Settings.ShowInTown && !GameController.InCombatArea) || GameController.Game.Input.IsKeyDown(F10) || Hud.IsTooltipOverPanels(GameController)) return;
        PluginPanel panel = GameController.LeftPanel;
        Vector2 at = panel.StartDrawPoint;
        float counts = Graphics.Scale(Settings.KillsTextSize), label = Graphics.Scale(Settings.LabelTextSize);
        string text = $"kills: {_kills} ({_before + _kills})";
        Vector2 size = Graphics.MeasureText(text, label);
        float width = size.X, detail = 0f;
        if (Settings.ShowDetail)
        {
            detail = Graphics.MeasureText("0", counts).Y;
            width = MathF.Max(width, _byRarity.Sum(n => Graphics.MeasureText($"{n}", counts).X + 15f));
        }
        float height = size.Y + detail + 10f;
        Graphics.DrawBackground(Hud.PanelTexture, at - new Vector2(width + 10f, 0f), at + new Vector2(4f, height), Settings.BackgroundColor);
        if (Settings.ShowDetail)
        {
            float x = at.X;
            for (int i = 0; i < Rarities.Length; i++)
            {
                x -= 15f + Graphics.DrawText($"{_byRarity[i]}", new Vector2(x, at.Y + 5f), Hud.RarityColor(Rarities[i]), counts, FontAlign.Right).X;
            }
        }
        Graphics.DrawText(text, at + new Vector2(0f, 5f + detail), Settings.TextColor, label, FontAlign.Right);
        panel.StartDrawPoint = at + new Vector2(0f, height + 5f);
    }
}
