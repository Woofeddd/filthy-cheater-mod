using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class HealthBarsSettings : ISettings
{
    [Menu("Show In Town")]
    public ToggleNode ShowInTown { get; set; } = new(false);
    [Menu("Show ES")]
    public ToggleNode ShowES { get; set; } = new(true);
    [Menu("Show Enemies")]
    public ToggleNode ShowEnemies { get; set; } = new(true);
    [Menu("Players", 1)]
    public UnitSettings Players { get; set; } = new(new ColorNode(0, 128, 0), new ColorNode(0, 0, 0, 0));
    [Menu("Minions", 2)]
    public UnitSettings Minions { get; set; } = new(new ColorNode(144, 238, 144), new ColorNode(0, 0, 0, 0));
    [Menu("Normal enemy", 3)]
    public UnitSettings NormalEnemy { get; set; } = new(new ColorNode(255, 0, 0), new ColorNode(0, 0, 0, 0));
    [Menu("Magic enemy", 4)]
    public UnitSettings MagicEnemy { get; set; } = new(new ColorNode(255, 0, 0), new ColorNode(136, 136, 255));
    [Menu("Rare enemy", 5)]
    public UnitSettings RareEnemy { get; set; } = new(new ColorNode(255, 0, 0), new ColorNode(255, 255, 119));
    [Menu("Unique enemy", 6)]
    public UnitSettings UniqueEnemy { get; set; } = new(new ColorNode(255, 0, 0), new ColorNode(255, 165, 0));
    [Menu("Show Debuff Panel", "Bleeding, corrupted blood, poison, freeze, chill, ignite, shock and slows with their stacks, over the bar.")]
    public ToggleNode ShowDebuffPanel { get; set; } = new(false);
    [Menu("Size debuff icon")]
    public RangeNode<int> DebuffPanelIconSize { get; set; } = new(20, 15, 40);
    [Menu("Z")]
    public RangeNode<int> GlobalZ { get; set; } = new(-100, -300, 300);
    [Menu("Player Z")]
    public RangeNode<int> PlayerZ { get; set; } = new(-100, -300, 300);
    [Menu("Hide Over UI")]
    public ToggleNode HideOverUi { get; set; } = new(true);
    [Menu("Using ImGui for render", "Off: with textures/healthbar.png, if you put it there.")]
    public ToggleNode ImGuiRender { get; set; } = new(false);
    public RangeNode<int> LimitDrawDistance { get; set; } = new(133, 0, 1000);
    [Menu("Rounding")]
    public RangeNode<float> Rounding { get; set; } = new(0f, 0f, 64f);
    public RangeNode<int> ShowMinionOnlyBelowHp { get; set; } = new(50, 1, 100);
    public ToggleNode SelfHealthBarShow { get; set; } = new(true);
    public ToggleNode Enable { get; set; } = new(false);
}

internal sealed class UnitSettings(ColorNode color, ColorNode outline) : ISettings
{
    [Menu("Enable")]
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<float> Width { get; set; } = new(100f, 20f, 250f);
    public RangeNode<float> Height { get; set; } = new(20f, 5f, 150f);
    public ColorNode Color { get; set; } = color;
    public ColorNode Outline { get; set; } = outline;
    public ColorNode BackGround { get; set; } = new(0, 0, 0);
    public ColorNode Under10Percent { get; set; } = new(255, 255, 255);
    public ColorNode PercentTextColor { get; set; } = new(255, 255, 255);
    public ColorNode HealthTextColor { get; set; } = new(255, 255, 255);
    public ColorNode HealthTextColorUnder10Percent { get; set; } = new(255, 0, 255);
    public ToggleNode ShowPercents { get; set; } = new(false);
    public ToggleNode ShowHealthText { get; set; } = new(false);
    public RangeNode<int> TextSize { get; set; } = new(15, 10, 50);
    [Menu("Floating Combat Text")]
    public ToggleNode ShowFloatingCombatDamage { get; set; } = new(false);
    [Menu("Damage Color")]
    public ColorNode FloatingCombatDamageColor { get; set; } = new(255, 255, 0);
    [Menu("Heal Color")]
    public ColorNode FloatingCombatHealColor { get; set; } = new(0, 255, 0);
    [Menu("Text Size")]
    public RangeNode<int> FloatingCombatTextSize { get; set; } = new(15, 10, 30);
    [Menu("Number of Lines")]
    public RangeNode<int> FloatingCombatStackSize { get; set; } = new(1, 1, 10);
}

/// <summary>Life bars over players, minions and enemies.</summary>
internal sealed class HealthBars : BaseSettingsPlugin<HealthBarsSettings>
{
    const long FloatingMs = 2000;
    static readonly uint Shield = OverlayColors.Rgba(0, 255, 255), HiddenColor = OverlayColors.Rgba(211, 211, 211);
    static readonly string[] Ignored =
    [
        "Metadata/Monsters/Daemon", "Metadata/Monsters/Frog/FrogGod/SilverOrb", "Metadata/Monsters/Frog/FrogGod/SilverPool",
        "Metadata/Monsters/Labyrinth/GoddessOfJusticeMapBoss@7", "Metadata/Monsters/Labyrinth/GoddessOfJustice@",
        "Metadata/Monsters/LeagueBetrayal/MasterNinjaCop", "Metadata/Monsters/Totems/Labyrinth",
    ];
    static readonly GamePanel[] Panels =
        [GamePanel.LeftSide, GamePanel.RightSide, GamePanel.Inventory, GamePanel.Stash, GamePanel.CharacterSheet, GamePanel.Vendor, GamePanel.NpcDialogue, GamePanel.VendorBuy];
    // First match wins; the ids are the game's.
    static readonly (string Part, string Letter, uint Color)[] Debuffs =
    [
        ("corrupted_blood", "C", OverlayColors.Rgba(190, 0, 60)), ("bleeding", "B", OverlayColors.Rgba(160, 0, 0)), ("poison", "P", OverlayColors.Rgba(60, 150, 40)),
        ("frozen", "F", OverlayColors.Rgba(90, 170, 255)), ("chilled", "c", OverlayColors.Rgba(60, 110, 190)), ("ignited", "I", OverlayColors.Rgba(230, 110, 0)),
        ("shocked", "S", OverlayColors.Rgba(200, 190, 40)), ("slow", "s", OverlayColors.Rgba(120, 90, 150)), ("curse", "x", OverlayColors.Rgba(130, 60, 160)),
    ];

    sealed class Floating
    {
        public long Life;
        public readonly List<(long At, long Change)> Lines = [];
    }

    readonly Dictionary<uint, Floating> _floating = [];
    readonly Dictionary<uint, TimeCache<bool>> _hidden = [];
    readonly List<(Vector2 Min, Vector2 Max)> _covered = [];
    Vector2 _own;

    public HealthBars() => Description = "Life bars over players, minions and enemies.";

    public override void AreaChange(AreaInfo area)
    {
        _floating.Clear();
        _hidden.Clear();
    }

    public override void EntityRemoved(WorldEntitySnapshot entity)
    {
        _floating.Remove(entity.EntityId);
        _hidden.Remove(entity.EntityId);
    }

    /// <summary>There, but not yet visible.</summary>
    bool IsHidden(uint id)
    {
        if (!_hidden.TryGetValue(id, out TimeCache<bool>? hidden)) _hidden[id] = hidden = new(() => GameController.Game.Buffs.HasBuff("hidden_monster", id), 250);
        return hidden.Value;
    }

    public override void Render()
    {
        if ((!Settings.ShowInTown && GameController.Area is { IsTown: true }) || Hud.CoversScreen(GameController)) return;
        if (GameController.Player is not { } player || !Hud.TryProjector(GameController, Graphics, out var projector)) return;
        ReadCovered();
        Vector2 unit = Graphics.ScreenSize / new Vector2(2560f, 1600f);
        foreach (WorldEntitySnapshot e in GameController.Entities)
        {
            if ((!e.IsMonster && !e.IsPlayer) || e.EntityId == player.EntityId || !e.IsAlive || e.Hp <= 0 || e.MaxHp <= 0) continue;
            if (GameController.EntityListWrapper.Distance(e) > Settings.LimitDrawDistance || Ignored.Any(e.MetadataPath.StartsWith)) continue;
            if ((e.Kind & WorldEntityKind.Npc) != 0) continue;
            UnitSettings unitSettings = Settings.Players;
            if (!e.IsPlayer)
            {
                bool hostile = GameController.EntityListWrapper.IsHostile(e);
                if (hostile ? !Settings.ShowEnemies : e.Hp * 100L > (long)Settings.ShowMinionOnlyBelowHp * e.MaxHp) continue;
                unitSettings = !hostile ? Settings.Minions : e.Rarity switch
                {
                    ItemRarity.Magic => Settings.MagicEnemy,
                    ItemRarity.Rare => Settings.RareEnemy,
                    ItemRarity.Unique => Settings.UniqueEnemy,
                    _ => Settings.NormalEnemy,
                };
            }
            bool hidden = e.IsMonster && IsHidden(e.EntityId);
            if (hidden && e.Rarity != ItemRarity.Unique && e.MetadataPath.StartsWith("Metadata/Monsters/LegionLeague/", StringComparison.Ordinal)) continue;
            // The live position, not the list's: the bar sticks to the monster.
            if (unitSettings.Enable) DrawBar(in projector, e, GameController.Game.World.GetEntityPosition(e.EntityId) ?? e.Position, Settings.GlobalZ, unitSettings, unit, hidden);
        }
        if (Settings.SelfHealthBarShow && player.MaxHp > 0) DrawBar(in projector, player, player.Position, Settings.PlayerZ, Settings.Players, unit);
    }

    void ReadCovered()
    {
        _covered.Clear();
        if (!Settings.HideOverUi) return;
        var screens = GameController.Game.Screens;
        foreach (GamePanel panel in Panels)
        {
            if (screens.IsPanelOpen(panel) && screens.GetPanelControl(panel) is { Visible: true } control
                && GameController.TryGetScreenRect(control.Rect, out Vector2 min, out Vector2 max)) _covered.Add((min, max));
        }
    }

    void DrawBar(in MapHackDraw.FrameProjector projector, WorldEntitySnapshot e, WorldPosition3D at, int z, UnitSettings s, Vector2 unit, bool hidden = false)
    {
        if (!projector.TryProject(e.GridX, e.GridY, at.X, at.Y, at.Z + z, out float x, out float y)) return;
        if (e.EntityId == GameController.Player?.EntityId)
        {
            // The own bar stands still while the character only sways.
            const float Sway = 40f;
            if (Vector2.Distance(_own, new Vector2(x, y)) >= Sway) _own = new Vector2(x, y);
            (x, y) = (_own.X, _own.Y);
        }
        var size = new Vector2(s.Width * unit.X, s.Height * unit.Y);
        Vector2 min = new Vector2(x, y) - size / 2f, max = min + size, screen = Graphics.ScreenSize;
        if (max.X < 0f || max.Y < 0f || min.X > screen.X || min.Y > screen.Y) return;
        foreach (var (from, to) in _covered) if (min.X < to.X && max.X > from.X && min.Y < to.Y && max.Y > from.Y) return;

        float life = Math.Clamp(e.Hp / (float)e.MaxHp, 0f, 1f), rounding = Settings.Rounding;
        LifePoolSnapshot? shield = Settings.ShowES || s.ShowFloatingCombatDamage ? GameController.Game.World.GetEntityLifePools(e.EntityId)?.EnergyShield : null;
        Bar(max, s.BackGround);
        Bar(min + size with { X = size.X * life }, hidden ? HiddenColor : life <= 0.1f ? s.Under10Percent : s.Color);
        if (Settings.ShowES && shield is { Maximum: > 0 })
        {
            Graphics.DrawBox(min, min + new Vector2(size.X * Math.Clamp(shield.Current / (float)shield.Maximum, 0f, 1f), size.Y * 0.33f), Shield);
        }
        if (s.Outline.Value >> 24 != 0) Graphics.DrawFrame(min - Vector2.One, max + Vector2.One, s.Outline, 1f, rounding);

        float scale = Graphics.Scale(s.TextSize), middle = y - s.TextSize / 2f;
        if (s.ShowPercents) Graphics.DrawText($"{MathF.Floor(life * 100f):0}", new Vector2(max.X + 3f, middle), s.PercentTextColor, scale);
        if (s.ShowHealthText)
        {
            Graphics.DrawText($"{e.Hp}/{e.MaxHp}", new Vector2(x, middle), life <= 0.1f ? s.HealthTextColorUnder10Percent : s.HealthTextColor, scale, FontAlign.Center);
        }
        if (s.ShowFloatingCombatDamage) DrawFloating(e.EntityId, e.Hp + (shield?.Current ?? 0), s, new Vector2(x, min.Y));
        if (Settings.ShowDebuffPanel) DrawDebuffs(e.EntityId, new Vector2(min.X, min.Y - Settings.DebuffPanelIconSize - 3f));

        void Bar(Vector2 to, uint color)
        {
            if (Settings.ImGuiRender || !Graphics.TryDrawTexture("healthbar.png", min, to, Vector2.Zero, Vector2.One, color)) Graphics.DrawBox(min, to, color, rounding);
        }
    }

    void DrawFloating(uint id, long life, UnitSettings s, Vector2 above)
    {
        long now = Environment.TickCount64;
        if (!_floating.TryGetValue(id, out Floating? f)) _floating[id] = f = new Floating { Life = life };
        if (f.Life != life) f.Lines.Insert(0, (now, life - f.Life));
        f.Life = life;
        f.Lines.RemoveAll(l => now - l.At > FloatingMs);
        if (f.Lines.Count > s.FloatingCombatStackSize) f.Lines.RemoveRange(s.FloatingCombatStackSize, f.Lines.Count - s.FloatingCombatStackSize);
        float scale = Graphics.Scale(s.FloatingCombatTextSize);
        for (int i = 0; i < f.Lines.Count; i++)
        {
            Graphics.DrawText($"{f.Lines[i].Change}", above - new Vector2(0f, (i + 1) * (s.FloatingCombatTextSize + 1f)),
                f.Lines[i].Change < 0 ? s.FloatingCombatDamageColor : s.FloatingCombatHealColor, scale, FontAlign.Center);
        }
    }

    void DrawDebuffs(uint id, Vector2 at)
    {
        float size = Settings.DebuffPanelIconSize, scale = Graphics.Scale(Settings.DebuffPanelIconSize * 3 / 4);
        foreach (var kind in GameController.Game.Buffs.GetBuffs(id).Select(b => (Buff: b, At: Array.FindIndex(Debuffs, d => b.BuffId.Contains(d.Part, StringComparison.OrdinalIgnoreCase))))
            .Where(b => b.At >= 0).GroupBy(b => b.At).OrderBy(g => g.Key))
        {
            var (_, letter, color) = Debuffs[kind.Key];
            int stacks = Math.Max(kind.Count(), kind.Max(b => b.Buff.Charges));
            Graphics.DrawBox(at, at + new Vector2(size), color, 2f);
            Graphics.DrawText(stacks > 1 ? $"{letter}{stacks}" : letter, at + new Vector2(size / 2f, size / 8f), Hud.White, scale, FontAlign.Center);
            at.X += size + 2f;
        }
    }
}
