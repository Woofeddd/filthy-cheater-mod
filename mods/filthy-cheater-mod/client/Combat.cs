using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>
/// Combat and run overlays, outside town and hideout: life bars over rare and unique enemies, a list of the elites
/// near you, a DPS meter (life the enemies around you lose per second, your minions' damage included) and run info
/// (time in the area, kills, experience per hour).
/// </summary>
internal sealed class Combat : IDisposable
{
    const long SampleMs = 100;
    const float TrackCells = 150f; // enemies farther away are neither tracked for damage nor shown
    const int MaxBars = 40;
    static readonly string[] BarRarityKeys = ["magic", "rare", "unique"];
    static readonly ItemRarity[] BarRarities = [ItemRarity.Magic, ItemRarity.Rare, ItemRarity.Unique];

    sealed record Switches(bool HealthBars, bool EliteList, bool DpsMeter, bool RunInfo,
        ItemRarity BarRarity, int EliteMax, int PanelX, int PanelY)
    {
        public bool Any => HealthBars || EliteList || DpsMeter || RunInfo;
    }

    readonly record struct Elite(uint Id, string Name, ItemRarity Rarity, int Hp, int MaxHp, float Gx, float Gy, WorldPosition3D Pos, float Cells);

    static readonly uint ColText = OverlayColors.Rgba(235, 235, 240, 240);
    static readonly uint ColDim = OverlayColors.Rgba(170, 170, 180, 220);
    static readonly uint ColPanel = OverlayColors.Rgba(12, 14, 20, 170);
    static readonly uint ColBarBg = OverlayColors.Rgba(20, 20, 24, 210);
    static readonly uint ColLife = OverlayColors.Rgba(220, 40, 40, 240);
    static readonly uint ColRare = OverlayColors.Rgba(255, 224, 64, 255);
    static readonly uint ColUnique = OverlayColors.Rgba(255, 132, 34, 255);
    static readonly uint ColMagic = OverlayColors.Rgba(96, 174, 255, 242);

    readonly IClientContext _context;
    readonly IDisposable _renderer;
    readonly Dictionary<uint, bool> _hostile = [];
    readonly Dictionary<uint, string> _names = [];
    Dictionary<uint, int> _lastHp = [];
    volatile Switches _on;
    long _nextSample, _lastSettingsPoll;

    // Damage samples of the last second, for the DPS meter.
    readonly Queue<(long At, long Damage)> _window = new();
    long _windowSum, _dps, _peakDps, _areaDamage;

    // Run info.
    string _areaId = string.Empty, _areaName = string.Empty;
    long _areaSince = Environment.TickCount64, _kills;
    long _xpSince = Environment.TickCount64;
    uint _xpStart;
    bool _xpKnown;
    long _xpPerHour;

    Elite[] _elites = [];
    bool _active;

    public Combat(IClientContext context)
    {
        _context = context;
        _on = Read();
        context.Settings.Changed += OnSettingsChanged;
        _renderer = context.Game.Overlay.RegisterRenderer("filthy-cheater.combat", Draw, priority: 14, drawWhenHidden: true);
    }

    public void Dispose()
    {
        _context.Settings.Changed -= OnSettingsChanged;
        _renderer.Dispose();
    }

    void OnSettingsChanged() => _on = Read();

    /// <summary>The Combat &amp; Info tab of the Filthy Cheater menu.</summary>
    public void DrawSettings(IOverlayDraw ui)
    {
        Switches on = _on;
        Toggle("healthBars", "稀有与传奇敌人上方的生命条", on.HealthBars);
        Toggle("eliteList", "精英列表（附近的稀有与传奇敌人）", on.EliteList);
        Toggle("dpsMeter", "DPS 统计（敌人每秒损失的生命、峰值、总量）", on.DpsMeter);
        Toggle("runInfo", "刷图信息（区域、时间、击杀数、每小时经验）", on.RunInfo);
        ui.TextDisabled("在地图与区域中显示，城镇或藏身处不显示。");

        ui.SeparatorText("自定义");
        int rarityIdx = Math.Max(0, Array.IndexOf(BarRarities, on.BarRarity));
        ui.SetNextItemWidth(140f);
        if (ui.Combo("生命条起始稀有度", ref rarityIdx, ["魔法", "稀有", "传奇"])) Set("barRarity", BarRarityKeys[rarityIdx]);
        Slider("eliteMax", "精英列表长度", on.EliteMax, 1, 20);
        Slider("panelX", "面板 X 坐标", on.PanelX, 0, 3840);
        Slider("panelY", "面板 Y 坐标", on.PanelY, 0, 2160);
        if (on.DpsMeter || on.RunInfo)
        {
            ui.Text($"当前：DPS {Short(_dps)}，峰值 {Short(_peakDps)}，击杀 {_kills}，经验/小时 {Short(_xpPerHour)}");
        }

        void Toggle(string key, string label, bool value)
        {
            if (ui.Checkbox(label, ref value)) Set(key, value);
        }

        void Slider(string key, string label, int value, int min, int max)
        {
            ui.SetNextItemWidth(200f);
            if (ui.SliderInt(label, ref value, min, max)) Set(key, value);
        }

        void Set(string key, object value)
        {
            _context.Settings.SetRawValue(key, value);
            _on = Read();
        }
    }

    Switches Read()
    {
        IReadOnlyDictionary<string, object?> raw = _context.Settings.GetRawValues();
        return new Switches(
            RawSettings.Bool(raw, "healthBars", true), RawSettings.Bool(raw, "eliteList", true),
            RawSettings.Bool(raw, "dpsMeter", true), RawSettings.Bool(raw, "runInfo", true),
            BarRarities[Math.Max(0, Array.IndexOf(BarRarityKeys, RawSettings.String(raw, "barRarity", "rare").ToLowerInvariant()))],
            Math.Clamp(RawSettings.Int(raw, "eliteMax", 8), 1, 20),
            Math.Clamp(RawSettings.Int(raw, "panelX", 8), 0, 3840), Math.Clamp(RawSettings.Int(raw, "panelY", 34), 0, 2160));
    }

    void Sample(IGameServices game, WorldEntitySnapshot player, long now)
    {
        string areaId = game.World.CurrentAreaId ?? string.Empty;
        if (areaId != _areaId)
        {
            _areaId = areaId;
            string areaName = game.Lifecycle.CurrentArea?.AreaName?.Trim() ?? string.Empty;
            _areaName = areaName.Length > 0 ? areaName : "未知区域";
            _areaSince = now;
            _kills = _areaDamage = _peakDps = _dps = _windowSum = 0;
            _window.Clear();
            _lastHp.Clear();
            _hostile.Clear();
            _names.Clear();
        }

        // Every monster the client knows, dead ones too: a known one at 0 life is a kill, its last life the last hit.
        IReadOnlyList<WorldEntitySnapshot> all = game.World.GetEntities(new WorldEntityQuery(
            RequiredKind: WorldEntityKind.Monster,
            ExcludedKind: WorldEntityKind.Player | WorldEntityKind.Npc | WorldEntityKind.ClientOnly));
        var hp = new Dictionary<uint, int>(all.Count);
        var elites = new List<Elite>();
        long damage = 0;
        float max2 = TrackCells * TrackCells;
        foreach (WorldEntitySnapshot e in all)
        {
            float dx = e.GridX - player.GridX, dy = e.GridY - player.GridY;
            float d2 = dx * dx + dy * dy;
            if (d2 > max2 || !Monsters.IsHostile(game.World, e, _hostile)) continue;
            int life = Math.Max(0, e.Hp);
            if (_lastHp.TryGetValue(e.EntityId, out int before))
            {
                if (life < before) damage += before - life;
                if (before > 0 && life == 0) _kills++;
            }
            hp[e.EntityId] = life;
            // Magic ones too: the life bars may be set to start at magic; the elite list takes rare and up.
            if (life > 0 && e.Rarity is ItemRarity.Magic or ItemRarity.Rare or ItemRarity.Unique)
            {
                elites.Add(new Elite(e.EntityId, Name(game.World, e), e.Rarity, life, e.MaxHp, e.GridX, e.GridY, e.Position, MathF.Sqrt(d2)));
            }
        }
        _lastHp = hp;
        _elites = [.. elites.OrderByDescending(e => e.Rarity).ThenBy(e => e.Cells).Take(MaxBars)];

        _window.Enqueue((now, damage));
        _windowSum += damage;
        while (_window.Count > 0 && now - _window.Peek().At >= 1000) _windowSum -= _window.Dequeue().Damage;
        _dps = _windowSum;
        _peakDps = Math.Max(_peakDps, _dps);
        _areaDamage += damage;

        PlayerIdentityInfo? me = game.Player.GetIdentity();
        if (me is not null)
        {
            if (!_xpKnown || me.Experience < _xpStart) { _xpStart = me.Experience; _xpSince = now; _xpKnown = true; }
            double hours = (now - _xpSince) / 3_600_000.0;
            _xpPerHour = hours > 1.0 / 60 ? (long)((me.Experience - _xpStart) / hours) : 0;
        }
    }

    string Name(IWorldService world, WorldEntitySnapshot e)
    {
        if (_names.TryGetValue(e.EntityId, out string? name)) return name;
        name = world.GetEntityExtra(e.EntityId)?.DisplayName?.Trim();
        // Never expose the raw MetadataPath identifier as player-visible text when the game has no display name.
        if (string.IsNullOrEmpty(name)) name = "未知敌人";
        if (_names.Count > 2048) _names.Clear();
        return _names[e.EntityId] = name;
    }

    void Draw(IOverlayDraw ui)
    {
        long now = Environment.TickCount64;
        if (now - _lastSettingsPoll >= 1000) { _lastSettingsPoll = now; _on = Read(); }
        Switches on = _on;
        if (!on.Any) return;
        IGameServices game = _context.Game;
        if (!game.Screens.IsInGame) return;
        AreaInfo? area = game.Lifecycle.CurrentArea;
        if (area is null || area.IsTown || area.IsHideout) { _active = false; return; }
        WorldEntitySnapshot? player = game.World.GetLocalPlayer();
        if (player is null) return;

        if (now >= _nextSample || !_active)
        {
            _nextSample = now + SampleMs;
            _active = true;
            Sample(game, player, now);
        }

        bool cjkFontPushed = OverlayCjkFont.Push(ui);
        try
        {
            ui.BeginScreenDraw(OverlayDrawLayer.Background);
            try
            {
                if (on.HealthBars) DrawBars(ui, game, player, on.BarRarity);
                float y = on.PanelY;
                if (on.RunInfo || on.DpsMeter) y = DrawPanel(ui, on, now, y);
                if (on.EliteList) DrawElites(ui, on.PanelX, y, on.EliteMax);
            }
            finally
            {
                ui.EndScreenDraw();
            }
        }
        finally
        {
            OverlayCjkFont.Pop(ui, cjkFontPushed);
        }
    }

    void DrawBars(IOverlayDraw ui, IGameServices game, WorldEntitySnapshot player, ItemRarity minRarity)
    {
        Elite[] elites = _elites;
        if (elites.Length == 0) return;
        CameraState cam = game.Camera.GetState();
        OverlayState st = ui.State;
        float w = st.DisplayWidth > 0 ? st.DisplayWidth : cam.ViewportWidth;
        float h = st.DisplayHeight > 0 ? st.DisplayHeight : cam.ViewportHeight;
        var proj = new MapHackDraw.FrameProjector(cam, w, h, player.GridX, player.GridY,
            player.Position.X, player.Position.Y, player.Position.Z, largeMapMode: false, largeMapZoom: 1f);
        if (!proj.Valid) return;

        foreach (Elite e in elites)
        {
            if (e.Rarity < minRarity) continue;
            // The live position, not the 100 ms sample: the bar sticks to the monster.
            WorldPosition3D pos = game.World.GetEntityPosition(e.Id) ?? e.Pos;
            if (!proj.TryProject(e.Gx, e.Gy, pos.X, pos.Y, pos.Z, out float sx, out float sy)) continue;
            if (sx < 0 || sy < 0 || sx > w || sy > h) continue;
            bool unique = e.Rarity == ItemRarity.Unique, magic = e.Rarity == ItemRarity.Magic;
            float bw = unique ? 110f : magic ? 50f : 70f, bh = unique ? 9f : magic ? 4f : 6f;
            float x0 = sx - bw / 2, y0 = sy - (unique ? 110f : 80f);
            float frac = e.MaxHp > 0 ? Math.Clamp(e.Hp / (float)e.MaxHp, 0f, 1f) : 0f;
            ui.DrawRect(x0 - 1, y0 - 1, x0 + bw + 1, y0 + bh + 1, ColBarBg, filled: true);
            ui.DrawRect(x0, y0, x0 + bw * frac, y0 + bh, ColLife, filled: true);
            ui.DrawRect(x0 - 1, y0 - 1, x0 + bw + 1, y0 + bh + 1, unique ? ColUnique : magic ? ColMagic : ColRare, filled: false, thickness: 1f);
            if (unique) ui.DrawText(x0, y0 - 16f, ColUnique, $"{e.Name}  {frac * 100:0}%", 0.9f);
        }
    }

    float DrawPanel(IOverlayDraw ui, Switches on, long now, float y)
    {
        var lines = new List<(string Text, uint Col)>(6);
        if (on.RunInfo)
        {
            lines.Add((_areaName, ColText));
            lines.Add(($"时间 {Clock(now - _areaSince)}   击杀 {_kills}", ColDim));
            if (_xpPerHour > 0) lines.Add(($"经验/小时 {Short(_xpPerHour)}", ColDim));
        }
        if (on.DpsMeter)
        {
            lines.Add(($"DPS {Short(_dps)}   峰值 {Short(_peakDps)}", ColText));
            lines.Add(($"本区域伤害 {Short(_areaDamage)}", ColDim));
        }
        float textWidth = 0f;
        float rowHeight = 16f;
        for (int i = 0; i < lines.Count; i++)
        {
            OverlayVec2 measured = ui.CalcTextSize(lines[i].Text);
            textWidth = MathF.Max(textWidth, measured.X);
            rowHeight = MathF.Max(rowHeight, measured.Y + 2f);
        }
        float width = 12f + textWidth;
        float height = 6f + lines.Count * rowHeight;
        float x = on.PanelX;
        ui.DrawRect(x, y, x + width, y + height, ColPanel, filled: true, rounding: 3f);
        for (int i = 0; i < lines.Count; i++) ui.DrawText(x + 6f, y + 4f + i * rowHeight, lines[i].Col, lines[i].Text, 0.9f);
        return y + height + 6f;
    }

    void DrawElites(IOverlayDraw ui, float x, float y, int max)
    {
        Elite[] elites = [.. _elites.Where(e => e.Rarity >= ItemRarity.Rare).Take(max)];
        for (int i = 0; i < elites.Length; i++)
        {
            Elite e = elites[i];
            float frac = e.MaxHp > 0 ? Math.Clamp(e.Hp / (float)e.MaxHp, 0f, 1f) : 0f;
            float top = y + i * 18f;
            ui.DrawRect(x, top, x + 200f, top + 15f, ColBarBg, filled: true, rounding: 2f);
            ui.DrawRect(x, top, x + 200f * frac, top + 15f, OverlayColors.Rgba(120, 20, 20, 200), filled: true, rounding: 2f);
            string suffix = $" {frac * 100:0}% {e.Cells:0}";
            float nameWidth = MathF.Max(24f, 200f - 8f - ui.CalcTextSize(suffix).X);
            string name = e.Name;
            while (name.Length > 1 && ui.CalcTextSize(name).X > nameWidth) name = name[..^1];
            ui.DrawText(x + 4f, top, e.Rarity == ItemRarity.Unique ? ColUnique : ColRare, name + suffix, 0.85f);
        }
    }

    static string Clock(long ms) => TimeSpan.FromMilliseconds(ms).ToString(ms >= 3_600_000 ? @"h\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture);

    internal static string Short(long v) => v switch
    {
        >= 1_000_000_000 => (v / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + "B",
        >= 1_000_000 => (v / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M",
        >= 10_000 => (v / 1e3).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        _ => v.ToString(CultureInfo.InvariantCulture),
    };
}
