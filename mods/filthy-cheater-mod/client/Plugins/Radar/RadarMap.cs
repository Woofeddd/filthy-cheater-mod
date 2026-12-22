using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal enum TargetType { Tile, Entity }

/// <summary>Where to look for a target: a tile's tag or .tdt file or an entity's path (* and ? as wildcards), or whole rooms.</summary>
internal class TargetPlace
{
    public string Name { get; set; } = "";
    public string[]? Rooms { get; set; }
    public int ExpectedCount { get; set; } = 1;
}

/// <summary>An entry of targets.json, in the format of ExileApi's Radar.</summary>
internal sealed class TargetDescription : TargetPlace
{
    public string DisplayName { get; set; } = "";
    public TargetType TargetType { get; set; }

    /// <summary>ABGR as hexadecimal digits.</summary>
    public string? Color { get; set; }

    /// <summary>Tried in turn where the place itself is not in the area.</summary>
    public TargetPlace[] Alternatives { get; set; } = [];
}

/// <summary>The names of the area's terrain tiles and rooms, with their places in grid cells.</summary>
internal sealed class RadarTiles
{
    public const int Cells = 23;
    readonly List<RadarRoom> _rooms;

    public RadarTiles(RadarSnapshot from)
    {
        _rooms = from.Rooms ?? [];
        for (int i = 0; i < from.Tiles.Length; i++)
        {
            int index = from.Tiles[i];
            if (index >= from.Palette.Count) continue;
            var middle = new Vector2((i % from.Width + 0.5f) * Cells, (i / from.Width + 0.5f) * Cells);
            foreach (string name in (string[])[from.Palette[index].Tag, from.Palette[index].Path])
            {
                if (name.Length == 0) continue;
                if (!Places.TryGetValue(name, out List<Vector2>? places)) Places[name] = places = [];
                places.Add(middle);
            }
        }
    }

    /// <summary>By tag and by .tdt file.</summary>
    public Dictionary<string, List<Vector2>> Places { get; } = [];

    public IReadOnlyList<RadarRoom> Rooms => _rooms;
}

/// <summary>What the picture of the area shows. Edges: of the walkable ground. Soft: the same, smooth. Blocked: all ground that can't be walked on.
/// Both: walkable green, blocked red. Heights: the higher the greener.</summary>
internal enum OutlineKind { Edges, Soft, Blocked, Both, Heights }

/// <param name="LargestSide">In pixels; LECE takes at most 4096.</param>
/// <param name="Blur">Of <see cref="OutlineKind.Soft"/>, in cells; Threshold and Feather: where its edge begins and how wide it fades, as shares of 1.</param>
internal sealed record OutlineStyle(OutlineKind Kind = OutlineKind.Edges, int LargestSide = 4096, float Blur = 0.438f, float Threshold = 0.07f, float Feather = 0.07f)
{
    /// <summary>The picture is white, for any color.</summary>
    public bool IsTinted => Kind is OutlineKind.Edges or OutlineKind.Soft or OutlineKind.Blocked;
}

/// <summary>The edges of the walkable ground as a picture that already has the slant of the map: to the right x - y, up x + y. So it lies
/// straight on the screen and can be cut to the map. All in grid cells.</summary>
internal sealed record RadarOutline(byte[] Rgba, int Width, int Height, float Left, float Top, float Right, float Bottom)
{
    /// <summary>A higher place (its z is smaller) is drawn further up.</summary>
    public static float Up(float gridX, float gridY, float worldZ) => gridX + gridY - worldZ / MapHackPath.GridToWorld;

    /// <summary>Null: no ground at all. <paramref name="height"/>: world z at a grid place.</summary>
    public static RadarOutline? Draw(MapHackPath.WalkGrid grid, Func<float, float, float> height, OutlineStyle? style = null)
    {
        style ??= new OutlineStyle();
        int step = grid.Step, side = Math.Clamp(style.LargestSide, 1, 4096);
        uint white = Hud.White, red = OverlayColors.Rgba(255, 0, 0), green = OverlayColors.Rgba(0, 255, 0);
        var cells = new List<(int Right, int Up, float Z, uint Color)>();
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                bool ground = grid.IsWalkable(x, y);
                bool drawn = style.Kind switch
                {
                    OutlineKind.Edges => ground && !(grid.IsWalkable(x - 1, y) && grid.IsWalkable(x + 1, y) && grid.IsWalkable(x, y - 1) && grid.IsWalkable(x, y + 1)),
                    OutlineKind.Soft => ground,
                    OutlineKind.Blocked => !ground,
                    _ => true,
                };
                if (!drawn) continue;
                float z = height((x + 0.5f) * step, (y + 0.5f) * step);
                cells.Add((x - y, (int)MathF.Round(x + y - z / MapHackPath.GridToWorld / step), z, style.Kind != OutlineKind.Both ? white : ground ? green : red));
            }
        }
        if (cells.Count == 0) return null;
        int margin = style.Kind == OutlineKind.Soft ? 3 : 0; // for the blur
        int left = cells.Min(e => e.Right) - margin, right = cells.Max(e => e.Right) + 2 + margin, bottom = cells.Min(e => e.Up) - margin, top = cells.Max(e => e.Up) + 2 + margin;
        float low = cells.Min(c => -c.Z), span = MathF.Max(1f, cells.Max(c => -c.Z) - low); // a higher place has a smaller z
        int shrink = (Math.Max(right - left, top - bottom) + side - 1) / side;
        int width = (right - left + shrink - 1) / shrink, rows = (top - bottom + shrink - 1) / shrink;
        byte[] rgba = new byte[width * rows * 4];
        foreach (var (r, u, z, color) in cells)
        {
            uint dot = style.Kind == OutlineKind.Heights ? OverlayColors.Rgba(0, (byte)(255f * (-z - low) / span), 0) : color;
            // A cell is a diamond two dots wide and high.
            for (int i = 0; i < 4; i++)
            {
                int at = (top - 1 - u - i / 2) / shrink * width + (r - left + i % 2) / shrink;
                BinaryPrimitives.WriteUInt32LittleEndian(rgba.AsSpan(at * 4), dot);
            }
        }
        if (style.Kind == OutlineKind.Soft) Soften(rgba, width, rows, style with { Blur = style.Blur / step / shrink * 2f });
        return new RadarOutline(rgba, width, rows, (left - 1) * step, top * step, (left - 1 + width * shrink) * step, (top - rows * shrink) * step);
    }

    /// <summary>From filled ground to its edge: where the blurred ground is neither nothing nor whole.</summary>
    static void Soften(byte[] rgba, int width, int height, OutlineStyle style)
    {
        int reach = Math.Clamp((int)MathF.Ceiling(style.Blur * 3f), 1, 30);
        float[] weights = [.. Enumerable.Range(-reach, 2 * reach + 1).Select(i => MathF.Exp(-i * i / (2f * MathF.Max(0.01f, style.Blur * style.Blur))))];
        float sum = weights.Sum();
        var ground = new float[width * height];
        for (int i = 0; i < ground.Length; i++) ground[i] = rgba[i * 4 + 3] / 255f;
        ground = Along(Along(ground, 1, width, height), width, height, width);
        float feather = MathF.Max(0.001f, style.Feather);
        for (int i = 0; i < ground.Length; i++)
        {
            float begins = Math.Clamp((ground[i] - (style.Threshold - feather)) / feather, 0f, 1f), ends = Math.Clamp((ground[i] - (1f - style.Threshold)) / feather, 0f, 1f);
            BinaryPrimitives.WriteUInt32LittleEndian(rgba.AsSpan(i * 4), OverlayColors.Rgba(255, 255, 255, (byte)(255f * begins * (1f - ends))));
        }

        // One direction of the blur: "length" dots, "next" apart, in each of the lines.
        float[] Along(float[] from, int next, int length, int lines)
        {
            var to = new float[from.Length];
            int line = next == 1 ? width : 1;
            Parallel.For(0, lines, l =>
            {
                for (int i = 0; i < length; i++)
                {
                    float value = 0f;
                    for (int k = -reach; k <= reach; k++) if ((uint)(i + k) < (uint)length) value += weights[k + reach] * from[l * line + (i + k) * next];
                    to[l * line + i * next] = value / sum;
                }
            });
            return to;
        }
    }
}

/// <summary>A room on the map: a quarter of its bounds on each side does not count for the mouse.</summary>
internal readonly record struct RoomOnMap(RadarRoom Room, Vector2 A, Vector2 B, Vector2 C, Vector2 D)
{
    public Vector2 Middle => (A + C) / 2f;

    public bool IsUnder(Vector2 mouse)
    {
        Vector2 min = Vector2.Min(Vector2.Min(A, B), Vector2.Min(C, D)), max = Vector2.Max(Vector2.Max(A, B), Vector2.Max(C, D)), inset = (max - min) / 4f;
        return mouse.X >= min.X + inset.X && mouse.Y >= min.Y + inset.Y && mouse.X <= max.X - inset.X && mouse.Y <= max.Y - inset.Y;
    }

    public static RoomOnMap? Under(IEnumerable<RoomOnMap> rooms, Vector2 mouse) =>
        rooms.Where(r => r.IsUnder(mouse)).OrderBy(r => Vector2.DistanceSquared(r.Middle, mouse)).Select(r => (RoomOnMap?)r).FirstOrDefault();
}

/// <summary>What a dump holds, in the format of ExileApi's Radar. The three grids: row by row, one number for each cell.</summary>
internal sealed record RadarDump(string Name, int W, int H, float[]? Heights, int[]? Walk, int[]? Target, List<RadarDump.Tile> Tiles, List<RadarDump.Room> Rooms)
{
    public sealed record Tile(int X, int Y, int W, int H, List<string> Tiles);
    public sealed record Room(string Name, int MinX, int MaxX, int MinY, int MaxY);

    /// <summary>Writes path.json or path.json.gz.</summary>
    public void Write(string path, bool compress)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream file = File.Create(path + (compress ? ".json.gz" : ".json"));
        if (!compress)
        {
            JsonSerializer.Serialize(file, this, new JsonSerializerOptions { WriteIndented = true });
            return;
        }
        using var zip = new GZipStream(file, CompressionLevel.Optimal);
        JsonSerializer.Serialize(zip, this);
    }
}

/// <summary>Finds the targets and the ways to them.</summary>
internal static class RadarMap
{
    const byte Here = 8, Nowhere = 255;
    static readonly (int X, int Y, int Cost)[] Steps = [(1, 0, 10), (-1, 0, 10), (0, 1, 10), (0, -1, 10), (1, 1, 14), (-1, -1, 14), (1, -1, 14), (-1, 1, 14)];

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>By area id, with wildcards.</summary>
    public static Dictionary<string, TargetDescription[]> ReadTargets(string json) => JsonSerializer.Deserialize<Dictionary<string, TargetDescription[]>>(json, Json) ?? [];

    public static List<TargetDescription> TargetsOf(Dictionary<string, TargetDescription[]> all, string areaId) =>
        [.. all.Where(a => Like(a.Key).IsMatch(areaId)).SelectMany(a => a.Value).DistinctBy(t => (t.Name, string.Join(',', t.Rooms ?? [])))];

    /// <summary>* for any text, ? for any character.</summary>
    public static Regex Like(string pattern) =>
        new($"^{Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".")}$", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>The target's places on walkable ground.</summary>
    public static Vector2[] Find(TargetDescription target, IReadOnlyDictionary<string, List<Vector2>>[] places, IReadOnlyList<RadarRoom> rooms, MapHackPath.WalkGrid grid) =>
        target.Alternatives.Prepend(target).Select(place => Cluster(PlacesOf(place, places, rooms), Math.Max(1, place.ExpectedCount), grid)).FirstOrDefault(found => found.Length > 0) ?? [];

    static List<Vector2> PlacesOf(TargetPlace target, IReadOnlyDictionary<string, List<Vector2>>[] places, IReadOnlyList<RadarRoom> rooms)
    {
        if (target.Rooms is { Length: > 0 } wanted)
        {
            Regex[] names = [.. wanted.Select(Like)];
            return [.. rooms.Where(r => names.Any(n => n.IsMatch(r.Path))).Select(r => new Vector2(r.X + r.Width / 2f, r.Y + r.Height / 2f))];
        }
        Regex name = Like(target.Name);
        return [.. places.SelectMany(p => p).Where(p => name.IsMatch(p.Key)).SelectMany(p => p.Value).Distinct()];
    }

    /// <summary>At most <paramref name="count"/> groups (k-means), each as the walkable place nearest to its middle.</summary>
    public static Vector2[] Cluster(List<Vector2> points, int count, MapHackPath.WalkGrid grid)
    {
        if (points.Count == 0) return [];
        // First the points furthest from each other: the same groups every time.
        var middles = new List<Vector2> { points[0] };
        while (middles.Count < count)
        {
            Vector2 next = points.MaxBy(p => middles.Min(m => Vector2.DistanceSquared(m, p)));
            if (middles.Contains(next)) break;
            middles.Add(next);
        }
        const int Rounds = 20;
        ILookup<int, Vector2> groups = Group();
        for (int i = 0; i < Rounds; i++)
        {
            foreach (var group in groups) middles[group.Key] = Middle(group);
            groups = Group();
        }
        var found = new List<Vector2>();
        foreach (var group in groups)
        {
            Vector2[] walkable = [.. group.Where(p => grid.IsWalkable((int)p.X / grid.Step, (int)p.Y / grid.Step))];
            Vector2 middle = Middle(walkable.Length > 0 ? walkable : group);
            if (walkable.Length > 0) found.Add(walkable.MinBy(p => Vector2.DistanceSquared(p, middle)));
            else if (grid.TryFindNearestWalkable((int)middle.X / grid.Step, (int)middle.Y / grid.Step, Math.Max(grid.Width, grid.Height), out int x, out int y))
            {
                found.Add(new Vector2(x + 0.5f, y + 0.5f) * grid.Step);
            }
        }
        return [.. found.Distinct()];

        ILookup<int, Vector2> Group() => points.ToLookup(p => Enumerable.Range(0, middles.Count).MinBy(i => Vector2.DistanceSquared(middles[i], p)));

        static Vector2 Middle(IEnumerable<Vector2> group)
        {
            Vector2[] all = [.. group];
            return all.Aggregate(Vector2.Zero, (sum, p) => sum + p) / all.Length;
        }
    }

    /// <summary>For every cell the next step on the shortest way to the target; made once, then every way is only read from it.</summary>
    public static byte[] Field(MapHackPath.WalkGrid grid, Vector2 target)
    {
        byte[] field = new byte[grid.Width * grid.Height];
        Array.Fill(field, Nowhere);
        if (!grid.TryFindNearestWalkable((int)target.X / grid.Step, (int)target.Y / grid.Step, 10, out int tx, out int ty)) return field;
        int[] cost = new int[field.Length];
        Array.Fill(cost, int.MaxValue);
        var open = new PriorityQueue<int, int>();
        int start = ty * grid.Width + tx;
        (cost[start], field[start]) = (0, Here);
        open.Enqueue(start, 0);
        while (open.TryDequeue(out int cell, out int sofar))
        {
            if (sofar > cost[cell]) continue;
            int x = cell % grid.Width, y = cell / grid.Width;
            for (int i = 0; i < Steps.Length; i++)
            {
                var (dx, dy, price) = Steps[i];
                // Not between two corners.
                if (!grid.IsWalkable(x - dx, y - dy) || !grid.IsWalkable(x - dx, y) || !grid.IsWalkable(x, y - dy)) continue;
                int from = cell - dy * grid.Width - dx;
                if (sofar + price >= cost[from]) continue;
                (cost[from], field[from]) = (sofar + price, (byte)i);
                open.Enqueue(from, sofar + price);
            }
        }
        return field;
    }

    /// <summary>The cells of the way (of the grid, not game cells) from a place to the field's target; empty: there is none.</summary>
    public static List<(int X, int Y)> Way(MapHackPath.WalkGrid grid, byte[] field, float gridX, float gridY)
    {
        var way = new List<(int X, int Y)>();
        if (!grid.TryFindNearestWalkable((int)gridX / grid.Step, (int)gridY / grid.Step, 10, out int x, out int y)) return way;
        while (field[y * grid.Width + x] is not Nowhere and var step)
        {
            way.Add((x, y));
            if (step == Here) return way;
            (x, y) = (x + Steps[step].X, y + Steps[step].Y);
        }
        return [];
    }
}
