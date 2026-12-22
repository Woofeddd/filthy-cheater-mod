using System.Numerics;
using System.Text.RegularExpressions;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>Where the nodes of the game's passive tree are, from metadata/passiveskillgraph.psg.</summary>
internal static partial class PassiveTree
{
    public sealed record Node(uint Id, Vector2 Position, uint[] Links);

    static readonly float[] OrbitRadii = [0f, 82f, 162f, 335f, 493f, 662f, 846f];

    /// <summary>Version 3 of the file.</summary>
    public static Dictionary<uint, Node> Read(byte[] file)
    {
        using var reader = new BinaryReader(new MemoryStream(file));
        if (reader.ReadByte() is var version and not 3) throw new InvalidDataException($"passive tree of version {version}");
        reader.ReadByte();
        byte[] perOrbit = reader.ReadBytes(reader.ReadByte());
        for (uint roots = reader.ReadUInt32(); roots > 0; roots--) reader.ReadUInt32();
        var nodes = new Dictionary<uint, Node>();
        for (uint groups = reader.ReadUInt32(); groups > 0; groups--)
        {
            var center = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            reader.ReadBytes(4 + 4 + 1);
            for (uint count = reader.ReadUInt32(); count > 0; count--)
            {
                uint id = reader.ReadUInt32(), orbit = reader.ReadUInt32(), index = reader.ReadUInt32();
                var links = new uint[reader.ReadUInt32()];
                for (int i = 0; i < links.Length; i++) links[i] = reader.ReadUInt32();
                float angle = Degrees(orbit < perOrbit.Length ? perOrbit[orbit] : 1, index) * MathF.PI / 180f;
                nodes[id] = new Node(id, center + (orbit < OrbitRadii.Length ? OrbitRadii[orbit] : 0f) * new Vector2(MathF.Sin(angle), -MathF.Cos(angle)), links);
            }
        }
        return nodes;
    }

    /// <summary>The places of a round are even, except on those of 16 and 40: every 30 or 10 degrees, and the four diagonals.</summary>
    internal static float Degrees(int places, uint index)
    {
        if (places is not (16 or 40)) return places == 0 ? 0f : 360f * index / places;
        int step = places == 16 ? 30 : 10;
        return Enumerable.Range(0, 360 / step).Select(i => i * step).Concat([45, 135, 225, 315]).Order().ElementAt((int)(index % places));
    }

    // The game's own address with or without version and kind of tree ("3.25.0/", "ruthless/"), the same code at poeskilltree.com, or the code alone.
    [GeneratedRegex(@"(?:pathofexile\.com/(?:fullscreen-)?passive-skill-tree/(?:[\w.\-]+/)*|poeskilltree\.com/(?:\?v=[^#]*#)?|^)(?<build>AAAA[\w\-+]+)", RegexOptions.IgnoreCase)]
    private static partial Regex OfficialUrl { get; }

    [GeneratedRegex(@"poeplanner\.com/(?:\?v=[^#]*#)?(?:[\w.\-]+/)*(?<build>[\w\-]{16,})", RegexOptions.IgnoreCase)]
    private static partial Regex PlannerUrl { get; }

    /// <summary>The nodes of a tree's address as Path of Building takes it; null: it is none. Not those of cluster jewels.</summary>
    public static HashSet<uint>? NodesOf(string url)
    {
        try
        {
            if (OfficialUrl.Match(url) is { Success: true } official)
            {
                const int Newest = 6;
                byte[] data = FromBase64(official.Groups["build"].Value);
                int version = data[2] << 8 | data[3];
                if (version > Newest) return null;
                // From version 5 on a count, then other lists follow (cluster jewels, masteries).
                return version >= 5 ? Nodes(data, 7, data[6]) : Nodes(data, version > 3 ? 7 : 6, int.MaxValue);
            }
            if (PlannerUrl.Match(url) is { Success: true } planner)
            {
                // Small end first. After the head: tree, cluster jewels, ascendancy, then the masteries as pairs of node and effect.
                const int Game = 3, Head = 11;
                byte[] data = FromBase64(planner.Groups["build"].Value);
                if (data[Game] != 0) return null;
                int at = Head;
                var nodes = new HashSet<uint>(List(1));
                List(1);
                nodes.UnionWith(List(1));
                nodes.UnionWith(List(2));
                return nodes;

                uint[] List(int numbers)
                {
                    var list = new uint[data[at] | data[at + 1] << 8];
                    at += 2;
                    for (int i = 0; i < list.Length; i++, at += 2 * numbers) list[i] = (uint)(data[at] | data[at + 1] << 8);
                    return list;
                }
            }
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { }
        return null;

        static HashSet<uint> Nodes(byte[] data, int at, int count)
        {
            var nodes = new HashSet<uint>();
            for (; at + 1 < data.Length && count > 0; at += 2, count--) nodes.Add((uint)(data[at] << 8 | data[at + 1]));
            return nodes;
        }
    }

    /// <summary>The address of these nodes on pathofexile.com; without those of cluster jewels, which have larger numbers.</summary>
    public static string UrlOf(byte classId, byte ascendancy, IEnumerable<uint> nodes)
    {
        // Version 4: the last one without a count, which ends at 255.
        byte[] data = [0, 0, 0, 4, classId, ascendancy, 0, .. nodes.Where(n => n is > 0 and <= ushort.MaxValue).Distinct().Order().SelectMany(n => (byte[])[(byte)(n >> 8), (byte)n])];
        return "https://www.pathofexile.com/passive-skill-tree/" + Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Also with - and _ as in addresses, and without the = at the end.</summary>
    public static byte[] FromBase64(string text)
    {
        text = text.TrimEnd('=').Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '='));
    }

    /// <summary>A place on the screen: Offset + Scale * place in the tree.</summary>
    public readonly record struct Fit(float Scale, Vector2 Offset)
    {
        public Vector2 Of(Vector2 node) => Offset + Scale * node;
    }

    const int ViewAt = 0x4c8; // of the tree's panel: the control all nodes are drawn in (Game.exe 3.29.3d)
    const int MiddleAt = 0x138; // of that control: where the middle of the tree is in it

    /// <summary>How the game shows the tree right now, from the game's memory. Null: not allowed to read, or another game version.</summary>
    public static Fit? OnScreen(GameController game)
    {
        if (game.Game.Screens.GetPanelControl(GamePanel.PassiveTree) is not { NativeHandle: not 0 and var panel } || !game.TryReadMemory(panel + ViewAt, out nint view)
            || !game.TryReadMemory(view + MiddleAt, out Vector2 middle) || !game.TryReadMemory(view + NodesOnScreen.ScaleAt, out float scale)
            || scale is not (> 0.001f and < 100f) || game.Game.Ui.WrapControl(view)?.Rect is not { } rect
            // As big as the tree, whose middle is the control's: no other place of the memory looks like that by chance.
            || rect.Width < 5000f || rect.Height < 5000f || !(Vector2.Distance(middle, new Vector2(rect.Width, rect.Height) / 2f) < 10f)
            || !game.Game.Camera.TryVirtualUiToClientPixels(scale, scale, out float pixels, out _)) return null;
        return new Fit(pixels, pixels * (new Vector2(rect.X, rect.Y) + middle));
    }

    /// <summary>
    /// How the game shows the Atlas right now, found by laying its maps over the controls: for every scale that fits a screen the offset most
    /// pairs of map and control agree on; then the least error. Null where too few maps meet a control. Pairs: map, control.
    /// </summary>
    public static Fit? AlignAtlas(IReadOnlyList<Vector2> nodes, IReadOnlyList<Vector2> controls, out List<(int Node, int Control)> pairs)
    {
        const float Unit = 0.1f, Smallest = 0.4f, Largest = 12f, Step = 1.008f; // the Atlas is 900 wide
        pairs = [];
        if (nodes.Count < 50 || controls.Count < 50) return null;
        float[] scales = [.. Enumerable.Range(0, (int)(MathF.Log(Largest / Smallest) / MathF.Log(Step))).Select(i => Smallest * MathF.Pow(Step, i))];
        var best = scales.AsParallel().WithDegreeOfParallelism(2).Select(s => (Fit: new Fit(s, UsualOffset(nodes, controls, s, Unit, out int votes)), Votes: votes)).MaxBy(f => f.Votes);
        return Refine(nodes, controls, best.Fit, Unit, out pairs);
    }

    static Fit? Refine(IReadOnlyList<Vector2> nodes, IReadOnlyList<Vector2> controls, Fit fit, float unit, out List<(int Node, int Control)> pairs)
    {
        const float FirstRadius = 60f, LastRadius = 25f, WantedShare = 0.6f;
        pairs = [];
        foreach (float radius in (float[])[FirstRadius, FirstRadius, LastRadius])
        {
            pairs = Pairs(nodes, controls, fit, radius * unit);
            if (pairs.Count < WantedShare * nodes.Count) return null;
            fit = Least(pairs.Select(p => (nodes[p.Node], controls[p.Control])).ToList());
        }
        return fit;
    }

    static Vector2 UsualOffset(IReadOnlyList<Vector2> nodes, IReadOnlyList<Vector2> controls, float scale, float unit, out int most)
    {
        const int Asked = 150;
        float cell = 40f * unit * scale;
        var votes = new Dictionary<(int, int), int>();
        for (int i = 0; i < Asked; i++)
        {
            // Spread without a rhythm: every tenth could always be the first of its group, and then its neighbours fit as well.
            Vector2 node = nodes[(int)(i * 0.618034f % 1f * nodes.Count)];
            foreach (Vector2 control in controls)
            {
                Vector2 offset = (control - scale * node) / cell;
                var key = ((int)MathF.Round(offset.X), (int)MathF.Round(offset.Y));
                votes[key] = votes.GetValueOrDefault(key) + 1;
            }
        }
        // The right one may lie on a border: its four cells together.
        var (x, y) = votes.Keys.MaxBy(Together);
        most = Together((x, y));
        return new Vector2(x + 0.5f, y + 0.5f) * cell;

        int Together((int X, int Y) k) => votes[k] + votes.GetValueOrDefault((k.X + 1, k.Y)) + votes.GetValueOrDefault((k.X, k.Y + 1)) + votes.GetValueOrDefault((k.X + 1, k.Y + 1));
    }

    static List<(int, int)> Pairs(IReadOnlyList<Vector2> nodes, IReadOnlyList<Vector2> controls, Fit fit, float radius)
    {
        float cell = radius * fit.Scale;
        ILookup<(int, int), int> cells = Enumerable.Range(0, controls.Count).ToLookup(i => Cell(controls[i]));
        var pairs = new List<(int, int)>();
        for (int n = 0; n < nodes.Count; n++)
        {
            Vector2 at = fit.Of(nodes[n]);
            var (cx, cy) = Cell(at);
            int best = -1;
            float nearest = cell;
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                for (int y = cy - 1; y <= cy + 1; y++)
                {
                    foreach (int c in cells[(x, y)])
                    {
                        float distance = Vector2.Distance(controls[c], at);
                        if (distance < nearest) (best, nearest) = (c, distance);
                    }
                }
            }
            if (best >= 0) pairs.Add((n, best));
        }
        return pairs;

        (int, int) Cell(Vector2 p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell));
    }

    /// <summary>The fit with the least squared error.</summary>
    static Fit Least(List<(Vector2 Node, Vector2 Control)> pairs)
    {
        var node = new Vector2(pairs.Average(p => p.Node.X), pairs.Average(p => p.Node.Y));
        var control = new Vector2(pairs.Average(p => p.Control.X), pairs.Average(p => p.Control.Y));
        double both = pairs.Sum(p => (double)Vector2.Dot(p.Node - node, p.Control - control)), square = pairs.Sum(p => (double)Vector2.DistanceSquared(p.Node, node));
        float scale = (float)(both / square);
        return new Fit(scale, control - scale * node);
    }
}
