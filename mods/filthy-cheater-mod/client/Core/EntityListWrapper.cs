using LocalExile.Client.Sdk.Engine;
using FilthyCheater.Client;

namespace FilthyCheater.Core;

/// <summary>Everything the client knows in the area, read once for all plugins (Core > Entites FPS).</summary>
public sealed class EntityListWrapper
{
    readonly IWorldService _world;
    readonly Dictionary<uint, bool> _hostile = [];
    readonly Dictionary<uint, string> _names = [];
    readonly Dictionary<Type, Dictionary<uint, object>> _hudComponents = [];
    Dictionary<uint, WorldEntitySnapshot> _entities = [];

    internal EntityListWrapper(IWorldService world) => _world = world;

    /// <summary>As of the last update; ask <c>GameController.Game.World.GetEntityPosition</c> for a live position.</summary>
    public IReadOnlyCollection<WorldEntitySnapshot> Entities => _entities.Values;

    /// <summary>Counts the updates: unchanged means Entities is unchanged.</summary>
    public uint EntitiesVersion { get; private set; }

    public WorldEntitySnapshot? Player { get; internal set; }

    internal int CachedNames => _names.Count;
    internal int CachedHostility => _hostile.Count;

    internal event Action<WorldEntitySnapshot>? EntityAdded;
    internal event Action<WorldEntitySnapshot>? EntityRemoved;

    internal void Update()
    {
        Dictionary<uint, WorldEntitySnapshot> before = _entities;
        var now = new Dictionary<uint, WorldEntitySnapshot>(before.Count);
        foreach (WorldEntitySnapshot e in _world.GetEntities(new WorldEntityQuery(ExcludedKind: WorldEntityKind.ClientOnly))) now[e.EntityId] = e;
        _entities = now;
        EntitiesVersion++;
        foreach (WorldEntitySnapshot e in before.Values)
        {
            if (!now.ContainsKey(e.EntityId)) EntityRemoved?.Invoke(e);
        }
        foreach (WorldEntitySnapshot e in now.Values)
        {
            if (!before.ContainsKey(e.EntityId)) EntityAdded?.Invoke(e);
        }
    }

    /// <summary>New area: entity ids start over.</summary>
    internal void Clear()
    {
        Dictionary<uint, WorldEntitySnapshot> before = _entities;
        _entities = [];
        EntitiesVersion++;
        foreach (WorldEntitySnapshot e in before.Values) EntityRemoved?.Invoke(e);
        _hostile.Clear();
        _names.Clear();
        _hudComponents.Clear();
    }

    /// <summary>Something a plugin keeps with an entity, one per type, until the area changes: also when the entity is out of
    /// sight. Other plugins can read it.</summary>
    public void SetHudComponent<T>(uint entityId, T component) where T : class
    {
        if (!_hudComponents.TryGetValue(typeof(T), out Dictionary<uint, object>? all)) _hudComponents[typeof(T)] = all = [];
        all[entityId] = component;
    }

    public T? GetHudComponent<T>(uint entityId) where T : class =>
        _hudComponents.TryGetValue(typeof(T), out Dictionary<uint, object>? all) ? all.GetValueOrDefault(entityId) as T : null;

    public IEnumerable<T> HudComponents<T>() where T : class =>
        _hudComponents.TryGetValue(typeof(T), out Dictionary<uint, object>? all) ? all.Values.Cast<T>() : [];

    public void ClearHudComponents<T>() where T : class => _hudComponents.Remove(typeof(T));

    public WorldEntitySnapshot? GetEntityById(uint entityId) => _entities.GetValueOrDefault(entityId);

    /// <summary>Hostile monsters within <paramref name="cells"/> grid cells of the player.</summary>
    public IEnumerable<WorldEntitySnapshot> Enemies(float cells, bool dead = false)
    {
        if (Player is not { } player) yield break;
        foreach (WorldEntitySnapshot e in _entities.Values)
        {
            if (e.IsMonster && !e.IsPlayer && (e.Kind & WorldEntityKind.Npc) == 0 && (dead || (e.IsAlive && e.Hp > 0))
                && Distance(e) <= cells && IsHostile(e)) yield return e;
        }
    }

    /// <summary>Grid cells from the player.</summary>
    public float Distance(WorldEntitySnapshot e) =>
        Player is { } p ? MathF.Sqrt((e.GridX - p.GridX) * (e.GridX - p.GridX) + (e.GridY - p.GridY) * (e.GridY - p.GridY)) : float.MaxValue;

    /// <summary>The name in game, or the end of the metadata path.</summary>
    public string GetName(WorldEntitySnapshot e)
    {
        if (_names.TryGetValue(e.EntityId, out string? name)) return name;
        name = _world.GetEntityExtra(e.EntityId)?.DisplayName?.Trim();
        if (!string.IsNullOrEmpty(name)) name = Hud.PlainLabel(name).Trim();
        if (string.IsNullOrEmpty(name)) name = e.MetadataPath[(e.MetadataPath.LastIndexOf('/') + 1)..];
        return _names[e.EntityId] = name;
    }

    /// <summary>Hostile by metadata and team flags.</summary>
    public bool IsHostile(WorldEntitySnapshot e)
    {
        if (_hostile.TryGetValue(e.EntityId, out bool cached)) return cached;
        bool hostile = !IsFriendlyMetadata(e.MetadataPath);
        if (hostile && _world.GetEntityExtra(e.EntityId) is { } extra)
        {
            // LocalExile team contract: Team==1 is hostile; bit 15 (0x8000) is AlliedMinion;
            // Team==0 is player/friendly; Team==70 is mercenary.
            hostile = (extra.TeamFlags & 0x8000u) == 0 && (extra.TeamFlags & 0x7FFFu) == 1u;
        }
        return _hostile[e.EntityId] = hostile;
    }

    static bool IsFriendlyMetadata(string? path)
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
