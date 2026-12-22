using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;
using GameServer.Data.Ggpk;
using GameServer.Data.Terrain.Generation;
using GameServer.Modding;

namespace FilthyCheater;

/// <summary>
/// What client plugins need and the game's client does not know (client/Core/ServerData.cs): the panel damage of the skills
/// on the bar, the object types and essences of the area, its terrain tiles and rooms, the completed Atlas maps, the day's Labyrinth. Sent only to players whose client asks, and only
/// when it changed.
/// </summary>
sealed class PluginData : IDisposable
{
    const string SubscribeMessageType = "PluginDataSubscribe", PingMessageType = "PluginPing";
    const long IntervalMs = 1000;
    const int MaxObjectTypes = 4000; // a ruleset packet ends at 64 KB

    sealed class Subscription
    {
        public bool SkillDps, Preload, Atlas, Radar;
        public AreaLayout? RadarOf; // the layout last sent for Radar
        public int Labyrinth; // 1 Normal to 4 Eternal, 0: not wanted
        public long NextMs;
        public readonly ConcurrentDictionary<string, string> Sent = [];
    }

    readonly IModContext _mod;
    readonly List<IDisposable> _hooks = [];
    readonly ConcurrentDictionary<Player, Subscription> _subscribers = new();
    readonly Lazy<Dictionary<string, string[]>> _nodeAreas = new(ReadNodeAreas);
    readonly Lazy<object[]> _atlasNodes = new(ReadAtlasNodes);

    public PluginData(IModContext mod)
    {
        _mod = mod;
        string id = mod.Manifest.Id;
        _hooks.Add(Client.OnRuleset(id, Client.DefaultRulesetId, OnRuleset));
        _hooks.Add(GameEvents.AreaTick.Add(id, GameEvents.Always(Tick)));
        _hooks.Add(GameEvents.PlayerLeaving.Add(id, (player, _) =>
        {
            _subscribers.TryRemove(player, out Subscription? _);
            return Task.CompletedTask;
        }));
    }

    public void Dispose()
    {
        foreach (IDisposable hook in _hooks) hook.Dispose();
        _subscribers.Clear();
    }

    Task<bool> OnRuleset(IClientChannel channel, ReadOnlyMemory<byte> payload)
    {
        if (!Envelope.TryDecode(payload.Span, out string name, out string type, out string json)
            || name != Envelope.Channel) return Task.FromResult(false);
        if (type == PingMessageType) return Answer(channel);
        if (type != SubscribeMessageType) return Task.FromResult(false);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            var subscription = new Subscription { SkillDps = Wants("skillDps"), Preload = Wants("preload"), Atlas = Wants("atlas"), Radar = Wants("radar") };
            if (Property("labyrinth") is { ValueKind: JsonValueKind.Number } lab && lab.TryGetInt32(out int difficulty) && difficulty is >= 1 and <= 4)
            {
                subscription.Labyrinth = difficulty;
            }
            if (subscription is { SkillDps: false, Preload: false, Atlas: false, Radar: false, Labyrinth: 0 }) _subscribers.TryRemove(channel.Player, out _);
            else _subscribers[channel.Player] = subscription;

            bool Wants(string topic) => Property(topic) is { ValueKind: JsonValueKind.True };

            JsonElement? Property(string name) => doc.RootElement.ValueKind != JsonValueKind.Object ? null
                : doc.RootElement.EnumerateObject().Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => (JsonElement?)p.Value).FirstOrDefault();
        }
        catch (JsonException) { }
        return Task.FromResult(true);
    }

    /// <summary>The client measures the time until the answer; it holds the levels of the others in the area.</summary>
    static async Task<bool> Answer(IClientChannel channel)
    {
        Player player = channel.Player;
        int[] levels = [.. player.Instance.InGamePlayers().Where(p => p.Id != player.Id).Select(p => p.Pools?.Level ?? 0).Where(l => l > 0)];
        string json = JsonSerializer.Serialize(new { OtherLevels = levels });
        if (channel.Connected) await channel.SendRuleset(Client.DefaultRulesetId, Envelope.Encode("PluginPong", json), log: null).ConfigureAwait(false);
        return true;
    }

    async Task Tick(Player player, double dt)
    {
        _ = dt;
        if (!_subscribers.TryGetValue(player, out Subscription? to)) return;
        if (player.Closed || !player.HasClient || player.LeavingArea)
        {
            _subscribers.TryRemove(player, out _);
            return;
        }
        long now = Environment.TickCount64;
        if (player.Paused || now < to.NextMs) return;
        to.NextMs = now + IntervalMs;
        try
        {
            if (to.SkillDps && SkillDps(player) is { } skills) await Send(player, to, "SkillDpsSnapshot", new { Skills = skills });
            if (to.Preload) await Send(player, to, "PreloadSnapshot", Preload(player));
            if (to.Radar && to.RadarOf != player.Layout)
            {
                await Send(player, to, "PackedRadar", new { Json = Pack(Radar(player.Layout)) });
                to.RadarOf = player.Layout;
            }
            if (to.Atlas) await Send(player, to, "AtlasSnapshot", Atlas(player));
            if (to.Labyrinth > 0 && Labyrinth(to.Labyrinth) is { } labyrinth) await Send(player, to, "LabyrinthSnapshot", labyrinth);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _subscribers.TryRemove(player, out _);
            _mod.Log($"plugin-data: stopped for a disconnected client ({e.Message})");
        }
    }

    static async Task Send(Player player, Subscription to, string type, object message)
    {
        string json = JsonSerializer.Serialize(message);
        if (to.Sent.TryGetValue(type, out string? before) && before == json) return;
        var client = Client.For(player);
        if (!client.Connected) return;
        await client.SendRuleset(Client.DefaultRulesetId, Envelope.Encode(type, json), log: null).ConfigureAwait(false);
        to.Sent[type] = json;
    }

    /// <summary>The numbers the character panel shows, of the skills on the bar, as the server last sent them to the client;
    /// null: being worked out.</summary>
    static List<object>? SkillDps(Player player)
    {
        if (player.PlayerSkillsCache is not { } skills || player.Character.Name is not { } character) return null;
        var lines = new List<object>();
        var save = CharacterSaves.Load(character);
        ushort[] bar = Game.SkillBarIds(player, CharacterSaves.SkillBarForSet(save, Game.ItemsOf(player).WeaponSet));
        for (int slot = 0; slot < bar.Length; slot++)
        {
            if (bar[slot] == 0 || skills.FirstOrDefault(s => s.Id == bar[slot]) is not { Stats: { } stats }) continue;
            lines.Add(new
            {
                Slot = slot,
                Id = bar[slot],
                Dps = Of(Stat.HundredTimesDamagePerSecond) / 100f,
                PerUse = Of(Stat.DisplayHundredTimesDamagePerSkillUse) / 100f,
                UsesPerSecond = Of(Stat.HundredTimesAttacksPerSecond) / 100f,
                FireDot = Of(Stat.IntermediaryFireSkillDotDamageToDealPerMinute) / 60f,
                ShowPerUse = Of(Stat.BaseSkillShowAverageDamageInsteadOfDps) != 0,
            });

            int Of(uint stat)
            {
                foreach (var (key, value) in stats) if (key == stat) return value;
                return 0;
            }
        }
        return lines;
    }

    /// <summary>What the area made the client load, as the hashes the game knows object types by.</summary>
    static object Preload(Player player)
    {
        var types = new HashSet<uint>(player.Area.PreloadedObjectTypes.Keys);
        var essences = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (_, type, blob) in player.Area.Objects.SnapshotCreates())
        {
            types.Add(type);
            if (type == Monolith) essences.UnionWith(EssencesOf(blob).Select(h => EssenceNames.Value.GetValueOrDefault(h)).OfType<string>());
        }
        foreach (SpawnedMonster m in player.Area.Monsters.Values.Concat(MonsterEmerge.Buried(player).Values))
        {
            if (m.Variety?.Id is { Length: > 0 } id) types.Add(InstanceEntities.ObjectTypeHash(id));
        }
        IReadOnlyList<ushort> sideAreas = AreaTransitionCatalog.VaalSideAreasOf(player.Layout.Hash);
        return new
        {
            AreaId = player.Layout.Id ?? "",
            Types = types.Order().Take(MaxObjectTypes),
            Essences = essences,
            Corrupted = player.Layout.AreaTransitions.Any(t => sideAreas.Contains(t.Transition.DestinationHash16)),
        };
    }

    /// <summary>A packet ends at 64 KB, a large area's tiles are more: deflated they are about a tenth.</summary>
    internal static string Pack(object message)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) JsonSerializer.Serialize(deflate, message);
        return Convert.ToBase64String(packed.ToArray());
    }

    static readonly Lock TileFilesGate = new();
    static readonly TerrainCache TileFiles = new(path => GamePack.Default.TryRead(path));

    /// <summary>The names of the terrain's tiles (their .tdt file and the tag in it) and where they are, and the rooms. Tiles:
    /// for each tile, row by row, the index in Palette or 0xFFFF.</summary>
    internal static object Radar(AreaLayout layout)
    {
        const int Cells = 23, None = 0xFFFF;
        if (layout.Level is not { TileAt: { } tileAt } level) return new { AreaId = layout.Id ?? "", Width = 0, Height = 0, Palette = Array.Empty<object>(), Tiles = Array.Empty<int>(), Rooms = Array.Empty<object>() };
        int width = level.Width / Cells, height = level.Height / Cells;
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] tiles = new int[width * height];
        for (int i = 0; i < tiles.Length; i++)
        {
            int at = None;
            if (tileAt(i % width * Cells, i / width * Cells) is { } path && !index.TryGetValue(path, out at)) index[path] = at = index.Count;
            tiles[i] = at;
        }
        lock (TileFilesGate)
        {
            return new
            {
                AreaId = layout.Id ?? "",
                Width = width,
                Height = height,
                Palette = index.Keys.Select(p => new { Path = p, Tag = TileFiles.Tile(p)?.Tag ?? "" }).ToArray(),
                Tiles = tiles,
                Rooms = level.Rooms.Select(r => (r.Path, r.X, r.Y, Turned: (r.Code & 1) != 0, r.Width, r.Height))
                    .Select(r => new { r.Path, r.X, r.Y, Width = r.Turned ? r.Height : r.Width, Height = r.Turned ? r.Width : r.Height }).ToArray(),
            };
        }
    }

    static readonly uint Monolith = InstanceEntities.ObjectTypeHash("Metadata/MiscellaneousObjects/Monolith");

    /// <summary>Essences HASH32 to "Hatred".</summary>
    static readonly Lazy<Dictionary<uint, string>> EssenceNames = new(() =>
    {
        ClientTable types = ClientTables.Table("EssenceType");
        return ClientTables.Table("Essences").Where(e => e.IntOrNull("EssenceTypeKey") is not null)
            .ToDictionary(e => e.UInt("HASH32"), e => types[e.Int("EssenceTypeKey")].Text("Id") ?? "");
    });

    /// <summary>The essence hashes in a monolith's create blob (MonolithObject.Blob): 27 fixed bytes, their number, then they.</summary>
    internal static IEnumerable<uint> EssencesOf(byte[] blob)
    {
        const int Count = 27;
        for (int i = 0, at = Count + 1; blob.Length > Count && i < blob[Count] && at + 4 <= blob.Length; i++, at += 4) yield return BitConverter.ToUInt32(blob, at);
    }

    /// <summary>The maps on the Atlas with their tier, the world area ids of the completed ones, and of those with their bonus.
    /// The keys are the Atlas module's (AtlasProgress): read here, never written, so that the mod does not depend on it.</summary>
    object Atlas(Player player)
    {
        ISavedData data = Program.WorldOf(player).AccountData;
        string? completed = data.Get("completed");
        return new { Completed = Areas(completed), Bonus = Areas(data.Get("atlas.bonusCompleted") ?? completed), Nodes = _atlasNodes.Value };

        string[] Areas(string? nodes) => [.. (nodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(n => _nodeAreas.Value.GetValueOrDefault(n) ?? []).Distinct().Order(StringComparer.Ordinal)];
    }

    /// <summary>Today's rooms with their place on the map, neighbours and secrets; null: the server has no layout.</summary>
    static object? Labyrinth(int difficulty)
    {
        uint seed = LabyrinthDay.Seed;
        LabyrinthDay.Day day;
        try { day = LabyrinthDay.For(seed, difficulty); }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { return null; }
        var layout = ClientTables.Table("LabyrinthSectionLayout");
        var secrets = ClientTables.Table("LabyrinthSecrets");
        var areas = ClientTables.Table("WorldAreas");
        var rooms = day.Layout.Nodes.Select((node, i) => new
        {
            Area = day.Areas[i] ?? "",
            Name = day.Areas[i] is { } area ? areas.First("Id", area)?.Text("Name") ?? "" : "",
            node.Section,
            X = layout[node.Row].Real("Float0"),
            Y = layout[node.Row].Real("Float1"),
            node.Links,
            Secrets = new[] { node.Secret1, node.Secret2 }.Where(s => s >= 0 && s < secrets.Count).Select(s => secrets[s].Text("Id2") ?? "").Where(s => s.Length > 0),
            Izaro = node.SectionEnd,
        });
        return new { Seed = seed, Difficulty = difficulty, Rooms = rooms.ToArray() };
    }

    static object[] ReadAtlasNodes()
    {
        if (!ClientTables.Has("AtlasNode") || !ClientTables.Has("WorldAreas")) return [];
        var areas = ClientTables.Table("WorldAreas");
        return [.. ClientTables.Table("AtlasNode").Where(n => n.BoolOrNull("NotOnAtlas") != true && n.IntOrNull("Area1") is { } a && a >= 0 && a < areas.Count)
            .Select(n => (Node: n, Area: areas[n.Int("Area1")]))
            .Select(n => new { Area = n.Area.Text("Id") ?? "", Name = n.Area.Text("Name") ?? "", Tier = n.Node.Int("Tier"), Unique = n.Node.BoolOrNull("IsUniqueMap") == true, X = n.Node.Real("__col5"), Y = n.Node.Real("__col6") })];
    }

    static Dictionary<string, string[]> ReadNodeAreas()
    {
        var nodes = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!ClientTables.Has("AtlasNode") || !ClientTables.Has("WorldAreas")) return nodes;
        var areas = ClientTables.Table("WorldAreas");
        foreach (var row in ClientTables.Table("AtlasNode"))
        {
            nodes[row.Text("Id") ?? ""] = [.. new[] { "Area1", "Area2" }.Select(c => row.IntOrNull(c) ?? -1)
                .Where(i => i >= 0 && i < areas.Count).Select(i => areas[i].Text("Id") ?? "").Where(a => a.Length > 0)];
        }
        return nodes;
    }
}
