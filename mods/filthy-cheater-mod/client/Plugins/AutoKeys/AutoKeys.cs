using System.Globalization;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class AutoKeysSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("开关快捷键")]
    public HotkeyNode AutoKeysHotkey { get; set; } = new("F10");
    [Menu("开启时左上角显示状态线")]
    public ToggleNode AutoKeysStatus { get; set; } = new(true);

    [Menu("药剂", 1)]
    public EmptyNode FlaskRoot { get; set; } = new();
    [Menu("生命药剂按键", "留空表示关闭。", parentIndex: 1)]
    public TextNode LifeKey { get; set; } = new("1");
    [Menu("生命低于（%）", 11, 1)]
    public RangeNode<int> LifeBelow { get; set; } = new(50, 0, 99);
    [Menu("魔力药剂按键", "留空表示关闭。", parentIndex: 1)]
    public TextNode ManaKey { get; set; } = new("2");
    [Menu("魔力低于（%）", 12, 1)]
    public RangeNode<int> ManaBelow { get; set; } = new(25, 0, 99);
    [Menu("功能药剂按键", "按键即药剂栏位（3 = 第三瓶药剂）；效果消失且附近有敌人时按下。", parentIndex: 1)]
    public TextNode UtilityKeys { get; set; } = new("", "例如 3 4 5");

    [Menu("技能", 2)]
    public EmptyNode SkillRoot { get; set; } = new();
    [Menu("增益技能", "按键=增益 ID：缺少该增益且附近有敌人时按下。", parentIndex: 2)]
    public TextNode BuffKeys { get; set; } = new("", "例如 T=blood_rage, R=steelskin");
    [Menu("定时技能", "按键=秒数：附近有稀有或传奇敌人时，每隔 N 秒按下。", parentIndex: 2)]
    public TextNode CastKeys { get; set; } = new("", "例如 Q=4, W=8");
    [Menu("敌人距离（格）", 21, 2)]
    public RangeNode<int> CombatRange { get; set; } = new(60, 10, 200);

    [Menu("残血退出", 3)]
    public EmptyNode ChickenRoot { get; set; } = new();
    [Menu("生命低于（%）时退出", "退出至角色选择界面（/exit）。0：关闭。", parentIndex: 3)]
    public RangeNode<int> ChickenBelow { get; set; } = new(0, 0, 95);

    [Menu("计时", 4)]
    public EmptyNode TimingRoot { get; set; } = new();
    [Menu("生命/魔力药剂：两次按键最短间隔（毫秒）", 41, 4)]
    public RangeNode<int> FlaskGapMs { get; set; } = new(1000, 200, 5000);
    [Menu("功能药剂、增益技能：两次按键最短间隔（毫秒）", 42, 4)]
    public RangeNode<int> UtilityGapMs { get; set; } = new(1500, 200, 10000);
}

/// <summary>
/// Auto Keys: presses keys for you through LECE's synthetic input, by the rules in its settings.
/// Life/mana flask below a percentage, utility flasks whose effect ran out, buff skills whose buff is missing and
/// skills on a timer while enemies are near, and a chicken (/exit) at low life. Never in town or hideout, never while
/// a text field (chat) has focus, never while dead. Toggle with its own hotkey (default F10).
/// </summary>
internal sealed class AutoKeys : BaseSettingsPlugin<AutoKeysSettings>
{
    const long TickMs = 50;

    /// <summary>The settings' key texts, read.</summary>
    sealed record Rules(ushort LifeVk, ushort ManaVk, (ushort Vk, int Slot)[] Utility, (ushort Vk, string BuffId)[] Buffs, (ushort Vk, long EveryMs)[] Casts);

    readonly Dictionary<ushort, long> _lastPress = [];
    Rules _rules = null!;
    long _nextTick;
    bool _chickened;
    string _status = "已关闭";

    public AutoKeys()
    {
        Name = "自动按键";
        Description = "自动为你使用药剂和技能。在城镇、藏身处、聊天框聚焦或死亡时不会生效。";
    }

    public override void OnLoad()
    {
        Settings.AutoKeysHotkey.OnPressed += () => Settings.Enable.Value = !Settings.Enable;
        OnSettingsChanged();
    }

    public override void OnSettingsChanged() => _rules = new Rules(
        Keys.Parse(Settings.LifeKey), Keys.Parse(Settings.ManaKey),
        [.. Pairs(Settings.UtilityKeys)
            .Select(p => (Vk: Keys.Parse(p.Key), Slot: p.Key.Length == 1 && p.Key[0] is >= '1' and <= '5' ? p.Key[0] - '0' : 0))
            .Where(u => u.Vk != 0 && u.Slot != 0)],
        [.. Pairs(Settings.BuffKeys).Select(p => (Vk: Keys.Parse(p.Key), BuffId: p.Value)).Where(b => b.Vk != 0 && b.BuffId.Length > 0)],
        [.. Pairs(Settings.CastKeys).Select(p => (Vk: Keys.Parse(p.Key), EveryMs: Seconds(p.Value))).Where(c => c.Vk != 0 && c.EveryMs > 0)]);

    public override void AreaChange(AreaInfo area) => _chickened = false;

    public override void Tick()
    {
        long now = Environment.TickCount64;
        if (now < _nextTick) return;
        _nextTick = now + TickMs;
        Run(_rules, now);
    }

    void Run(Rules r, long now)
    {
        IGameServices game = GameController.Game;
        if (game.Input.IsTextInputFocused) { _status = "已暂停"; return; }
        if (!GameController.InCombatArea) { _status = "非战斗区域"; return; }
        if (game.Player.GetIdentity()?.IsDead == true) { _status = "已死亡"; return; }
        EntityLifePoolsSnapshot? pools = game.World.GetEntityLifePools(0);
        if (pools is null) { _status = "无玩家"; return; }

        int life = Percent(pools.Life), mana = Percent(pools.Mana);
        WorldEntitySnapshot[] enemies = [.. GameController.EntityListWrapper.Enemies(Settings.CombatRange)];
        _status = $"生命 {life}% 魔力 {mana}% 敌人 {enemies.Length}";

        if (life > 0 && life < Settings.ChickenBelow)
        {
            if (!_chickened)
            {
                _chickened = true;
                game.Chat.SendLine("/exit");
            }
            return;
        }

        if (r.LifeVk != 0 && life < Settings.LifeBelow) Press(r.LifeVk, Settings.FlaskGapMs, now);
        if (r.ManaVk != 0 && mana < Settings.ManaBelow) Press(r.ManaVk, Settings.FlaskGapMs, now);

        if (r.Utility.Length == 0 && r.Buffs.Length == 0 && r.Casts.Length == 0) return;
        if (enemies.Length == 0) return;

        IReadOnlyList<ActiveBuffInfo> buffs = game.Buffs.GetBuffs(0);
        foreach (var (vk, slot) in r.Utility)
        {
            // shortcut: FlaskSlot taken as 0-based (key "3" = third flask); check in game, then make it configurable.
            if (!buffs.Any(b => b.IsFlask && b.FlaskSlot == slot - 1)) Press(vk, Settings.UtilityGapMs, now);
        }
        foreach (var (vk, buffId) in r.Buffs)
        {
            if (!buffs.Any(b => string.Equals(b.BuffId, buffId, StringComparison.OrdinalIgnoreCase))) Press(vk, Settings.UtilityGapMs, now);
        }
        if (enemies.Any(e => e.Rarity is ItemRarity.Rare or ItemRarity.Unique))
        {
            foreach (var (vk, everyMs) in r.Casts) Press(vk, everyMs, now);
        }
    }

    void Press(ushort vk, long gapMs, long now)
    {
        if (_lastPress.TryGetValue(vk, out long last) && now - last < gapMs) return;
        _lastPress[vk] = now;
        GameController.Game.Overlay.SendSyntheticInput(OverlaySyntheticInputKind.KeyPress, vk);
    }

    static int Percent(LifePoolSnapshot pool)
    {
        int max = pool.UnreservedMax > 0 ? pool.UnreservedMax : pool.Maximum;
        return max <= 0 ? 0 : (int)(100L * pool.Current / max);
    }

    public override void Render()
    {
        if (!Settings.AutoKeysStatus) return;
        Graphics.DrawText($"自动按键开启（{Settings.AutoKeysHotkey.Name}）：{_status}", new Vector2(12f, 12f), OverlayColors.Rgba(120, 255, 140, 230), 0.9f);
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
