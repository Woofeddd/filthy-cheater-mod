using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>Shape, color and text of a chest by its metadata path.</summary>
internal static class ChestRules
{
    const string Delve = "Metadata/Chests/DelveChests/";
    static readonly uint WhiteSmoke = Rgb(245, 245, 245), LightGray = Rgb(211, 211, 211), GreenYellow = Rgb(173, 255, 47), Orange = Rgb(255, 165, 0),
        OrangeRed = Rgb(255, 69, 0), Yellow = Rgb(255, 255, 0), Aqua = Rgb(0, 255, 255), Pink = Rgb(255, 192, 203), Magenta = Rgb(255, 0, 255),
        LightGreen = Rgb(144, 238, 144), ForestGreen = Rgb(34, 139, 34), Aquamarine = Rgb(127, 255, 212), Breach = Rgb(240, 100, 255);

    // Cells of the player's sprites.png.
    const int Jeweller = 1, Armoury = 2, Artisan = 3, Arsenal = 4, Cartographer = 5, Gemcutter = 6, Divination = 7, Strongbox = 8, Ellipse = 19, Ornate = 49, Arcanist = 50;

    static readonly (string Kind, int Sprite)[] StrongboxSprites =
    [
        ("StrongboxDivination", Divination), ("Large", Ornate), ("Ornate", Ornate), ("Armory", Armoury), ("Arsenal", Arsenal), ("Artisan", Artisan), ("Jeweller", Jeweller),
        ("Cartographer", Cartographer), ("Arcanist", Arcanist), ("Gemcutter", Gemcutter),
    ];

    // Part of the path after DelveChests/, first match wins. {0}: what follows the part.
    static readonly (string Part, IconShape Shape, int Sprite, uint Color, string Text)[] DelveRules =
    [
        ("PathCurrency", IconShape.Star, Arcanist, Orange, "Currency"), ("PathTrinkets", IconShape.Diamond, Jeweller, GreenYellow, "Jew"),
        ("PathArmour", IconShape.Square, Armoury, GreenYellow, "{0}"), ("PathWeapon", IconShape.Triangle, Artisan, GreenYellow, "{0}"),
        ("PathGeneric", IconShape.Square, Strongbox, GreenYellow, "{0}"),
        ("DelveAzuriteVein", IconShape.Hexagon, Divination, GreenYellow, "{name}"), ("DelveMiningSuppliesDynamite", IconShape.Triangle, Artisan, GreenYellow, "{name}"),
        ("DelveMiningSuppliesFlares", IconShape.Circle, Ellipse, Yellow, "{name}"),
        ("DynamiteWeapon", IconShape.Triangle, Arsenal, LightGray, "W {0}"), ("DynamiteTrinkets", IconShape.Diamond, Jeweller, GreenYellow, "J {0}"),
        ("DynamiteArmour", IconShape.Square, Armoury, LightGray, "A {0}"), ("DynamiteGeneric", IconShape.Square, Strongbox, WhiteSmoke, "G {0}"),
        ("DynamiteCurrency", IconShape.Star, Arcanist, Orange, "${0}"), ("Dynamite", IconShape.Hexagon, Cartographer, Aqua, "{name}"),
        ("DelveChestGem", IconShape.Diamond, Gemcutter, GreenYellow, "{path}"), ("Resonator", IconShape.Hexagon, Divination, Orange, "{path}"),
        ("DelveChestTrinkets", IconShape.Diamond, Jeweller, Yellow, "Jew {0}"), ("DelveChestMap", IconShape.Hexagon, Cartographer, Aqua, "Maps {0}"),
        ("DelveChestGenericDivination", IconShape.Hexagon, Divination, OrangeRed, "Div {0}"), ("DelveChestWeapon", IconShape.Triangle, Artisan, GreenYellow, "W {0}"),
        ("DelveChestGeneric", IconShape.Square, Strongbox, WhiteSmoke, "G {0}"), ("DelveChestArmour", IconShape.Square, Armoury, GreenYellow, "A {0}"),
        ("DelveChestCurrency", IconShape.Star, Arcanist, Yellow, "Cur {0}"),
    ];

    // The common ones; every other fossil is pink.
    static readonly HashSet<string> CommonFossils =
        ["Metallic", "Serrated", "Pristine", "Aetheric", "Scorched", "Frigid", "Dense", "Prismatic", "Jagged", "Aberrant", "Corroded", "Lucent"];

    static uint Rgb(byte r, byte g, byte b) => OverlayColors.Rgba(r, g, b);

    public static BaseIcon Build(WorldEntitySnapshot e, string name, IconsBuilderSettings settings, string? gameIcon)
    {
        string path = e.MetadataPath;
        name = Plain(name);
        var icon = new BaseIcon(e) { Size = settings.SizeChestIcon, Color = Hud.RarityColor(e.Rarity), Show = c => (c.Kind & WorldEntityKind.Opened) == 0 };
        if (path.Contains("BreachChest"))
        {
            bool big = path.Contains("Large");
            icon.Size = settings.SizeBreachChestIcon;
            Set(big ? IconShape.Hexagon : IconShape.Square, big ? Divination : Ornate, Breach, big ? "Big Breach" : "Breach chest");
        }
        else if (path.Contains("/Abyss/AbyssFinal")) Set(IconShape.Hexagon, Ornate, GreenYellow, name);
        else if (path.Contains("Metadata/Chests/AbyssChest")) Set(IconShape.Hexagon, Divination, GreenYellow, "");
        else if (path.Contains("Metadata/Chests/Incursion"))
        {
            Set(IconShape.Hexagon, Divination, OrangeRed, path.Replace("Metadata/Chests/IncursionChest", "").Replace("s/IncursionChest", ""));
        }
        else if (path.Contains("Fossil"))
        {
            string kind = name.Split(' ')[0];
            Set(IconShape.Hexagon, Divination, CommonFossils.Contains(kind) ? Aquamarine : Pink, kind, IconPriority.Critical);
        }
        else if (path.Contains("Metadata/Chests/Delve")) DelveChest();
        else if (path.Contains("Perandus")) Set(IconShape.Square, Ornate, LightGreen, name);
        else if (path.Contains("Metadata/Chests/StrongBoxes")) Set(IconShape.Square, StrongboxSprites.Where(b => path.Contains("StrongBoxes/" + b.Kind)).Select(b => b.Sprite).FirstOrDefault(Strongbox), icon.Color, name);
        else if (path.Contains("Metadata/Chests/Labyrinth/Labyrinth")) Set(IconShape.Hexagon, Divination, ForestGreen, path.Replace("Metadata/Chests/Labyrinth/Labyrinth", ""));
        else if (path.Contains("Metadata/Chests/SynthesisChests/Synthesis")) Set(IconShape.Hexagon, Divination, Aquamarine, path[(path.LastIndexOf('/') + 1)..], IconPriority.Critical);
        else if (path.Contains("Legion"))
        {
            icon.GameIcon = gameIcon;
            Set(IconShape.Hexagon, gameIcon is null ? Divination : 0, Hud.White, gameIcon?.Replace("Legion", "") ?? name, IconPriority.Critical);
        }
        else
        {
            icon.Size = settings.SizeSmallChestIcon;
            if (path.Contains("VaultTreasurePile")) Set(IconShape.Star, Arcanist, Yellow, "");
            else if (path.Contains("SideArea/SideAreaChest"))
            {
                (icon.GameIcon, icon.Tint) = ("LootFilterLargeRedDiamond", icon.Color);
                Set(IconShape.Square, 0, icon.Color, "");
            }
            else
            {
                (icon.GameIcon, icon.Tint) = ("LootFilterSmallCyanSquare", icon.Color);
                Set(IconShape.Square, 0, Aqua, "");
                icon.Show = c => settings.ShowSmallChest && (c.Kind & WorldEntityKind.Opened) == 0;
            }
        }
        return icon;

        void Set(IconShape shape, int sprite, uint color, string text, IconPriority priority = IconPriority.Medium) =>
            (icon.Shape, icon.Sprite, icon.Color, icon.Text, icon.Priority) = (shape, sprite, color, text, priority);

        void DelveChest()
        {
            string rest = path.Replace(Delve, "");
            Set(IconShape.Square, Ornate, GreenYellow, rest, IconPriority.High);
            foreach (var (part, shape, sprite, color, text) in DelveRules)
            {
                int found = rest.IndexOf(part, StringComparison.Ordinal);
                if (found < 0) continue;
                Set(shape, sprite, color, text.Replace("{0}", rest[(found + part.Length)..]).Replace("{name}", name).Replace("{path}", rest).Trim(), IconPriority.High);
                break;
            }
            if (rest.EndsWith("NoDrops", StringComparison.Ordinal)) icon.Text = "";
            if (rest.Contains("Resonator") && rest.EndsWith('3')) icon.Priority = IconPriority.Critical;
            if (rest.EndsWith('3') || rest.EndsWith("2_1", StringComparison.Ordinal)) icon.Color = Magenta;
        }
    }

    /// <summary>Without the game's markup: "&lt;rgb(1,2,3)&gt;{Name}" to "Name".</summary>
    static string Plain(string name)
    {
        int open = name.IndexOf('{'), close = name.LastIndexOf('}');
        return name.StartsWith('<') && open >= 0 && close > open ? name[(open + 1)..close] : name;
    }
}
