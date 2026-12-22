using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class AdvancedTooltipSettings : ISettings
{
    public ItemLevelSettings ItemLevel { get; set; } = new();
    public ItemModsSettings ItemMods { get; set; } = new();
    public WeaponDpsSettings WeaponDps { get; set; } = new();
    public ToggleNode Enable { get; set; } = new(false);
}

internal sealed class ItemLevelSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<int> TextSize { get; set; } = new(16, 10, 50);
    public ColorNode TextColor { get; set; } = new(255, 255, 0);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0, 230);
}

internal sealed class ItemModsSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    [Menu("Toggle key", "Turns the list of mods on and off. F9 in ExileApi, which is the MapHack's here.")]
    public HotkeyNode ToggleKey { get; set; } = new("");
    public RangeNode<int> ModTextSize { get; set; } = new(13, 10, 50);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0, 220);
    public ColorNode PrefixColor { get; set; } = new(136, 136, 255);
    public ColorNode SuffixColor { get; set; } = new(0, 206, 209);
    public ColorNode T1Color { get; set; } = new(255, 0, 255);
    public ColorNode T2Color { get; set; } = new(255, 255, 0);
    public ColorNode T3Color { get; set; } = new(0, 255, 0);
}

internal sealed class WeaponDpsSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public ColorNode TextColor { get; set; } = new(254, 192, 118);
    public RangeNode<int> DpsTextSize { get; set; } = new(16, 10, 50);
    public RangeNode<int> DpsNameTextSize { get; set; } = new(13, 10, 50);
    public ColorNode BackgroundColor { get; set; } = new(0, 0, 0, 220);
    public ColorNode DmgFireColor { get; set; } = new(150, 0, 0);
    public ColorNode DmgColdColor { get; set; } = new(54, 100, 146);
    public ColorNode DmgLightningColor { get; set; } = new(255, 215, 0);
    public ColorNode DmgChaosColor { get; set; } = new(208, 31, 144);
    [Menu("Physical damage color")]
    public ColorNode PhysicalDamageColor { get; set; } = new(255, 255, 255);
    [Menu("Elemental damage color", "Several elements at once.")]
    public ColorNode ElementalDamageColor { get; set; } = new(0, 255, 255);
}

/// <summary>Around the tooltip of the item under the mouse: item level, tier and range of every mod, a weapon's DPS.</summary>
internal sealed class AdvancedTooltip : BaseSettingsPlugin<AdvancedTooltipSettings>
{
    static readonly uint Gainsboro = Rgb(220, 220, 220);
    readonly List<(ItemModInfo Mod, ModRecord? Record, int Tier, int Total)> _mods = [];
    ItemDetails? _item;
    (nint, uint, int) _key;

    public AdvancedTooltip() => Description = "Item level, the tier and range of every mod, and a weapon's DPS at the tooltip of the item under the mouse.";

    static uint Rgb(byte r, byte g, byte b) => OverlayColors.Rgba(r, g, b);

    public override void OnLoad()
    {
        Settings.ItemMods.ToggleKey.OnPressed += () =>
        {
            if (Settings.Enable) Settings.ItemMods.Enable.Value = !Settings.ItemMods.Enable;
        };
    }

    public override void Tick()
    {
        if (GameController.Game.Hover.HoveredItem is not { } hovered)
        {
            (_item, _key) = (null, default);
            return;
        }
        if (_key == (hovered.EntityHandle, hovered.ItemId, GameController.ItemTooltipVersion)) return;
        _key = (hovered.EntityHandle, hovered.ItemId, GameController.ItemTooltipVersion);
        _mods.Clear();
        _item = GameController.Game.Inventory.GetItemDetails(hovered.EntityHandle);
        if (_item is null) return;
        IReadOnlySet<string> tags = GameController.ItemData.TagsOf(_item.MetadataPath);
        foreach (ItemModInfo mod in _item.EnchantMods.Concat(_item.ImplicitMods).Concat(_item.ExplicitMods).Concat(_item.FracturedMods).Concat(_item.CraftedMods).DistinctBy(m => (m.Kind, m.Id)))
        {
            var (tier, total) = mod.GenerationType is 1 or 2 ? GameController.ItemData.TierOf(mod.Id, tags) : (-1, 0);
            _mods.Add((mod, GameController.ItemData.Mod(mod.Id), tier, total));
        }
    }

    public override void Render()
    {
        if (_item is null || !GameController.TryGetItemTooltip(out Vector2 min, out Vector2 max)) return;
        ItemModsSettings settings = Settings.ItemMods;
        float x = min.X + 20f;
        for (int tier = 1; tier <= 3; tier++)
        {
            // Drawn, not a letter: LECE's fonts have no star.
            for (int i = _mods.Count(m => m.Tier == tier); i > 0; i--, x += 14f) BaseIcon.Draw(Graphics, IconShape.Star, new Vector2(x, min.Y + 62f), 11f, TierColor(tier, Gainsboro));
        }
        if (Settings.ItemLevel.Enable)
        {
            float scale = Graphics.Scale(Settings.ItemLevel.TextSize);
            string level = _item.ItemLevel.ToString();
            Graphics.DrawBackground("menu-colors.png", min - new Vector2(2f), min + Graphics.MeasureText(level, scale) + new Vector2(6f, 4f), Settings.ItemLevel.BackgroundColor);
            Graphics.DrawText(level, min + new Vector2(2f), Settings.ItemLevel.TextColor, scale);
        }
        if (settings.Enable && _mods.Count > 0) DrawMods(min, max);
        if (Settings.WeaponDps.Enable && _item.AttackTimeMs > 0) DrawDps(new Vector2(max.X, min.Y));
    }

    uint TierColor(int tier, uint otherwise) => tier switch
    {
        1 => Settings.ItemMods.T1Color,
        2 => Settings.ItemMods.T2Color,
        3 => Settings.ItemMods.T3Color,
        _ => otherwise,
    };

    void DrawMods(Vector2 min, Vector2 max)
    {
        ItemModsSettings settings = Settings.ItemMods;
        float scale = Graphics.Scale(settings.ModTextSize), line = Graphics.MeasureText("0", scale).Y;
        float height = _mods.Sum(m => line * (1 + Stats(m.Mod, m.Record).Count()) + 4f) + 8f;
        // Below the tooltip; above it where that would leave the screen.
        float top = max.Y + 5f + height <= Graphics.ScreenSize.Y ? max.Y + 5f : MathF.Max(0f, min.Y - 5f - height);
        Graphics.DrawBox(new Vector2(min.X + 1f, top), new Vector2(max.X, top + height), settings.BackgroundColor);
        var at = new Vector2(min.X + 10f, top + 4f);
        foreach (var (mod, record, tier, total) in _mods)
        {
            var (kind, color) = mod.GenerationType switch
            {
                1 => ("[P]", settings.PrefixColor.Value),
                2 => ("[S]", settings.SuffixColor.Value),
                3 => ("[U]", Rgb(255, 140, 0)),
                5 => ("[C]", Rgb(220, 20, 60)),
                10 => ("[E]", Rgb(255, 0, 255)),
                _ => ("[?]", Rgb(211, 211, 211)),
            };
            float left = at.X + Graphics.DrawText(kind, at, color, scale).X;
            string text = tier > 0 ? $" T{tier}({total}) " : " ";
            left += Graphics.DrawText(text, at with { X = left }, color, scale).X;
            Graphics.DrawText(mod.Name.Length > 0 ? mod.Name : mod.Id, at with { X = left }, TierColor(tier, color), scale);
            at.Y += line;
            foreach (var (value, stat) in Stats(mod, record))
            {
                Graphics.DrawText(value.ToString("+0;-0;0"), at with { X = at.X + 50f }, Gainsboro, scale, FontAlign.Right);
                Graphics.DrawText(stat, at with { X = at.X + 58f }, Gainsboro, scale);
                at.Y += line;
            }
            at.Y += 4f;
        }
    }

    static IEnumerable<(int Value, string Text)> Stats(ItemModInfo mod, ModRecord? record) => record is null ? []
        : mod.Values.Zip(record.Stats).Where(s => s.Second.Min != 0 || s.Second.Max != 0)
            .Select(s => (s.First, (s.Second.Min == s.Second.Max ? "" : $"[{s.Second.Min}-{s.Second.Max}] ") + s.Second.Name.Replace('_', ' ')));

    void DrawDps(Vector2 corner)
    {
        WeaponDpsSettings settings = Settings.WeaponDps;
        ItemDetails item = _item!;
        (float Damage, uint Color)[] elements =
        [
            (item.FireDamageMin + item.FireDamageMax, settings.DmgFireColor), (item.ColdDamageMin + item.ColdDamageMax, settings.DmgColdColor),
            (item.LightningDamageMin + item.LightningDamageMax, settings.DmgLightningColor), (item.ChaosDamageMin + item.ChaosDamageMax, settings.DmgChaosColor),
        ];
        float speed = item.AttacksPerSecond / 2f, physical = (item.PhysicalDamageMin + item.PhysicalDamageMax) * speed, elemental = elements.Sum(e => e.Damage) * speed;
        uint color = elements.Count(e => e.Damage > 0f) == 1 ? elements.First(e => e.Damage > 0f).Color : settings.ElementalDamageColor;
        (float Value, uint Color)[] lines = [.. new[] { (physical, settings.PhysicalDamageColor.Value), (elemental, color), (physical + elemental, Hud.White) }.Where(l => l.Item1 > 0f)];
        if (lines.Length == 0) return;
        float scale = Graphics.Scale(settings.DpsTextSize), line = Graphics.MeasureText("0", scale).Y, small = Graphics.Scale(settings.DpsNameTextSize);
        Vector2 at = corner + new Vector2(-8f, 2f);
        Graphics.DrawBackground("preload-end.png", corner - new Vector2(80f, 2f), corner + new Vector2(0f, line * lines.Length + Graphics.MeasureText("0", small).Y + 4f), settings.BackgroundColor);
        foreach (var (value, valueColor) in lines)
        {
            Graphics.DrawText(value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture), at, valueColor, scale, FontAlign.Right);
            at.Y += line;
        }
        Graphics.DrawText("dps", at, settings.TextColor, small, FontAlign.Right);
    }
}
