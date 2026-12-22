using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

namespace FilthyCheater;

/// <summary>
/// Phase 2 server-side hostile monster broadcaster for the MapHack client overlay.
/// Uses LocalExile's built-in <see cref="Client.OnRuleset"/> / <see cref="IClientChannel.SendRuleset"/>
/// (<c>0x02CA</c> / <c>0x02C9</c> slot <c>0xA0</c>) with LECE <c>NMOD</c> framing; no packets for unsubscribed players.
/// </summary>
sealed class MapMobs : IDisposable
{
    private const string SubscribeMessageType = "MapMobsSubscribe";
    private const string SnapshotMessageType = "MapMobsSnapshot";

    private const long BroadcastIntervalMs = 1000;
    private const int MaxPayloadJsonBytes = 56_000; // Safe margin under PoE's 65,535 B ruleset packet limit.

    private sealed class SubscriptionState
    {
        public long LastSentMs;
        public string LastAreaId = string.Empty;
        public int LastSentCount = -1;
    }

    private readonly IModContext _mod;
    private readonly List<IDisposable> _hooks = [];
    private readonly ConcurrentDictionary<Player, SubscriptionState> _subscribers = new();
    private volatile bool _disposed;

    public MapMobs(IModContext mod)
    {
        _mod = mod;
        string id = mod.Manifest.Id;
        _hooks.Add(Client.OnRuleset(id, Client.DefaultRulesetId, OnRuleset));
        _hooks.Add(GameEvents.AreaTick.Add(id, GameEvents.Always(Tick)));
        _hooks.Add(GameEvents.PlayerLeaving.Add(id, OnPlayerLeaving));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _subscribers.Clear();
        for (int i = _hooks.Count - 1; i >= 0; i--)
        {
            try { _hooks[i].Dispose(); } catch { }
        }
        _hooks.Clear();
    }

    private Task OnPlayerLeaving(Player player, string reason)
    {
        _ = reason;
        _subscribers.TryRemove(player, out _);
        return Task.CompletedTask;
    }

    private async Task<bool> OnRuleset(IClientChannel channel, ReadOnlyMemory<byte> payload)
    {
        if (_disposed || !Envelope.TryDecode(payload.Span, out string envChannel, out string messageType, out string json))
        {
            return false;
        }

        // The LECE client works without a ServerHandshake (LECE ClientHostRuntime only re-sends its ClientHandshake, backing
        // off to every 10 s): never answer it, so a real LECE server bridge stays the only one that does.
        if (!string.Equals(envChannel, Envelope.Channel, StringComparison.Ordinal)
            || !string.Equals(messageType, SubscribeMessageType, StringComparison.Ordinal))
        {
            return false;
        }

        bool enabled = ParseEnabledFlag(json);
        Player player = channel.Player;
        if (enabled)
        {
            var state = _subscribers.GetOrAdd(player, static _ => new SubscriptionState());
            state.LastSentMs = 0; // Trigger immediate snapshot on next tick.
            state.LastSentCount = -1;
        }
        else
        {
            _subscribers.TryRemove(player, out _);
        }

        return true;
    }

    private async Task Tick(Player player, double dt)
    {
        _ = dt;
        if (_disposed || !_subscribers.TryGetValue(player, out SubscriptionState? state))
        {
            return;
        }

        if (player.Closed || !player.HasClient || player.LeavingArea)
        {
            _subscribers.TryRemove(player, out _);
            return;
        }

        if (player.Paused) return;

        long nowMs = Environment.TickCount64;
        string areaId = player.Layout.Id ?? string.Empty;
        bool areaChanged = !string.Equals(areaId, state.LastAreaId, StringComparison.Ordinal);
        if (!areaChanged && nowMs - state.LastSentMs < BroadcastIntervalMs)
        {
            return;
        }

        // Collect all alive hostile monsters across BOTH awake (Area.Monsters) and dormant/distant (Area.DormantMonsters).
        double simNow = player.Clock.Elapsed.TotalSeconds;
        // Through MonsterEmerge.Buried, not the field: LocalExile main changed the field's type (DormantMonsterTable), so
        // a direct read fails to load there (MissingFieldException); Buried has the same signature on 0.9.1-beta and main.
        var dormant = MonsterEmerge.Buried(player);
        var mobs = new List<(uint Id, int X, int Y, byte Rarity, string? VarietyId)>(
            player.Area.Monsters.Count + dormant.Count);

        CollectHostileMonsters(player.Area.Monsters.Values, simNow, mobs);
        if (dormant.Count > 0)
        {
            CollectHostileMonsters(dormant.Values, simNow, mobs);
        }

        // Skip redundant empty snapshots in towns/hideouts/cleared maps after sending one empty clear snapshot.
        if (!areaChanged && mobs.Count == 0 && state.LastSentCount == 0)
        {
            state.LastSentMs = nowMs;
            return;
        }

        state.LastSentMs = nowMs;
        state.LastAreaId = areaId;
        state.LastSentCount = mobs.Count;

        // Prioritize Unique -> Rare -> Magic -> Normal so if a huge map ever approaches the 56 KB frame cap,
        // high-rarity monsters are always preserved.
        if (mobs.Count > 1)
        {
            mobs.Sort(static (a, b) => b.Rarity.CompareTo(a.Rarity));
        }

        string json = SerializeSnapshotJson(areaId, mobs);
        byte[] frame = Envelope.Encode(SnapshotMessageType, json);
        try
        {
            var client = Client.For(player);
            if (!client.Connected)
            {
                _subscribers.TryRemove(player, out _);
                return;
            }
            await client.SendRuleset(Client.DefaultRulesetId, frame, log: null).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _subscribers.TryRemove(player, out _);
            _mod.Log($"map-mobs: stopped broadcast for disconnected client ({ex.Message})");
        }
    }

    private static void CollectHostileMonsters(
        IEnumerable<SpawnedMonster> source,
        double simNow,
        List<(uint Id, int X, int Y, byte Rarity, string? VarietyId)> into)
    {
        foreach (SpawnedMonster m in source)
        {
            if (m.Dead || m.Life == 0 || !m.Hostile || m.WorldHidden) continue;
            if (m.AlliedMinion || m.AlliedFighter || m.IsAlliedCompanion) continue;
            var pos = m.Walk.Position(simNow);
            byte rarity = (byte)m.Rarity;
            // Include VarietyId for Unique monsters (used for Boss identification on client); omit for lower tiers to keep payload compact.
            string? varietyId = rarity >= (byte)MonsterRarity.Unique ? m.Variety?.Id : null;
            into.Add((m.ObjectId, pos.X, pos.Y, rarity, varietyId));
        }
    }

    private static string SerializeSnapshotJson(
        string areaId,
        List<(uint Id, int X, int Y, byte Rarity, string? VarietyId)> mobs)
    {
        var buffer = new ArrayBufferWriter<byte>(Math.Min(MaxPayloadJsonBytes + 512, 128 + mobs.Count * 44));
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("areaId", areaId);
            w.WriteStartArray("mobs");
            for (int i = 0; i < mobs.Count; i++)
            {
                var m = mobs[i];
                w.WriteStartObject();
                w.WriteNumber("id", m.Id);
                w.WriteNumber("x", m.X);
                w.WriteNumber("y", m.Y);
                w.WriteNumber("rarity", m.Rarity);
                if (!string.IsNullOrEmpty(m.VarietyId))
                {
                    w.WriteString("varietyId", m.VarietyId);
                }
                w.WriteEndObject();

                // Stop cleanly before hitting PoE's 65,535-byte ruleset packet limit.
                if (w.BytesCommitted + w.BytesPending >= MaxPayloadJsonBytes)
                {
                    break;
                }
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static bool ParseEnabledFlag(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (doc.RootElement.TryGetProperty("enabled", out JsonElement el)
                && el.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return el.GetBoolean();
            }
            if (doc.RootElement.TryGetProperty("Enabled", out JsonElement el2)
                && el2.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return el2.GetBoolean();
            }
        }
        catch (JsonException) { }
        return false;
    }
}
