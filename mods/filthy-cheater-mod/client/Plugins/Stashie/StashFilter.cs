using System.Globalization;

namespace FilthyCheater.Client;

/// <summary>A line of FitersConfig.txt: which items belong into one stash tab.</summary>
internal sealed record StashFilter(string Name, string Submenu, Func<ItemFacts, bool> Matches)
{
    // Two characters first: "<=" is not "<".
    static readonly string[] Operations = ["!=", "<=", ">=", "!^", "=", ">", "<", "^"];

    /// <summary>"Name: part, part | part :Submenu". A comma is AND, a | is OR.</summary>
    public static StashFilter? Parse(string line, out string error)
    {
        error = "";
        string[] sections = line.Replace("\t", " ").Split(':', 3, StringSplitOptions.TrimEntries);
        if (sections.Length < 2 || sections[0].Length == 0)
        {
            error = "no \"name:\" at its start";
            return null;
        }
        var all = new List<Func<ItemFacts, bool>>();
        foreach (string command in sections[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var any = new List<Func<ItemFacts, bool>>();
            foreach (string part in command.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (Condition(part) is not { } condition)
                {
                    error = $"\"{part}\" is not a condition";
                    return null;
                }
                any.Add(condition);
            }
            all.Add(item => any.Any(c => c(item)));
        }
        // An empty filter would take everything.
        if (all.Count > 0) return new StashFilter(sections[0], sections.Length == 3 ? sections[2] : "", item => all.All(c => c(item)));
        error = "no conditions";
        return null;
    }

    static Func<ItemFacts, bool>? Condition(string text)
    {
        bool not = text.StartsWith('!');
        Func<ItemFacts, bool>? flag = text[(not ? 1 : 0)..].Trim().ToLowerInvariant() switch
        {
            "identified" => i => i.IsIdentified,
            "elder" => i => i.IsElder,
            "shaper" => i => i.IsShaper,
            "fractured" => i => i.IsFractured,
            _ => null,
        };
        if (flag is not null) return not ? i => !flag(i) : flag;

        string? operation = Operations.FirstOrDefault(text.Contains);
        if (operation is null) return null;
        int at = text.IndexOf(operation, StringComparison.Ordinal);
        string name = text[..at].Trim().ToLowerInvariant(), value = text[(at + operation.Length)..].Trim();
        Func<ItemFacts, int>? number = name switch
        {
            "itemquality" => i => i.Quality,
            "ilvl" => i => i.ItemLevel,
            "tier" => i => i.MapTier,
            "sockets" => i => i.Sockets,
            "links" => i => i.LargestLink,
            _ => null,
        };
        if (number is not null)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit)) return null;
            return operation switch
            {
                "=" => i => number(i) == limit,
                "!=" => i => number(i) != limit,
                ">" => i => number(i) > limit,
                "<" => i => number(i) < limit,
                ">=" => i => number(i) >= limit,
                "<=" => i => number(i) <= limit,
                _ => null,
            };
        }
        Func<ItemFacts, string>? word = name switch
        {
            "classname" => i => i.ClassName,
            "basename" => i => i.BaseName,
            "path" => i => i.Path,
            "rarity" => i => i.Rarity.ToString(),
            _ => null,
        };
        if (word is null || value.Length == 0) return null;
        return operation switch
        {
            "=" => i => word(i).Equals(value, StringComparison.OrdinalIgnoreCase),
            "!=" => i => !word(i).Equals(value, StringComparison.OrdinalIgnoreCase),
            "^" => i => word(i).Contains(value, StringComparison.OrdinalIgnoreCase),
            "!^" => i => !word(i).Contains(value, StringComparison.OrdinalIgnoreCase),
            _ => null,
        };
    }
}

/// <summary>How many to take from which stack.</summary>
internal static class StashAmounts
{
    /// <summary>The largest split the game offers.</summary>
    public const int MostSplit = 40;

    /// <summary>From one stack after the other until there are enough; never more than <see cref="MostSplit"/> of a stack that is not taken whole.</summary>
    public static List<(int Stack, int Amount)> Take(IReadOnlyList<int> stacks, int need)
    {
        var plan = new List<(int, int)>();
        for (int i = 0; i < stacks.Count && need > 0; i++)
        {
            int amount = need >= stacks[i] ? stacks[i] : Math.Min(need, MostSplit);
            if (amount <= 0) continue;
            plan.Add((i, amount));
            need -= amount;
        }
        return plan;
    }
}

/// <summary>A line of RefillCurrency.txt: a currency to keep in one inventory cell (from 0).</summary>
internal sealed record StashRefill(string MenuName, string BaseName, int StackSize, int X, int Y)
{
    /// <summary>"MenuName: BaseName, StackSize, InventoryX, InventoryY", cells from 1.</summary>
    public static StashRefill? Parse(string line)
    {
        int colon = line.IndexOf(':');
        string[] p = line[(colon + 1)..].Split(',', StringSplitOptions.TrimEntries);
        return colon > 0 && p.Length == 4 && int.TryParse(p[1], out int stack) && stack > 0 && int.TryParse(p[2], out int x) && x is >= 1 and <= 12
            && int.TryParse(p[3], out int y) && y is >= 1 and <= 5 ? new StashRefill(line[..colon].Trim(), p[0], stack, x - 1, y - 1) : null;
    }
}
