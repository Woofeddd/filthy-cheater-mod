using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

[Flags]
public enum ServerTopic { None = 0, SkillDps = 1, Preload = 2, Atlas = 4, Labyrinth = 8, Ping = 16, Radar = 32 }

/// <summary>The character panel's numbers of a skill on the bar. UsesPerSecond and FireDot: 0 where the skill has none.</summary>
public sealed record SkillDpsLine(int Slot, ushort Id, float Dps, float PerUse, float UsesPerSecond, float FireDot, bool ShowPerUse);

// The messages of the server half (PluginData.cs).
public sealed record PluginDataSubscribe(bool SkillDps, bool Preload, bool Atlas, int Labyrinth, bool Radar);
public sealed record PluginPing;
public sealed record PluginPong(List<int> OtherLevels);
public sealed record SkillDpsSnapshot(List<SkillDpsLine> Skills);
public sealed record PreloadSnapshot(string AreaId, List<uint> Types, List<string> Essences, bool Corrupted);
/// <summary>X, Y: the place on the Atlas, in the units of the game's table.</summary>
public sealed record AtlasNodeLine(string Area, string Name, int Tier, bool Unique, float X = 0f, float Y = 0f);
/// <summary>Completed and Bonus: Ids of WorldAreas.</summary>
public sealed record AtlasSnapshot(List<string> Completed, List<string> Bonus, List<AtlasNodeLine> Nodes);

/// <summary>A room of the day's Labyrinth: Links are indexes of rooms (-1: the way in or out), Izaro the number of his trial.</summary>
public sealed record LabyrinthRoom(string Area, string Name, int Section, float X, float Y, List<int> Links, List<string> Secrets, int Izaro);
public sealed record LabyrinthSnapshot(uint Seed, int Difficulty, List<LabyrinthRoom> Rooms);

/// <summary>A terrain tile: its .tdt file and the tag in it ("waypoint").</summary>
public sealed record RadarTile(string Path, string Tag);
/// <summary>In grid cells.</summary>
public sealed record RadarRoom(string Path, int X, int Y, int Width, int Height);
/// <summary>The area's terrain in tiles of 23 cells. Tiles: row by row, the index in Palette (or none).</summary>
public sealed record RadarSnapshot(string AreaId, int Width, int Height, List<RadarTile> Palette, int[] Tiles, List<RadarRoom> Rooms);
/// <summary>A <see cref="RadarSnapshot"/> as deflated JSON in Base64.</summary>
public sealed record PackedRadar(string Json)
{
    public RadarSnapshot? Unpack()
    {
        using var json = new System.IO.Compression.DeflateStream(new MemoryStream(Convert.FromBase64String(Json)), System.IO.Compression.CompressionMode.Decompress);
        return System.Text.Json.JsonSerializer.Deserialize<RadarSnapshot>(json);
    }
}

/// <summary>Data from the mod's server half. A plugin calls <see cref="Want"/> in every Tick for what it reads here.</summary>
public sealed class ServerData
{
    const long WantedForMs = 2000, AskAgainMs = 15000;
    readonly INetChannel _net;
    readonly List<IDisposable> _handlers = [];
    readonly Dictionary<ServerTopic, long> _wanted = [];
    ServerTopic _asked;
    int _askedLabyrinth;
    long _askedAt, _pingedAt;

    internal ServerData(IClientContext context)
    {
        _net = context.Net;
        _handlers.Add(_net.OnGameThread<SkillDpsSnapshot>(m => SkillDps = m.Skills ?? [], nameof(SkillDpsSnapshot)));
        _handlers.Add(_net.OnGameThread<PreloadSnapshot>(m => Preload = m, nameof(PreloadSnapshot)));
        _handlers.Add(_net.OnGameThread<AtlasSnapshot>(m => Atlas = m, nameof(AtlasSnapshot)));
        _handlers.Add(_net.OnGameThread<LabyrinthSnapshot>(m => Labyrinth = m, nameof(LabyrinthSnapshot)));
        _handlers.Add(_net.OnGameThread<PackedRadar>(m => Radar = m.Unpack(), nameof(PackedRadar)));
        _handlers.Add(_net.OnGameThread<PluginPong>(m =>
        {
            Ping = (int)Math.Clamp(Environment.TickCount64 - _pingedAt, 0, 99999);
            OtherLevels = m.OtherLevels ?? [];
        }, nameof(PluginPong)));
    }

    public IReadOnlyList<SkillDpsLine> SkillDps { get; private set; } = [];

    /// <summary>The area's object types as hashes (<see cref="TypeHash"/>), its essences ("Hatred") and whether a corrupted
    /// side area is in it; null: not known (yet).</summary>
    public PreloadSnapshot? Preload { get; private set; }

    public AtlasSnapshot? Atlas { get; private set; }

    /// <summary>The names and places of the area's terrain tiles and rooms; null: not known (yet).</summary>
    public RadarSnapshot? Radar { get; private set; }

    /// <summary>The day's layout for <see cref="LabyrinthDifficulty"/>.</summary>
    public LabyrinthSnapshot? Labyrinth { get; private set; }

    public void ForgetLabyrinth() => Labyrinth = null;

    /// <summary>1 Normal, 2 Cruel, 3 Merciless, 4 Eternal.</summary>
    public int LabyrinthDifficulty { get; set; } = 4;

    /// <summary>Milliseconds to the server and back, a frame included; null: no answer yet.</summary>
    public int? Ping { get; private set; }

    /// <summary>Character levels of the other players in the area.</summary>
    public IReadOnlyCollection<int> OtherLevels { get; private set; } = [];

    public void Want(ServerTopic topic) => _wanted[topic] = Environment.TickCount64 + WantedForMs;

    internal void AreaChange()
    {
        Preload = null;
        Radar = null;
        _askedAt = 0;
    }

    /// <summary>Tells the server what the running plugins want: at a change, and now and then in case it did not hear.</summary>
    internal void Update()
    {
        long now = Environment.TickCount64;
        ServerTopic want = _wanted.Where(w => w.Value > now).Aggregate(ServerTopic.None, (all, w) => all | w.Key);
        if (want.HasFlag(ServerTopic.Ping))
        {
            _pingedAt = now;
            _net.Send(new PluginPing(), nameof(PluginPing));
        }
        want &= ~ServerTopic.Ping;
        int labyrinth = want.HasFlag(ServerTopic.Labyrinth) ? LabyrinthDifficulty : 0;
        if (want == _asked && labyrinth == _askedLabyrinth && (want == ServerTopic.None || HasAll(want) || now - _askedAt < AskAgainMs) && _askedAt != 0) return;
        if (want == ServerTopic.None && _asked == ServerTopic.None) return;
        (_asked, _askedLabyrinth, _askedAt) = (want, labyrinth, now);
        _net.Send(new PluginDataSubscribe(want.HasFlag(ServerTopic.SkillDps), want.HasFlag(ServerTopic.Preload), want.HasFlag(ServerTopic.Atlas), labyrinth, want.HasFlag(ServerTopic.Radar)), nameof(PluginDataSubscribe));
    }

    bool HasAll(ServerTopic want) => (!want.HasFlag(ServerTopic.SkillDps) || SkillDps.Count > 0)
        && (!want.HasFlag(ServerTopic.Preload) || Preload is not null) && (!want.HasFlag(ServerTopic.Atlas) || Atlas is not null)
        && (!want.HasFlag(ServerTopic.Radar) || Radar is not null)
        && (!want.HasFlag(ServerTopic.Labyrinth) || Labyrinth?.Difficulty == LabyrinthDifficulty);

    internal void Dispose()
    {
        if (_asked != ServerTopic.None) _net.Send(new PluginDataSubscribe(false, false, false, 0, false), nameof(PluginDataSubscribe));
        foreach (IDisposable handler in _handlers) handler.Dispose();
    }

    /// <summary>The number the game knows an object type by: MurmurHash2 (seed 0) of its metadata path.</summary>
    public static uint TypeHash(string path)
    {
        const uint M = 0x5bd1e995;
        uint hash = (uint)path.Length;
        int at = 0;
        for (; path.Length - at >= 4; at += 4)
        {
            uint k = ((byte)path[at] | (uint)(byte)path[at + 1] << 8 | (uint)(byte)path[at + 2] << 16 | (uint)(byte)path[at + 3] << 24) * M;
            k ^= k >> 24;
            hash = hash * M ^ k * M;
        }
        int rest = path.Length - at;
        if (rest > 0)
        {
            for (int i = 0; i < rest; i++) hash ^= (uint)(byte)path[at + i] << (8 * i);
            hash *= M;
        }
        hash = (hash ^ hash >> 13) * M;
        return hash ^ hash >> 15;
    }
}
