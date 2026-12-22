using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>What loot rules ask about an item. ClassName: ItemClasses Id ("Body Armour", "StackableCurrency").</summary>
public sealed record ItemFacts(string Path, string BaseName, string ClassName, ItemRarity Rarity)
{
    static readonly HashSet<string> WeaponClasses =
    [
        "One Hand Mace", "Two Hand Mace", "One Hand Axe", "Two Hand Axe", "One Hand Sword", "Two Hand Sword", "Thrusting One Hand Sword",
        "Bow", "Claw", "Dagger", "Rune Dagger", "Sceptre", "Staff", "Warstaff", "Wand",
    ];

    public bool IsWeapon => WeaponClasses.Contains(ClassName);
    public bool IsIdentified { get; init; } = true;
    public bool IsElder { get; init; }
    public bool IsShaper { get; init; }
    public bool IsFractured { get; init; }
    public bool IsRgb { get; init; }
    public int ItemLevel { get; init; }
    public int Quality { get; init; }
    public int Sockets { get; init; }
    public int LargestLink { get; init; }
    public int MapTier { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }

    public static ItemFacts Of(GameController game, HoveredItemInfo item)
    {
        ItemDetails? details = game.Game.Inventory.GetItemDetails(item.EntityHandle);
        ItemSocketsInfo sockets = details?.Sockets ?? ItemSocketsInfo.Empty;
        ItemInfluenceFlags influences = details?.Influences ?? ItemInfluenceFlags.None;
        return new ItemFacts(item.MetadataPath, item.BaseName, game.ItemData.ClassOf(item.MetadataPath), item.Rarity)
        {
            IsIdentified = item.IsIdentified,
            IsElder = influences.HasFlag(ItemInfluenceFlags.Elder),
            IsShaper = influences.HasFlag(ItemInfluenceFlags.Shaper),
            IsFractured = details?.IsFractured ?? false,
            IsRgb = HasRgb(sockets),
            ItemLevel = Math.Max(item.ItemLevel, details?.ItemLevel ?? 0),
            Quality = details?.Quality ?? 0,
            Sockets = sockets.SocketCount,
            LargestLink = sockets.MaxLinkCount,
            MapTier = details?.MapTier is > 0 and var tier ? tier : TierOf(item.MetadataPath),
            Width = item.Width,
            Height = item.Height,
        };
    }

    /// <summary>"…/MapKeyTier12" is a tier 12 map without an area of its own.</summary>
    internal static int TierOf(string path) => path.IndexOf("/MapKeyTier", StringComparison.Ordinal) is >= 0 and var at && int.TryParse(path[(at + "/MapKeyTier".Length)..], out int tier) ? tier : 0;

    public bool IsMap => ClassName is "Map" or "MapKey";

    /// <summary>A red, a green and a blue socket in one link.</summary>
    public static bool HasRgb(ItemSocketsInfo sockets) => sockets.Sockets.GroupBy(s => s.Group)
        .Any(g => g.Select(s => s.ColorCode).Where("RGB".Contains).Distinct().Count() == 3);
}
