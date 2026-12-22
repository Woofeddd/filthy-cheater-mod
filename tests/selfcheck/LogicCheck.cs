using System.Collections;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>The plugins' pure logic.</summary>
internal static class LogicCheck
{
    public static void Run(Action<bool, string> check)
    {
        check(Hud.ToShorten(950) == "950" && Hud.ToShorten(12_345, "0.0") == "12.3K" && Hud.ToShorten(2_500_000, "0.00") == "2.50M", "short numbers");
        check(XPBar.Text(1, 0) == "1: 0%" && XPBar.Text(2, ExperienceTable.At(2) + (ExperienceTable.At(3) - ExperienceTable.At(2)) / 2).StartsWith("2: ") && XPBar.Text(100, uint.MaxValue) == "100: 0%", "XP bar text");
        check(MiscInformation.LevelPenalty(80, 80) == 1 && MiscInformation.LevelPenalty(90, 68) < 0.5 && MiscInformation.LevelPenalty(95, 83) < MiscInformation.LevelPenalty(94, 83)
            && MiscInformation.PartyPenalty(80, []) == 1, "experience penalty");
        check(SkillDps.Value(new(0, 1, 10, 5, 2, 0, true)) == 5 && SkillDps.Value(new(0, 1, 10, 5, 2, 0, false)) == 10 && SkillDps.Value(new(0, 1, 0, 0, 0, 7, false)) == 7, "skill DPS value");

        var damage = new DamageMemory();
        damage.Add(0, 100, 60);
        damage.Add(500, 50, 50);
        check(damage is { DpsAll: 150, DpsSingle: 110, HitAll: 50 }, "damage of the last second");
        damage.Add(1200, 0, 0);
        check(damage is { DpsAll: 50, MaxAll: 150, HitSingle: 50 }, "older damage leaves, the peak stays");

        // The number the server sends for it (InstanceEntities.ObjectTypeHash).
        check(ServerData.TypeHash("Metadata/MiscellaneousObjects/Monolith") == 0x481350BE && ServerData.TypeHash("Metadata/Chests/Chest1") == 0x7FA0097E && ServerData.TypeHash("Metadata/Characters/Str") == 0x2EB03319, "object type hash");
        check(PreloadAlert.Match("Metadata/Chests/StrongBoxes/StrongboxDivination")?.Text.Contains("Diviner") == true && PreloadAlert.Match("Metadata/Nothing") is null, "the longest preload rule wins");
        check(ConfigFile.TryColor("FF8000", out uint orange) && orange == OverlayColors.Rgba(255, 128, 0) && ConfigFile.TryColor("#FF8000C0", out uint seeThrough) && seeThrough >> 24 == 0xC0
            && !ConfigFile.TryColor("orange", out _), "colors in config files");
        check(!ItemAlert.IsOthers(null), "an item without allocation is free");

        Labyrinth(check);
        Map(check);
        RadarParts(check);
        Coroutines(check);
        Items(check);
        Filters(check);
        Tree(check);
        check(DevTree.TypeName(typeof(Dictionary<string, List<int>>)) == "Dictionary<String, List<Int32>>" && DevTree.IsSimple(typeof(int?)) && !DevTree.IsSimple(typeof(List<int>)), "DevTree type names");
    }

    static void Map(Action<bool, string> check)
    {
        // The game's atlas: 896x3328, 14 x 52 cells. Row 14 of the table is the second line's first picture.
        check(Graphics.TryGetCell(896, 3328, 14, 14, out Vector2 uv0, out Vector2 uv1) && uv0 == new Vector2(0f, 1f / 52f) && Vector2.Distance(uv1, new(1f / 14f, 2f / 52f)) < 1e-5f
            && Graphics.TryGetCell(896, 3328, 14, 727, out _, out _) && !Graphics.TryGetCell(896, 3328, 14, 728, out _, out _), "cells of the game's icon atlas");
        var screen = new Vector2(1920, 1080);
        Vector2 east = MapView.Delta(10, 0, 0, screen.Length(), MapView.LargeScale(screen, 1f)), far = MapView.Delta(10, 0, 0, screen.Length(), MapView.LargeScale(screen, 2f));
        check(east is { X: > 12 and < 13.5f, Y: < -9 and > -11 } && Vector2.Distance(far, east * 2f) < 0.01f && MapView.Delta(0, 0, 5, 1, 1).Y == 5f, "places on the large map");
        var chest = new WorldEntitySnapshot(1, 1, WorldEntityKind.Chest, "Metadata/Chests/LegionChests/Chest", 0, 0, new(0, 0, 0));
        BaseIcon icon = ChestRules.Build(chest, "Coffer", new IconsBuilderSettings(), "LegionGeneric");
        check(icon is { GameIcon: "LegionGeneric", Text: "Generic" } && ChestRules.Build(chest, "Coffer", new IconsBuilderSettings(), null) is { GameIcon: null, Text: "Coffer" }, "Legion chest: the game's picture, else its name");
    }

    static void Labyrinth(Action<bool, string> check)
    {
        LabyrinthRoom Room(int section, float x, float y) => new("a", "Room", section, x, y, [], [], 0);
        Vector2[] places = AdvancedUberLabLayout.Place([Room(0, 0, 0), Room(0, 4, 2), Room(1, 10, 1), Room(1, 12, 0)]);
        check(places[0] == new Vector2(0, 0) && places[3].X == 1 && places[1].X < places[2].X && places.All(p => p is { X: >= 0 and <= 1, Y: >= 0 and <= 1 }), "lab sections follow each other");
        check(AdvancedUberLabLayout.Difficulty("EndGame_Labyrinth_x") == 4 && AdvancedUberLabLayout.Difficulty("2_Labyrinth_x") == 2 && AdvancedUberLabLayout.Difficulty("1_1_town") is null, "lab difficulty from the area");
    }

    static void Coroutines(Action<bool, string> check)
    {
        var steps = new List<string>();
        bool wait = true;
        var runner = new Runner("test");
        runner.Run(new Coroutine(Outer(), null, "outer"));
        runner.Update();
        runner.Update();
        check(steps.SequenceEqual(["start", "inner"]), "a coroutine waits inside another");
        wait = false;
        runner.Update();
        check(steps.SequenceEqual(["start", "inner", "end"]) && runner.Coroutines.Count == 0 && runner.FinishedCoroutines.Count == 1, "and goes on after it");
        runner.Run(new Coroutine(Broken(), null, "broken"));
        runner.Update();
        runner.Update();
        check(runner.Coroutines.Count == 0, "one that throws ends alone");

        IEnumerator Outer()
        {
            steps.Add("start");
            yield return Inner();
            steps.Add("end");
        }
        IEnumerator Inner()
        {
            steps.Add("inner");
            yield return new WaitFunction(() => wait);
        }
        static IEnumerator Broken()
        {
            yield return null;
            throw new InvalidOperationException("boom");
        }
    }

    static void Items(Action<bool, string> check)
    {
        ModRecord Mod(string id, int level, params (string, int)[] weights) => new(id, id, 1, level, weights, []);
        ModRecord low = Mod("Life1", 1, ("ring", 1000), ("default", 0)), high = Mod("Life2", 50, ("ring", 1000), ("default", 0)), bodyOnly = Mod("Life3", 80, ("body", 1000), ("default", 0)),
            shaper = Mod("Shaper1", 80, ("ring_shaper", 500), ("default", 0));
        HashSet<string> ring = ["ring", "default"];
        check(ItemData.Rank(high, [low, high, bodyOnly], ring) == (1, 2) && ItemData.Rank(low, [low, high, bodyOnly], ring) == (2, 2), "mod tiers count what the base can roll");
        check(ItemData.Rank(shaper, [shaper], ring) == (1, 1) && !ItemData.CanRoll(bodyOnly, ring), "an influence mod has a tier");
        check(ItemFacts.TierOf("Metadata/Items/Maps/MapKeyTier12") == 12 && ItemFacts.TierOf("Metadata/Items/Maps/MapTier1_1") == 0, "map key tier");

        var settings = new PickItSettings();
        var rules = new Dictionary<ItemRarity, HashSet<string>> { [ItemRarity.Normal] = ["Onyx Amulet"] };
        bool Wants(ItemFacts item) => PickIt.Wants(item, settings, rules, new HashSet<string> { "Portal Scroll" });
        ItemFacts Item(string name, string type, ItemRarity rarity = ItemRarity.Normal) => new("", name, type, rarity) { Width = 1, Height = 1, ItemLevel = 80 };
        check(Wants(Item("Chaos Orb", "StackableCurrency")) && !Wants(Item("Portal Scroll", "StackableCurrency")) && Wants(Item("Onyx Amulet", "Amulet")) && !Wants(Item("Jade Amulet", "Amulet")), "pick up currency and the listed names");
        check(Wants(Item("Jade Amulet", "Amulet", ItemRarity.Rare)) && !Wants(Item("Iron Hat", "Helmet", ItemRarity.Rare)) && Wants(Item("Iron Hat", "Helmet", ItemRarity.Unique))
            && Wants(Item("Iron Hat", "Helmet") with { Sockets = 6 }) && !Wants(Item("Iron Hat", "Helmet") with { Sockets = 5, LargestLink = 5 }), "pick up by rarity and sockets");
        check(Wants(Item("Map (Tier 5)", "MapKey") with { MapTier = 5 }) && !Wants(Item("Arc", "Active Skill Gem")) && Wants(Item("Arc", "Active Skill Gem") with { Quality = 5 }), "pick up maps and gems");
        settings.RareRingsilvl.Value = 84;
        check(!Wants(Item("Gold Ring", "Ring", ItemRarity.Rare)), "a rare below the lowest item level stays");
        check(PickIt.Weights(["Chaos Orb = 100", "nonsense", "Mirror of Kalandra=x"]).Count == 1, "pick up weights");
    }

    static void Filters(Action<bool, string> check)
    {
        var gloves = new ItemFacts("Metadata/Items/Armours/Gloves/G1", "Iron Gauntlets", "Gloves", ItemRarity.Rare) { IsIdentified = false, ItemLevel = 70, Sockets = 4 };
        bool Fits(string conditions) => StashFilter.Parse($"x: {conditions}", out _)!.Matches(gloves);
        StashFilter chaos = StashFilter.Parse("Gloves:\t!identified,Rarity=Rare,ilvl>=60,ClassName=Gloves \t:Chaos Recipe", out _)!;
        check(chaos is { Name: "Gloves", Submenu: "Chaos Recipe" } && chaos.Matches(gloves) && !chaos.Matches(gloves with { ItemLevel = 59 }) && !chaos.Matches(gloves with { IsIdentified = true }), "stash filter: the original's example");
        check(Fits("ilvl<=70, sockets!=5, basename^Gaunt, path!^Boots") && Fits("ClassName=Ring|ClassName=Gloves") && !Fits("ClassName=Ring|ClassName=Belt") && !Fits("ilvl<70"), "stash filter: operations, OR");
        check(new[] { "no colon", "x: ", "x: ilvl>=high", "x: colour=red", "x: basename>5" }.All(l => StashFilter.Parse(l, out string error) is null && error.Length > 0), "stash filter: a wrong line is refused, never matches all");
        check(StashRefill.Parse("Portal Scrolls: Portal Scroll, 40, 12, 1") == new StashRefill("Portal Scrolls", "Portal Scroll", 40, 11, 0) && StashRefill.Parse("A: B, 40, 13, 1") is null, "stash refill line");
        check(StashAmounts.Take([40, 30, 20], 65) is [(0, 40), (1, 25)] && StashAmounts.Take([5000], 100) is [(0, 40)] && StashAmounts.Take([10], 25) is [(0, 10)] && StashAmounts.Take([], 5).Count == 0, "stash refill from several stacks");
    }

    static void Tree(Action<bool, string> check)
    {
        static string Address(params byte[] data) => Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_');
        check(PassiveTree.NodesOf("https://www.pathofexile.com/passive-skill-tree/3.25.0/" + Address(0, 0, 0, 6, 1, 0, 2, 0x01, 0x02, 0xFF, 0xFE, 1, 9, 9))!.SetEquals([0x0102u, 0xFFFEu]), "tree address of today");
        check(PassiveTree.NodesOf("http://pathofexile.com/fullscreen-passive-skill-tree/" + Address(0, 0, 0, 4, 1, 0, 0, 0x01, 0x02, 0x03, 0x04) + "?accountName=x")!.SetEquals([0x0102u, 0x0304u]), "older tree address");
        string code = Address(0, 0, 0, 6, 1, 0, 2, 0x01, 0x02, 0xFF, 0xFE, 1, 9, 9);
        check(((string[])["https://www.pathofexile.com/passive-skill-tree/ruthless/", "https://www.pathofexile.com/passive-skill-tree/ruthless-alternate/", "https://www.pathofexile.com/fullscreen-passive-skill-tree/3.29.0/",
            "https://www.pathofexile.com/passive-skill-tree/alternate/", "https://poeskilltree.com/?v=3.6.0#", "https://poeskilltree.com/", ""]).All(a => PassiveTree.NodesOf(a + code)?.SetEquals([0x0102u, 0xFFFEu]) == true), "every kind of tree address Path of Building takes");
        // Head, 2 nodes, 1 of a cluster jewel, 1 of the ascendancy, 1 mastery with its effect: small end first.
        byte[] planner = [5, 0, 0, 0, 3, 0, 40, 0, 1, 2, 0, 2, 0, 2, 1, 4, 3, 1, 0, 9, 9, 1, 0, 6, 5, 1, 0, 8, 7, 1, 1, 0, 0];
        check(PassiveTree.NodesOf("https://poeplanner.com/" + Address(planner))!.SetEquals([0x0102u, 0x0304u, 0x0506u, 0x0708u]) && PassiveTree.NodesOf("https://poeplanner.com/?v=3.25#" + Address(planner))!.Count == 4, "poeplanner address");
        planner[3] = 1;
        check(PassiveTree.NodesOf("https://poeplanner.com/" + Address(planner)) is null && PassiveTree.NodesOf(PassiveTree.UrlOf(3, 1, Enumerable.Range(1, 300).Select(i => (uint)i).Append(70000u)))!.Count == 300, "not a tree of the other game; an address written and read");
        Builds(check);
        check(PassiveTree.NodesOf("https://example.com/AAAA") is null && PassiveTree.NodesOf("https://www.pathofexile.com/passive-skill-tree/AAAA") is null, "other addresses are refused");

        check(PassiveTree.Degrees(16, 1) == 30 && PassiveTree.Degrees(16, 2) == 45 && PassiveTree.Degrees(40, 5) == 45 && PassiveTree.Degrees(40, 39) == 350 && PassiveTree.Degrees(6, 1) == 60, "places on a round");
        Dictionary<uint, PassiveTree.Node> tree = PassiveTree.Read(TreeFile());
        check(tree.Count == 2 && tree[7].Position == new Vector2(1000, -500) && tree[7].Links is [8] && Vector2.Distance(tree[8].Position, new Vector2(1000, -418)) < 0.1f, "passive tree file");

        var random = new Random(1);
        Vector2 offset = new(700, 450);
        // The Atlas: any zoom, some nodes not there.
        Vector2[] maps = [.. Enumerable.Range(0, 110).Select(_ => new Vector2(88 + random.NextSingle() * 858, 118 + random.NextSingle() * 708))];
        foreach (float zoom in (float[])[1.3f, 4.27f])
        {
            Vector2[] shown = [.. maps.Skip(20).Select(n => n * zoom + offset), .. Enumerable.Range(0, 150).Select(_ => new Vector2(random.Next(-600, 4000), random.Next(-600, 4000)))];
            random.Shuffle(shown);
            PassiveTree.Fit? atlas = PassiveTree.AlignAtlas(maps, shown, out _);
            check(atlas is { } a && MathF.Abs(a.Scale / zoom - 1f) < 0.002f && Vector2.Distance(a.Offset, offset) < 2f, $"the Atlas on the screen is found at zoom {zoom}");
        }
        check(PassiveTree.AlignAtlas(maps, [.. Enumerable.Range(0, 300).Select(_ => new Vector2(random.Next(0, 1920), random.Next(0, 1080)))], out _) is null, "and not in other controls");
    }

    /// <summary>A passive tree of two nodes, 7 at (1000, -500) and 8 below it at (1000, -418), linked.</summary>
    public static byte[] TreeFile()
    {
        var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        writer.Write((byte[])[3, 0, 2, 1, 6]);
        writer.WriteAll([1, 7, 1]); // one root: 7; one group
        writer.Write(1000f);
        writer.Write(-500f);
        writer.WriteAll([0, 0]);
        writer.Write((byte)0);
        writer.WriteAll([2, 7, 0, 0, 1, 8, 8, 1, 3, 0]); // node 7 in the middle, linked to 8, which is below it
        return stream.ToArray();
    }

    static void Builds(Action<bool, string> check)
    {
        check(PobImport.RawUrl("https://pobb.in/AbC_-1") == "https://pobb.in/pob/AbC_-1" && PobImport.RawUrl("https://pobb.in/u/me/abc") == "https://pobb.in/pob/u/me/abc" && PobImport.RawUrl("pob://pobbin/abc") == "https://pobb.in/pob/abc"
            && PobImport.RawUrl("https://pastebin.com/abc12") == "https://pastebin.com/raw/abc12" && PobImport.RawUrl("https://poe.ninja/pob/5a") == "https://poe.ninja/poe1/pob/raw/5a" && PobImport.RawUrl("https://poe.ninja/poe1/pob/5a") == "https://poe.ninja/poe1/pob/raw/5a"
            && PobImport.RawUrl("https://maxroll.gg/poe/pob/x1") == "https://maxroll.gg/poe/api/pob/x1" && PobImport.RawUrl("https://pob.codes/b/x1?a=1") == "https://api.pob.codes/x1/raw"
            && PobImport.RawUrl("https://rentry.co/x1") == "https://rentry.co/paste/x1/raw" && PobImport.RawUrl("https://poedb.tw/pob/x1") == "https://poedb.tw/pob/x1/raw", "the raw code behind every build site of Path of Building");
        check(PobImport.RawUrl("https://example.com/pobb.in/x") is null && PobImport.RawUrl("https://pobb.in/../x") is null && !PobImport.Takes("https://pobb.in.example.com/x") && PobImport.Takes("http://poeurl.com/dABz"), "other sites are not asked");

        string old = PassiveTree.UrlOf(1, 0, [5, 6, 7]);
        string xml = $"<PathOfBuilding><Tree activeSpec=\"2\"><Spec title=\"^7Level 30\" classId=\"1\" ascendClassId=\"2\" nodes=\"1,2,70000\"/><Spec nodes=\"3,4\"/><Spec title=\"old\"><URL>\n{old}\n</URL></Spec></Tree></PathOfBuilding>";
        IReadOnlyList<PobImport.Tree> trees = PobImport.Trees(Pack(xml));
        check(trees.Count == 3 && trees[0].Title == "Level 30" && !trees[0].Active && trees[1].Active && PassiveTree.NodesOf(trees[0].Url)!.SetEquals([1, 2]) && PassiveTree.NodesOf(trees[1].Url)!.SetEquals([3, 4])
            && PassiveTree.NodesOf(trees[2].Url)!.SetEquals([5, 6, 7]), "every tree of a build code");
        check(Refused("eNabc") && Refused(Pack("<PathOfBuilding2/>")) && Refused(Pack("<PathOfBuilding/>")) && Refused(Pack("<!DOCTYPE a [<!ENTITY b \"c\">]><PathOfBuilding>&b;</PathOfBuilding>")), "bad codes are refused");

        static string Pack(string xml)
        {
            using var packed = new MemoryStream();
            using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) zlib.Write(System.Text.Encoding.UTF8.GetBytes(xml));
            return Convert.ToBase64String(packed.ToArray()).Replace('+', '-').Replace('/', '_');
        }

        static bool Refused(string code)
        {
            try { return PobImport.Trees(code) is null; }
            catch (InvalidDataException) { return true; }
        }
    }

    static void RadarParts(Action<bool, string> check)
    {
        // Two rooms with a wall between them and a door at the top.
        byte[] walk = new byte[30 * 20];
        for (int y = 1; y < 19; y++) for (int x = 1; x < 29; x++) if (x != 15 || y == 17) walk[y * 30 + x] = 1;
        var grid = new MapHackPath.WalkGrid("a", 60, 40, 2, 30, 20, walk);
        byte[] field = RadarMap.Field(grid, new Vector2(50, 5));
        List<(int X, int Y)> way = RadarMap.Way(grid, field, 5, 5);
        check(way[0] == (2, 2) && way[^1] == (25, 2) && way.Contains((15, 17)) && way.All(c => grid.IsWalkable(c.X, c.Y)) && way.Zip(way.Skip(1)).All(s => Math.Abs(s.First.X - s.Second.X) <= 1 && Math.Abs(s.First.Y - s.Second.Y) <= 1), "Radar: the way leads through the door");
        walk[17 * 30 + 15] = 0;
        check(RadarMap.Way(grid, RadarMap.Field(grid, new Vector2(50, 5)), 5, 5).Count == 0, "Radar: no way through a wall");

        RadarOutline flat = RadarOutline.Draw(grid, (_, _) => 0f)!, high = RadarOutline.Draw(grid, (_, _) => -10f * MapHackPath.GridToWorld)!;
        // The cell (1, 1) is an edge: its middle is at right 0, up 6.
        int at = ((int)(flat.Top - 6) / 2 * flat.Width + (int)(0 - flat.Left) / 2) * 4;
        check(flat.Rgba[at] == 255 && flat.Rgba.Count(b => b == 0) > flat.Rgba.Length / 2 && high.Top == flat.Top + 10 && high.Left == flat.Left, "Radar: outline of the ground, higher ground further up");
        // The player on the ground, the place 40 world units above: the picture's dot must lie where names and ways are drawn.
        RadarOutline hill = RadarOutline.Draw(grid, (x, _) => x < 20 ? 0f : -40f)!;
        var map = new MapView(new WorldEntitySnapshot(1, 1, WorldEntityKind.Player, "", 5, 5, new(0, 0, 0)), default, new(1920, 1080), new(960, 520), 2203f, 1365f, 9f);
        map.TryProject(57, 37, -40f, out Vector2 corner);
        map.TryPlace(hill, out Vector2 min, out Vector2 max, out Vector2 uv0, out Vector2 uv1);
        Vector2 dot = (uv0 + (corner - min) / (max - min) * (uv1 - uv0)) * new Vector2(hill.Width, hill.Height);
        check(hill.Rgba[((int)dot.Y * hill.Width + (int)dot.X) * 4] == 255 && hill.Rgba[((int)dot.Y * hill.Width + (int)dot.X + 3) * 4] == 0 && MathF.Abs(dot.Y - 1f) < 0.5f, "Radar: outline and ways lie on each other");
        check(RadarOutline.Draw(new MapHackPath.WalkGrid("a", 4, 4, 2, 2, 2, new byte[4]), (_, _) => 0f) is null, "Radar: no ground, no outline");
        // A cell in the middle of the first room is ground but no edge; the wall is neither.
        byte Alpha(OutlineKind kind, int x, int y, int side = 4096)
        {
            RadarOutline o = RadarOutline.Draw(grid, (_, _) => 0f, new OutlineStyle(kind, side))!;
            float right = (x - y + 0.5f) * 2f, up = (x + y + 0.5f) * 2f;
            return o.Rgba[((int)((o.Top - up) / (o.Top - o.Bottom) * o.Height) * o.Width + (int)((right - o.Left) / (o.Right - o.Left) * o.Width)) * 4 + 3];
        }
        check(Alpha(OutlineKind.Edges, 8, 9) == 0 && Alpha(OutlineKind.Soft, 8, 9) == 0 && Alpha(OutlineKind.Soft, 14, 9) > 0 && Alpha(OutlineKind.Blocked, 8, 9) == 0 && Alpha(OutlineKind.Blocked, 15, 9) == 255
            && Alpha(OutlineKind.Both, 8, 9) == 255 && RadarOutline.Draw(grid, (_, _) => 0f, new OutlineStyle(LargestSide: 20)) is { Width: <= 20, Height: <= 20 }, "Radar: the kinds of the picture and its size");
        RoomOnMap wide = new(new("a", 0, 0, 1, 1), new(0, 0), new(100, 0), new(100, 100), new(0, 100)), small = new(new("b", 0, 0, 1, 1), new(40, 40), new(80, 40), new(80, 80), new(40, 80));
        check(RoomOnMap.Under([wide, small], new(61, 61)) == small && RoomOnMap.Under([wide, small], new(30, 30)) == wide && RoomOnMap.Under([wide, small], new(10, 50)) is null, "Radar: the room under the mouse");
        string dump = Path.Combine(Path.GetTempPath(), $"radar-dump-{Environment.ProcessId}");
        new RadarDump("Town", 2, 1, [1f, 2f], [1, 0], [1, 1], [new(0, 0, 23, 23, ["waypoint"])], [new("a", 0, 23, 0, 23)]).Write(dump, compress: true);
        using (var zip = new System.IO.Compression.GZipStream(File.OpenRead(dump + ".json.gz"), System.IO.Compression.CompressionMode.Decompress))
        {
            var json = System.Text.Json.JsonDocument.Parse(zip).RootElement;
            check(json.GetProperty("Walk")[0].GetInt32() == 1 && json.GetProperty("Tiles")[0].GetProperty("Tiles")[0].GetString() == "waypoint" && json.GetProperty("Rooms")[0].GetProperty("MaxX").GetInt32() == 23, "Radar: the dump");
        }
        File.Delete(dump + ".json.gz");
        check(Graphics.DirectionCell(new(10, -10)) == (0, 0) && Graphics.DirectionCell(new(50, 50)) == (2, 1) && Graphics.DirectionCell(new(-100, 100)) == (4, 2) && Graphics.DirectionCell(new(-5, -5)) == (6, 0), "arrows: where to and how far");
        check(IconsBuilder.SpriteOf("1,8") == 50 && IconsBuilder.SpriteOf("7, 7") == 49 && IconsBuilder.SpriteOf("8,1") == 0 && IconsBuilder.SpriteOf("FF0000") == 0, "icons: cells of the player's picture");
        check(ItemAlert.IsBoring("Portal Scroll") && !ItemAlert.IsBoring("Chaos Orb"), "alert: no scrolls");
        check(GameMap.IsSane(new(0, 0), new(0, -20), 1f) && !GameMap.IsSane(new(float.NaN, 0), default, 1f) && !GameMap.IsSane(default, default, 0f) && !GameMap.IsSane(default, new(5000, 0), 1f), "Map: only sane values from the game's memory");

        Dictionary<string, TargetDescription[]> file = RadarMap.ReadTargets("""
            { "*": [{ "Name": "waypoint", "DisplayName": "Waypoint" }], "Map*": [{ "Name": "Metadata/Boss", "TargetType": "Entity", "DisplayName": "Boss", }, { "Name": "gone", "Alternatives": [{ "Name": "*/ro?m.tdt", "ExpectedCount": 2 }] }] }
            """);
        List<TargetDescription> targets = RadarMap.TargetsOf(file, "MapWorldsX");
        check(targets.Count == 3 && targets[1].TargetType == TargetType.Entity && RadarMap.TargetsOf(file, "1_1_2").Count == 1, "Radar: targets.json by area");
        var tiles = new RadarTiles(new RadarSnapshot("MapWorldsX", 3, 2, [new("a/way.tdt", "waypoint"), new("a/room.tdt", "")], [0, 0xFFFF, 1, 1, 0, 1], [new("a/big.arm", 2, 2, 10, 20)]));
        check(tiles.Places["waypoint"].SequenceEqual([new(11.5f, 11.5f), new(34.5f, 34.5f)]) && tiles.Places["a/room.tdt"].Count == 3, "Radar: tiles from the server");
        check(RadarMap.Find(targets[2], [tiles.Places], tiles.Rooms, grid).Length == 2 && RadarMap.Find(targets[1], [tiles.Places], tiles.Rooms, grid).Length == 0
            && RadarMap.Find(new TargetDescription { Rooms = ["*/big.arm"] }, [tiles.Places], tiles.Rooms, grid) is [{ X: 7, Y: 12 }], "Radar: targets by file, alternative and room");
        check(RadarMap.Cluster([new(5, 5), new(7, 5), new(51, 9), new(53, 9)], 2, grid).Length == 2 && RadarMap.Cluster([new(5, 5)], 10, grid) is [{ X: 5, Y: 5 }], "Radar: groups of places");
    }

    static void WriteAll(this BinaryWriter writer, ReadOnlySpan<uint> numbers)
    {
        foreach (uint n in numbers) writer.Write(n);
    }
}
