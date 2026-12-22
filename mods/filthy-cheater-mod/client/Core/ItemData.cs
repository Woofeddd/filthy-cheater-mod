using System.Text;
using System.Text.RegularExpressions;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

public sealed record ModStat(string Name, int Min, int Max);

/// <summary>A row of the game's Mods table. Weights: which item tags it can roll on, in the game's order.</summary>
public sealed record ModRecord(string Id, string Name, int Generation, int Level, IReadOnlyList<(string Tag, int Weight)> Weights, IReadOnlyList<ModStat> Stats);

/// <summary>Item facts from the game's files: base types' tags, mods and their tiers. Read at first use.</summary>
public sealed partial class ItemData
{
    readonly IDatTableService _tables;
    readonly Func<string, byte[]?> _readFile;
    readonly Dictionary<string, HashSet<string>> _tags = [];
    readonly Dictionary<string, ModRecord?> _mods = [];
    readonly Dictionary<string, string> _classes = [];
    Dictionary<(ulong Type, int Generation, int Domain), List<IDatRow>>? _groups;

    internal ItemData(IDatTableService tables, Func<string, byte[]?> readFile) => (_tables, _readFile) = (tables, readFile);

    [GeneratedRegex("""(?m)^\s*(extends|tag|remove_tag)\s*=?\s*"([^"]*)"\s*""")]
    private static partial Regex TypeLine();

    /// <summary>The tags an item's mods depend on: its own and those of the types it derives from.</summary>
    public IReadOnlySet<string> TagsOf(string metadataPath)
    {
        if (_tags.TryGetValue(metadataPath, out HashSet<string>? known)) return known;
        IDatRow? row = _tables.FindRowById("BaseItemTypes", metadataPath);
        var tags = new HashSet<string> { "default" };
        if (row?.GetString("InheritsFrom") is { Length: > 0 } parent) AddTypeTags(parent, tags, depth: 0);
        foreach (ulong tag in row?.GetForeignRowArray("TagsKeys") ?? []) tags.Add(TagName(tag));
        return _tags[metadataPath] = tags;
    }

    /// <summary>The Id of the item's class ("Body Armour"); empty if unknown.</summary>
    public string ClassOf(string metadataPath) => _classes.TryGetValue(metadataPath, out string? known) ? known : _classes[metadataPath] = ReadClass(metadataPath);

    string ReadClass(string metadataPath) => _tables.FindRowById("BaseItemTypes", metadataPath)?.GetForeignRow("ItemClassesKey") is { } row
        && _tables.GetTable("ItemClasses")?.Rows is { } rows && row < (ulong)rows.Count ? rows[(int)row].GetString("Id") ?? "" : "";

    void AddTypeTags(string type, HashSet<string> tags, int depth)
    {
        const int DeepestType = 12;
        if (depth > DeepestType || _readFile(type + ".it") is not { } bytes) return;
        MatchCollection lines = TypeLine().Matches(Encoding.Unicode.GetString(bytes));
        foreach (Match line in lines.Where(l => l.Groups[1].Value == "extends" && l.Groups[2].Value != "nothing")) AddTypeTags(line.Groups[2].Value, tags, depth + 1);
        foreach (Match line in lines)
        {
            if (line.Groups[1].Value == "tag") tags.Add(line.Groups[2].Value);
            else if (line.Groups[1].Value == "remove_tag") tags.Remove(line.Groups[2].Value);
        }
    }

    string TagName(ulong row) => _tables.GetTable("Tags")?.Rows is { } rows && row < (ulong)rows.Count ? rows[(int)row].GetString("Id") ?? "" : "";

    public ModRecord? Mod(string id)
    {
        if (_mods.TryGetValue(id, out ModRecord? known)) return known;
        return _mods[id] = _tables.FindRowById("Mods", id) is { } row ? Read(row) : null;
    }

    ModRecord Read(IDatRow row)
    {
        var stats = new List<ModStat>();
        for (int i = 1; i <= 8; i++)
        {
            if (row.GetForeignRow($"StatsKey{i}") is { } stat && _tables.GetTable("Stats")?.Rows is { } rows && stat < (ulong)rows.Count)
            {
                stats.Add(new ModStat(rows[(int)stat].GetString("Id") ?? "", row.GetInt32($"Stat{i}Min"), row.GetInt32($"Stat{i}Max")));
            }
        }
        IReadOnlyList<int> weights = row.GetInt32Array("SpawnWeight_Values");
        return new ModRecord(row.GetString("Id") ?? "", row.GetString("Name") ?? "", row.GetInt32("GenerationType"), row.GetInt32("Level"),
            [.. row.GetForeignRowArray("SpawnWeight_TagsKeys").Zip(weights, (tag, weight) => (TagName(tag), weight))], stats);
    }

    /// <summary>1 is the best of <c>Total</c> tiers this mod has on the item; (-1, Total) if it cannot roll there.</summary>
    public (int Tier, int Total) TierOf(string id, IReadOnlySet<string> tags)
    {
        if (_tables.FindRowById("Mods", id) is not { } row || Mod(id) is not { } mod) return (-1, 0);
        if (_groups is null)
        {
            _groups = [];
            foreach (IDatRow r in _tables.GetTable("Mods")?.Rows ?? [])
            {
                // Prefixes and suffixes only: nothing else has tiers.
                if (r.GetInt32("GenerationType") is not (1 or 2)) continue;
                (ulong, int, int) key = Key(r);
                if (!_groups.TryGetValue(key, out List<IDatRow>? group)) _groups[key] = group = [];
                group.Add(r);
            }
        }
        string letters = Letters(id);
        return _groups.TryGetValue(Key(row), out List<IDatRow>? all)
            ? Rank(mod, all.Where(r => Letters(r.GetString("Id") ?? "") == letters).Select(r => Mod(r.GetString("Id")!)).OfType<ModRecord>(), tags) : (-1, 0);

        static (ulong, int, int) Key(IDatRow r) => (r.GetForeignRow("ModTypeKey") ?? ulong.MaxValue, r.GetInt32("GenerationType"), r.GetInt32("Domain"));
    }

    static string Letters(string id) => string.Concat(id.Where(char.IsLetter));

    internal static (int Tier, int Total) Rank(ModRecord mod, IEnumerable<ModRecord> same, IReadOnlySet<string> tags)
    {
        // An influence gives the item tags of its own: count those of this mod in, or it would have no tier.
        if (!CanRoll(mod, tags)) tags = new HashSet<string>(tags.Concat(mod.Weights.Where(w => w.Weight > 0).Select(w => w.Tag)));
        List<string> tiers = [.. same.Where(m => CanRoll(m, tags)).OrderByDescending(m => m.Level).Select(m => m.Id)];
        return (tiers.IndexOf(mod.Id) is >= 0 and var i ? i + 1 : -1, tiers.Count);
    }

    /// <summary>The first tag in the mod's list that the item has decides.</summary>
    internal static bool CanRoll(ModRecord mod, IReadOnlySet<string> tags) => mod.Weights.FirstOrDefault(w => tags.Contains(w.Tag)).Weight > 0;
}
