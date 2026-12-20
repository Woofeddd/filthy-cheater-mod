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
    const long FlaskGapMs = 1000;   // a life/mana flask is not pressed again within this
    const long UtilityGapMs = 1500; // nor a utility flask or buff skill (its buff shows up a moment later)

    sealed record Rules(
        bool On, ushort ToggleVk, string ToggleName,
        ushort LifeVk, int LifeBelow, ushort ManaVk, int ManaBelow,
        (ushort Vk, int Slot)[] Utility, (ushort Vk, string BuffId)[] Buffs, (ushort Vk, long EveryMs)[] Casts,
        int ChickenBelow, int CombatRange);

    readonly IClientContext _context;
    readonly List<IDisposable> _hooks = [];
    readonly Dictionary<ushort, long> _lastPress = [];
    readonly Dictionary<uint, bool> _hostile = [];
    volatile Rules _rules;
    long _nextTick, _nextEnemyScan, _lastSettingsPoll;
    int _enemies, _elites;
    bool _chickened;
    string _status = "off";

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
        if (!r.On) { _status = "off"; return; }
        try { Tick(r, now); }
        catch (Exception e) { _status = "error: " + e.Message; }
    }

    void Tick(Rules r, long now)
    {
        IGameServices game = _context.Game;
        if (!game.Screens.IsInGame || game.Input.IsTextInputFocused) { _status = "paused"; return; }
        AreaInfo? area = game.Lifecycle.CurrentArea;
        if (area is null || area.IsTown || area.IsHideout) { _status = "town"; return; }
        if (game.Player.GetIdentity()?.IsDead == true) { _status = "dead"; return; }
        EntityLifePoolsSnapshot? pools = game.World.GetEntityLifePools(0);
        WorldEntitySnapshot? player = game.World.GetLocalPlayer();
        if (pools is null || player is null) { _status = "no player"; return; }

        int life = Percent(pools.Life), mana = Percent(pools.Mana);
        _status = $"life {life}% mana {mana}% enemies {_enemies}";

        if (r.ChickenBelow > 0 && life > 0 && life < r.ChickenBelow)
        {
            if (!_chickened)
            {
                _chickened = true;
                game.Chat.SendLine("/exit");
            }
            return;
        }

        if (r.LifeVk != 0 && life < r.LifeBelow) Press(r.LifeVk, FlaskGapMs, now);
        if (r.ManaVk != 0 && mana < r.ManaBelow) Press(r.ManaVk, FlaskGapMs, now);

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
            if (!buffs.Any(b => b.IsFlask && b.FlaskSlot == slot - 1)) Press(vk, UtilityGapMs, now);
        }
        foreach (var (vk, buffId) in r.Buffs)
        {
            if (!buffs.Any(b => string.Equals(b.BuffId, buffId, StringComparison.OrdinalIgnoreCase))) Press(vk, UtilityGapMs, now);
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

    void Draw(IOverlayDraw ui)
    {
        Rules r = _rules;
        ui.SetPassthroughHotkeys([r.ToggleVk]);
        if (!r.On) return;
        ui.BeginScreenDraw(OverlayDrawLayer.Foreground);
        ui.DrawText(12f, 12f, OverlayColors.Rgba(120, 255, 140, 230), $"Auto Keys ON ({r.ToggleName}): {_status}", 0.9f);
        ui.EndScreenDraw();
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
            Math.Clamp(RawSettings.Int(raw, "combatRange", 60), 10, 200));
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
