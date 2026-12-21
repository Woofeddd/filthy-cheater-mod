using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>
/// Auto Keys: presses keys for you through LECE's synthetic input, by rules read from the mod settings.
/// Life/mana flask below a percentage, utility flasks whose effect ran out, buff skills whose buff is missing and
/// skills on a timer while enemies are near, and a chicken (/exit) at low life. Never in town or hideout, never while
/// a text field (chat) has focus, never while dead. Toggle with its own hotkey (default F10).
/// </summary>
internal sealed class AutoKeys : IDisposable
{
    const long TickMs = 50;
    const long EnemyScanMs = 200;

    sealed record Rules(
        bool On, ushort ToggleVk, string ToggleName,
        ushort LifeVk, int LifeBelow, ushort ManaVk, int ManaBelow,
        (ushort Vk, int Slot)[] Utility, (ushort Vk, string BuffId)[] Buffs, (ushort Vk, long EveryMs)[] Casts,
        int ChickenBelow, int CombatRange,
        long FlaskGapMs, long UtilityGapMs, bool ShowStatus);

    readonly IClientContext _context;
    readonly List<IDisposable> _hooks = [];
    readonly Dictionary<ushort, long> _lastPress = [];
    readonly Dictionary<uint, bool> _hostile = [];
    volatile Rules _rules;
    long _nextTick, _nextEnemyScan, _lastSettingsPoll;
    int _enemies, _elites;
    bool _chickened;
    string _status = "已关闭";

    public AutoKeys(IClientContext context)
    {
        _context = context;
        _rules = Read();
        context.Settings.Changed += OnSettingsChanged;
        context.Game.Lifecycle.Frame += OnFrame;
        context.Game.Lifecycle.AreaEntered += OnAreaEntered;
        context.Game.Overlay.PassthroughHotkeyPressed += OnHotkey;
        _hooks.Add(context.Game.Overlay.RegisterRenderer("filthy-cheater.autokeys", Draw, priority: 16, drawWhenHidden: true));
    }

    public void Dispose()
    {
        _context.Settings.Changed -= OnSettingsChanged;
        _context.Game.Lifecycle.Frame -= OnFrame;
        _context.Game.Lifecycle.AreaEntered -= OnAreaEntered;
        _context.Game.Overlay.PassthroughHotkeyPressed -= OnHotkey;
        foreach (IDisposable h in _hooks) h.Dispose();
    }

    void OnSettingsChanged() => _rules = Read();

    void OnAreaEntered(AreaEventArgs _)
    {
        _chickened = false;
        _hostile.Clear();
    }

    void OnHotkey(ushort vk)
    {
        Rules r = _rules;
        if (vk != r.ToggleVk) return;
        _context.Settings.SetRawValue("autoKeys", !r.On);
        _rules = Read();
    }

    void OnFrame(float _)
    {
        long now = Environment.TickCount64;
        if (now < _nextTick) return;
        _nextTick = now + TickMs;
        if (now - _lastSettingsPoll >= 1000) { _lastSettingsPoll = now; _rules = Read(); }

        Rules r = _rules;
        if (!r.On) { _status = "已关闭"; return; }
        try { Tick(r, now); }
        catch (Exception e) { _status = "错误：" + e.Message; }
    }

    void Tick(Rules r, long now)
    {
        IGameServices game = _context.Game;
        if (!game.Screens.IsInGame || game.Input.IsTextInputFocused) { _status = "已暂停"; return; }
        AreaInfo? area = game.Lifecycle.CurrentArea;
        if (area is null || area.IsTown || area.IsHideout) { _status = "城镇或藏身处"; return; }
        if (game.Player.GetIdentity()?.IsDead == true) { _status = "已死亡"; return; }
        EntityLifePoolsSnapshot? pools = game.World.GetEntityLifePools(0);
        WorldEntitySnapshot? player = game.World.GetLocalPlayer();
        if (pools is null || player is null) { _status = "未找到玩家"; return; }

        int life = Percent(pools.Life), mana = Percent(pools.Mana);
        _status = $"生命 {life}% 魔力 {mana}% 敌人 {_enemies}";

        if (r.ChickenBelow > 0 && life > 0 && life < r.ChickenBelow)
        {
            if (!_chickened)
            {
                _chickened = true;
                game.Chat.SendLine("/exit");
            }
            return;
        }

        if (r.LifeVk != 0 && life < r.LifeBelow) Press(r.LifeVk, r.FlaskGapMs, now);
        if (r.ManaVk != 0 && mana < r.ManaBelow) Press(r.ManaVk, r.FlaskGapMs, now);

        if (r.Utility.Length == 0 && r.Buffs.Length == 0 && r.Casts.Length == 0) return;
        if (now >= _nextEnemyScan)
        {
            _nextEnemyScan = now + EnemyScanMs;
            IReadOnlyList<WorldEntitySnapshot> near = Monsters.Near(game.World, player, r.CombatRange, _hostile);
            _enemies = near.Count;
            _elites = near.Count(e => e.Rarity is ItemRarity.Rare or ItemRarity.Unique);
        }
        if (_enemies == 0) return;

        IReadOnlyList<ActiveBuffInfo> buffs = game.Buffs.GetBuffs(0);
        foreach (var (vk, slot) in r.Utility)
        {
            // shortcut: FlaskSlot taken as 0-based (key "3" = third flask); check in game, then make it configurable.
            if (!buffs.Any(b => b.IsFlask && b.FlaskSlot == slot - 1)) Press(vk, r.UtilityGapMs, now);
        }
        foreach (var (vk, buffId) in r.Buffs)
        {
            if (!buffs.Any(b => string.Equals(b.BuffId, buffId, StringComparison.OrdinalIgnoreCase))) Press(vk, r.UtilityGapMs, now);
        }
        if (_elites > 0)
        {
            foreach (var (vk, everyMs) in r.Casts) Press(vk, everyMs, now);
        }
    }

    void Press(ushort vk, long gapMs, long now)
    {
        if (_lastPress.TryGetValue(vk, out long last) && now - last < gapMs) return;
        _lastPress[vk] = now;
        _context.Game.Overlay.SendSyntheticInput(OverlaySyntheticInputKind.KeyPress, vk);
    }

    static int Percent(LifePoolSnapshot pool)
    {
        int max = pool.UnreservedMax > 0 ? pool.UnreservedMax : pool.Maximum;
        return max <= 0 ? 0 : (int)(100L * pool.Current / max);
    }

    public string HotkeyName => _rules.ToggleName;

    // Text fields of the menu: filled from the settings once, written back on every change.
    readonly Dictionary<string, string> _text = [];

    /// <summary>The Auto Keys tab of the Filthy Cheater menu.</summary>
    public void DrawSettings(IOverlayDraw ui)
    {
        Rules r = _rules;
        IReadOnlyDictionary<string, object?> raw = _context.Settings.GetRawValues();

        bool on = r.On;
        if (ui.Checkbox($"启用自动按键（{r.ToggleName}）", ref on)) Set("autoKeys", on);
        ui.TextDisabled(on ? $"状态：{_status}" : "已关闭，不会按下任何按键。");
        Field(ui, raw, "autoKeysHotkey", "开关快捷键", "F10", 90f);

        ui.SeparatorText("药剂");
        Field(ui, raw, "lifeKey", "生命药剂按键", "1", 60f);
        ui.SameLine();
        Slider(ui, "lifeBelow", "生命低于（%）##life", r.LifeBelow, 0, 99);
        Field(ui, raw, "manaKey", "魔力药剂按键", "2", 60f);
        ui.SameLine();
        Slider(ui, "manaBelow", "魔力低于（%）##mana", r.ManaBelow, 0, 99);
        Field(ui, raw, "utilityKeys", "功能药剂按键", "例如 3 4 5", 160f);
        ui.TextDisabled("按键对应药剂栏位（3 = 第三瓶药剂）；效果结束且附近有敌人时按下。");

        ui.SeparatorText("技能");
        Field(ui, raw, "buffKeys", "增益技能", "例如 T=blood_rage, R=steelskin", 260f);
        ui.TextDisabled("按键=增益 ID：缺少该增益且附近有敌人时按下。");
        Field(ui, raw, "castKeys", "定时技能", "例如 Q=4, W=8", 260f);
        ui.TextDisabled("按键=秒数：附近有稀有或传奇敌人时，每隔 N 秒按下。");
        Slider(ui, "combatRange", "敌人距离（格）", r.CombatRange, 10, 200);

        ui.SeparatorText("残血退出");
        Slider(ui, "chickenBelow", "生命低于（%）时退出（/exit），0 = 关闭", r.ChickenBelow, 0, 95);

        ui.SeparatorText("计时与显示");
        Slider(ui, "flaskGapMs", "生命/魔力药剂：两次按键最短间隔（毫秒）", (int)r.FlaskGapMs, 200, 5000);
        Slider(ui, "utilityGapMs", "功能药剂、增益技能：两次按键最短间隔（毫秒）", (int)r.UtilityGapMs, 200, 10000);
        bool status = r.ShowStatus;
        if (ui.Checkbox("开启时在左上角显示状态线", ref status)) Set("autoKeysStatus", status);

        void Set(string key, object value)
        {
            _context.Settings.SetRawValue(key, value);
            _rules = Read();
        }

        void Slider(IOverlayDraw u, string key, string label, int value, int min, int max)
        {
            u.SetNextItemWidth(160f);
            if (u.SliderInt(label, ref value, min, max)) Set(key, value);
        }

        void Field(IOverlayDraw u, IReadOnlyDictionary<string, object?> values, string key, string label, string hint, float width)
        {
            if (!_text.TryGetValue(key, out string? text)) text = RawSettings.String(values, key, string.Empty);
            u.SetNextItemWidth(width);
            if (u.InputText(label, ref text, hint, 128).Changed) Set(key, text.Trim());
            _text[key] = text;
        }
    }

    void Draw(IOverlayDraw ui)
    {
        Rules r = _rules;
        ui.SetPassthroughHotkeys([r.ToggleVk]);
        if (!r.On || !r.ShowStatus) return;
        bool cjkFontPushed = OverlayCjkFont.Push(ui);
        try
        {
            ui.BeginScreenDraw(OverlayDrawLayer.Foreground);
            try
            {
                ui.DrawText(12f, 12f, OverlayColors.Rgba(120, 255, 140, 230), $"自动按键开启（{r.ToggleName}）：{_status}", 0.9f);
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

    Rules Read()
    {
        IReadOnlyDictionary<string, object?> raw = _context.Settings.GetRawValues();
        ushort toggle = MapHack.ParseVirtualKey(RawSettings.String(raw, "autoKeysHotkey", "F10"), out string toggleName);
        return new Rules(
            RawSettings.Bool(raw, "autoKeys", false), toggle, toggleName,
            Key(RawSettings.String(raw, "lifeKey", "")), Math.Clamp(RawSettings.Int(raw, "lifeBelow", 50), 0, 99),
            Key(RawSettings.String(raw, "manaKey", "")), Math.Clamp(RawSettings.Int(raw, "manaBelow", 25), 0, 99),
            [.. Pairs(RawSettings.String(raw, "utilityKeys", ""))
                .Select(p => (Vk: Key(p.Key), Slot: p.Key.Length == 1 && p.Key[0] is >= '1' and <= '5' ? p.Key[0] - '0' : 0))
                .Where(u => u.Vk != 0 && u.Slot != 0)],
            [.. Pairs(RawSettings.String(raw, "buffKeys", ""))
                .Select(p => (Vk: Key(p.Key), BuffId: p.Value)).Where(b => b.Vk != 0 && b.BuffId.Length > 0)],
            [.. Pairs(RawSettings.String(raw, "castKeys", ""))
                .Select(p => (Vk: Key(p.Key), EveryMs: Seconds(p.Value)))
                .Where(c => c.Vk != 0 && c.EveryMs > 0)],
            Math.Clamp(RawSettings.Int(raw, "chickenBelow", 0), 0, 95),
            Math.Clamp(RawSettings.Int(raw, "combatRange", 60), 10, 200),
            Math.Clamp(RawSettings.Int(raw, "flaskGapMs", 1000), 200, 5000),
            Math.Clamp(RawSettings.Int(raw, "utilityGapMs", 1500), 200, 10000),
            RawSettings.Bool(raw, "autoKeysStatus", true));
    }

    /// <summary>A key name ("1", "Q", "F5", "Num1"); blank or unknown is 0 (no key).</summary>
    internal static ushort Key(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        ushort vk = MapHack.ParseVirtualKey(text, out string normalized);
        // ParseVirtualKey answers F9 for anything it does not know.
        return normalized == "F9" && !text.Trim().Equals("F9", StringComparison.OrdinalIgnoreCase) ? (ushort)0 : vk;
    }

    internal static long Seconds(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double s) && s >= 0.2 ? (long)(s * 1000) : 0;

    /// <summary>"3 4 5" or "T=blood_rage, R=steelskin": entries split by commas or spaces, each "key" or "key=value".</summary>
    internal static IEnumerable<(string Key, string Value)> Pairs(string text)
    {
        const StringSplitOptions Clean = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        foreach (string part in text.Split([',', ';'], Clean))
        {
            int eq = part.IndexOf('=');
            if (eq >= 0)
            {
                yield return (part[..eq].Trim(), part[(eq + 1)..].Trim());
                continue;
            }
            foreach (string key in part.Split(' ', Clean)) yield return (key, string.Empty);
        }
    }
}
