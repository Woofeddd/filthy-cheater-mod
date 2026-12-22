using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class DpsMeterSettings : ISettings
{
    public ToggleNode ShowInTown { get; set; } = new(false);
    public ColorNode DpsFontColor { get; set; } = new(220, 190, 130);
    public ColorNode PeakFontColor { get; set; } = new(220, 190, 130);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0);
    public ButtonNode ClearNode { get; set; } = new();
    [Menu("Show AOE")]
    public ToggleNode ShowAOE { get; set; } = new(true);
    public ToggleNode ShowCurrentHitDamage { get; set; } = new(true);
    [Menu("Has Culling Strike", "On: the life an enemy had left when it died does not count as damage.")]
    public ToggleNode HasCullingStrike { get; set; } = new(false);
    public RangeNode<int> UpdateTime { get; set; } = new(100, 50, 2000);
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>Life and energy shield the enemies lose: the hardest hit ("hit") and all of it ("aoe").</summary>
internal sealed class DPSMeter : BaseSettingsPlugin<DpsMeterSettings>
{
    readonly Dictionary<uint, long> _life = [];
    DamageMemory _memory = new();
    long _next, _around;

    public DPSMeter()
    {
        Description = "Left of the minimap: life the enemies lose, minions' damage included.";
        Order = -20;
    }

    public override void OnLoad() => Settings.ClearNode.OnPressed += Clear;

    public override void AreaChange(AreaInfo area) => Clear();

    void Clear()
    {
        _life.Clear();
        _memory = new DamageMemory();
    }

    public override void Tick()
    {
        long now = Environment.TickCount64;
        if (now < _next) return;
        _next = now + Settings.UpdateTime;
        long all = 0, single = 0;
        _around = 0;
        foreach (WorldEntitySnapshot e in GameController.EntityListWrapper.Enemies(float.MaxValue, dead: true))
        {
            bool alive = e.IsAlive && e.Hp > 0;
            if (!alive && Settings.HasCullingStrike)
            {
                _life.Remove(e.EntityId);
                continue;
            }
            long life = 0, max = e.MaxHp;
            if (alive)
            {
                LifePoolSnapshot? shield = GameController.Game.World.GetEntityLifePools(e.EntityId)?.EnergyShield;
                life = e.Hp + (shield?.Current ?? 0);
                max += shield?.Maximum ?? 0;
            }
            _around += life;
            // Regained life is no damage of the others' (the original subtracts it).
            long lost = _life.TryGetValue(e.EntityId, out long before) ? Math.Clamp(before - life, 0, Math.Max(max, before)) : 0;
            _life[e.EntityId] = life;
            all += lost;
            single = Math.Max(single, lost);
        }
        _memory.Add(now, all, single);
    }

    public override void Render()
    {
        if (!Settings.ShowInTown && !GameController.InCombatArea) return;
        var lines = new List<(string Name, long Value, uint Color)>();
        if (Settings.ShowCurrentHitDamage)
        {
            if (Settings.ShowAOE) lines.Add(("aoe hit", _memory.HitAll, Settings.DpsFontColor));
            lines.Add(("hit", _memory.HitSingle, Settings.DpsFontColor));
        }
        if (Settings.ShowAOE) lines.Add(("aoe dps", _memory.DpsAll, Settings.PeakFontColor));
        lines.Add(("dps", _memory.DpsSingle, Settings.PeakFontColor));
        if (Settings.ShowAOE) lines.Add(("max aoe dps", _memory.MaxAll, Settings.PeakFontColor));
        lines.Add(("max dps", _memory.MaxSingle, Settings.PeakFontColor));
        lines.Add(("hp", _around, Settings.PeakFontColor));

        Vector2 at = GameController.LeftPanel.StartDrawPoint, size = Graphics.MeasureText("1234567890 max aoe dps");
        float height = size.Y * lines.Count + 6f;
        Graphics.DrawBackground(Hud.PanelTexture, at - new Vector2(size.X + 10f, 0f), at + new Vector2(4f, height), Settings.BackgroundColor);
        for (int i = 0; i < lines.Count; i++)
        {
            Vector2 line = at + new Vector2(0f, 3f + i * size.Y);
            Graphics.DrawText($"{lines[i].Value}", line - new Vector2(size.X, 0f), lines[i].Color);
            Graphics.DrawText(lines[i].Name, line, lines[i].Color, align: FontAlign.Right);
        }
        GameController.LeftPanel.StartDrawPoint = at + new Vector2(0f, height + 5f);
    }
}

/// <summary>Damage of the last second, its peaks and the last hit.</summary>
internal sealed class DamageMemory
{
    readonly Queue<(long At, long All, long Single)> _hits = [];

    public long HitAll { get; private set; }
    public long HitSingle { get; private set; }
    public long DpsAll { get; private set; }
    public long DpsSingle { get; private set; }
    public long MaxAll { get; private set; }
    public long MaxSingle { get; private set; }

    public void Add(long now, long all, long single)
    {
        while (_hits.TryPeek(out var oldest) && now - oldest.At >= 1000) _hits.Dequeue();
        if (single > 0)
        {
            _hits.Enqueue((now, all, single));
            (HitAll, HitSingle) = (all, single);
        }
        DpsAll = _hits.Sum(h => h.All);
        DpsSingle = _hits.Sum(h => h.Single);
        MaxAll = Math.Max(MaxAll, DpsAll);
        MaxSingle = Math.Max(MaxSingle, DpsSingle);
    }
}
