using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>Which monsters count as enemies, shared by the MapHack, Auto Keys and Combat overlays.</summary>
internal static class Monsters
{
    /// <summary>Hostile by metadata and team flags; cached per entity (the caller owns and clears the cache per area).</summary>
    public static bool IsHostile(IWorldService world, WorldEntitySnapshot e, Dictionary<uint, bool> cache)
    {
        if (cache.TryGetValue(e.EntityId, out bool cached)) return cached;

        bool hostile = true;
        if (IsFriendlyMetadata(e.MetadataPath))
        {
            hostile = false;
        }
        else
        {
            WorldEntityExtraInfo? extra = world.GetEntityExtra(e.EntityId);
            if (extra is not null)
            {
                // LocalExile team contract: Team==1 is hostile; bit 15 (0x8000) is AlliedMinion;
                // Team==0 is player/friendly; Team==70 is mercenary.
                uint flags = extra.TeamFlags;
                hostile = (flags & 0x8000u) == 0 && (flags & 0x7FFFu) == 1u;
            }
        }

        if (cache.Count > 4096) cache.Clear();
        cache[e.EntityId] = hostile;
        return hostile;
    }

    /// <summary>Living hostile monsters the client knows within <paramref name="maxCells"/> grid cells of the player.</summary>
    public static IReadOnlyList<WorldEntitySnapshot> Near(IWorldService world, WorldEntitySnapshot player, float maxCells,
        Dictionary<uint, bool> cache)
    {
        IReadOnlyList<WorldEntitySnapshot> all = world.GetEntities(new WorldEntityQuery(
            RequiredKind: WorldEntityKind.Monster | WorldEntityKind.Alive,
            ExcludedKind: WorldEntityKind.Player | WorldEntityKind.Npc | WorldEntityKind.ClientOnly));
        var near = new List<WorldEntitySnapshot>();
        float max2 = maxCells * maxCells;
        foreach (WorldEntitySnapshot e in all)
        {
            float dx = e.GridX - player.GridX, dy = e.GridY - player.GridY;
            if (e.Hp > 0 && dx * dx + dy * dy <= max2 && IsHostile(world, e, cache)) near.Add(e);
        }
        return near;
    }

    public static bool IsFriendlyMetadata(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return path.Contains("Metadata/Characters/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Metadata/NPC/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Minion", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Totem", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Summoned", StringComparison.OrdinalIgnoreCase)
            || path.Contains("RaisedZombie", StringComparison.OrdinalIgnoreCase)
            || path.Contains("RaisedSkeleton", StringComparison.OrdinalIgnoreCase)
            || path.Contains("AnimatedWeapon", StringComparison.OrdinalIgnoreCase)
            || path.Contains("AnimatedArmour", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Mercenary", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Companion", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Mirage", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Decoy", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Brand", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Pets/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Traps/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Mines/", StringComparison.OrdinalIgnoreCase);
    }
}
