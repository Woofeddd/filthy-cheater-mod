using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LocalExile.Client.Host;
using LocalExile.Client.Host.Native;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

/// <summary>The built client DLL in LECE's host, with LECE's simulated game.</summary>
internal static class HostCheck
{
    const byte Click = 0x01, Bool = 0x02, Int = 0x03, Hotkey = 0x0F, Captured = 0x10;

    static readonly string[] Plugins =
    [
        "AdvancedTooltip", "AdvancedUberLabLayout", "DPSMeter", "Dev Tree", "EliteBar", "HealthBars", "IconsBuilder", "ItemAlert", "KillCounter", "MapsExchange", "MinimapIcons",
        "MiscInformation", "PassiveSkillTreePlanter", "Pickit", "PreloadAlert", "Radar", "Skill DPS", "Stashie", "XPBar", "Auto Keys", "MapHack",
    ];

    public static void Run(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "filthy-selfcheck-" + Guid.NewGuid().ToString("N"));
        string mods = Path.Combine(root, "Mods"), mod = Path.Combine(mods, "filthy-cheater-mod"), data = Path.Combine(mods, ".data", "filthy-cheater-mod");
        Copy(Path.Combine(AppContext.BaseDirectory, "mod", "client"), mod);
        Directory.CreateDirectory(data);
        // The released mod does without raw access, the code for it stays: first with it, at the end as released.
        string manifest = Path.Combine(mod, "mod.json"), released = File.ReadAllText(manifest);
        var allowed = System.Text.Json.Nodes.JsonNode.Parse(released)!;
        allowed["nativeClient"]!["rawAccess"] = true;
        allowed["nativeClient"]!["rawAccessJustification"] = "Self-check of the places read from the game.";
        File.WriteAllText(manifest, allowed.ToJsonString());
        File.WriteAllText(Path.Combine(data, "user-settings.json"), """{"mapHack": true, "eliteMax": 3, "panelX": 50, "barRarity": "magic", "iconKinds": ["shrine"], "hotkey": "F7", "eliteList": true, "dpsMeter": true, "runInfo": true, "healthBars": true}""");
        Directory.CreateDirectory(Path.Combine(data, "Builds"));
        File.WriteAllText(Path.Combine(data, "Builds", "test.txt"), PassiveTree.UrlOf(1, 0, [7, 8]));
        string example = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "examples", "HelloPlugin"));
        string source = Path.Combine(data, "Plugins", "Source", "HelloPlugin");
        Copy(example, source);
        try
        {
            using var game = new SimulatedNativeBridge();
            using var host = new ClientHostRuntime(game, new ClientHostOptions { ModsRootDirectory = mods });
            game.AddStockFile("Data/PassiveSkills.datc64", PassiveSkills());
            game.AddStockFile("metadata/passiveskillgraph.psg", LogicCheck.TreeFile());
            host.Start();
            game.SimulatedPreGameScreen = PreGameScreen.InGame;
            game.SetSimulatedLocalPlayer(new WorldEntitySnapshot(1, 0x100, WorldEntityKind.Player | WorldEntityKind.Alive, "Metadata/Characters/Str", 100, 100, new(1000, 1000, 0), 100, 100));
            Monster(100);
            game.AddSimulatedEntity(new WorldEntitySnapshot(3, 0x300, WorldEntityKind.Chest, "Metadata/Chests/Chest1", 105, 105, new(1050, 1050, 0)));
            game.SimulateAreaEntered(new AreaInfo("MapWorldsTest", "Test Map", 11, 80, 80, 7, false, false, false, []));
            // From straight above, the player in the middle.
            game.SimulatedCameraState = new CameraState(true, new(1000, 1000, -500), new(1000, 1000, 0), 1, 0, 1, 1, 1600, 900,
                [1 / 2000f, 0, 0, 0, 0, 1 / 2000f, 0, 0, 0, 0, 1, 0, -0.5f, -0.5f, 0, 1]);
            // Two rooms' worth of open ground in a wall, one exit, a shrine the game still hides.
            byte[] ground = new byte[100 * 200];
            for (int y = 20; y < 180; y++) ground.AsSpan(y * 100 + 10, 80).Fill(0x55);
            game.SetSimulatedTerrain(new TerrainInfo(8, 8, 200, 200, 100, ground.Length, 0, 0, 1), ground, minimapIcons:
            [
                new MinimapIconInfo(50, "AreaTransition", 0, 0, 150, 150, 1, 1, false, false),
                new MinimapIconInfo(51, "Shrine", 0, 0, 120, 60, 1, 1, true, false),
            ]);
            host.Loader.LoadModFromDirectory(mod);

            Wait(() => Status("paths") > 0, 3);
            check(Status("contours") > 0 && Status("mobs") == 1 && Status("packs") == 1 && Status("targets") == 2 && Status("paths") == 2 && Status("icons") == 1,
                "MapHack: outline, monster, trace lines to boss and exit, only the chosen icon kind");
            check(Shown("Badguy") && Shown("Test Map") && Shown("max aoe dps"), "elite bar, area panel and DPS meter draw in a map");
            JsonElement mapHack = Config("global", "MapHack.json");
            check(mapHack.GetProperty("Enable").GetBoolean() && mapHack.GetProperty("Hotkey").GetString() == "F7" && mapHack.GetProperty("IconKinds").GetArrayLength() == 1
                && ((string[])["EliteBar", "DPSMeter", "KillCounter", "HealthBars"]).All(p => Config("global", p + ".json").GetProperty("Enable").GetBoolean()), "0.2.0 settings taken over");
            check(File.Exists(Path.Combine(data, "config", "settings-0.2.0.json")), "0.2.0 settings kept as a copy");

            Monster(40);
            bool counted = false;
            Wait(() => counted = Shown("| 40%") && Shown("60"), 3);
            check(counted, "damage counted");
            Monster(0);
            Wait(() => Shown("kills: 1"), 3);
            check(Shown("kills: 1"), "kill counted");

            check(!Shown("HUD S3ttings"), "menu closed at first");
            Event(Hotkey, 0, 0, 0x7B, 0);
            Frames(2);
            check(Shown("HUD S3ttings") && Shown("ThemeEditor") && Plugins.All(p => Shown(p + "###name")), "F12 opens the menu, with all 21 plugins");

            // Every plugin's page and drawing once, with every panel: none may throw.
            var errors = new HashSet<string>();
            foreach (string page in Plugins)
            {
                Event(Click, 1, Widget(page + "###name", 13));
                Frames(2);
                if (!IsOn(page)) Event(Bool, 0, Widget("##on", 1, page + "###name"), 1);
                Frames(2);
                if (Shown("Exception")) errors.Add(page);
            }
            game.SimulatedActivePanels = GamePanel.Inventory | GamePanel.Stash | GamePanel.PassiveTree | GamePanel.MapDevice;
            Frames(100);
            if (Shown("Exception")) errors.Add("with panels");
            game.SimulatedActivePanels = GamePanel.Hud;
            Frames(100);
            if (Shown("Exception")) errors.Add("without panels");
            check(errors.Count == 0 && !Plugins.Any(p => Shown(p + " (stopped)")), $"all plugins on: no errors {string.Join(", ", errors)}");
            Event(Click, 1, Widget("ThemeEditor", 13));
            Frames(2);
            check(Shown("Save current theme settings to selected"), "ThemeEditor page");
            foreach (string page in Plugins.Except(["MapHack"]))
            {
                if (IsOn(page)) Event(Bool, 0, Widget("##on", 1, page + "###name"), 0);
                Frames(2);
            }

            // The game's own large map, moved by the player and zoomed in: the icons follow it.
            Event(Bool, 0, Widget("##on", 1, "IconsBuilder###name"), 1);
            Event(Bool, 0, Widget("##on", 1, "MinimapIcons###name"), 1);
            Event(Click, 1, Widget("MinimapIcons###name", 13));
            Frames(2);
            Event(Bool, 0, Widget("Draw Monster", 1), 1);
            // A normal one: its icon is a circle, written with its middle.
            game.AddSimulatedEntity(new WorldEntitySnapshot(4, 0x400, WorldEntityKind.Monster | WorldEntityKind.Alive, "Metadata/Monsters/Smallguy", 110, 100, new(1100, 1000, 0), 100, 100));
            GameMapMemory(new(100, 50), new(0, -20), 2f);
            Wait(() => DrawnAt(MonsterOnMap(new(100, 30), 2f)), 3);
            check(DrawnAt(MonsterOnMap(new(100, 30), 2f)) && !DrawnAt(MonsterOnMap(new(0, -20), 1f)), "MinimapIcons: place and zoom of the game's own map");
            Event(Bool, 0, Widget("##on", 1, "MinimapIcons###name"), 0);
            Event(Bool, 0, Widget("##on", 1, "IconsBuilder###name"), 0);
            game.SetSimulatedPanelHandle(GamePanel.Minimap, 0);
            Frames(2);

            // A build of two nodes on the game's own passive tree, before and after the player zooms in and moves it.
            Event(Bool, 0, Widget("##on", 1, "PassiveSkillTreePlanter###name"), 1);
            Event(Click, 1, Widget("PassiveSkillTreePlanter###name", 13));
            Frames(2);
            Event(Int, 0, Widget("Build Files", 4), 0, 0, 0, 0);
            Frames(2);
            game.SimulatedActivePanels = GamePanel.PassiveTree;
            TreeMemory(-9850, -10750, 0.25f);
            Wait(() => DrawnAt(new(900, 300)), 3);
            check(DrawnAt(new(900, 300), 12.5f) && DrawnAt(new(900, 320.5f), 12.5f) && DrawnAt(new(900, 300), 900) && !Shown("Could not find the nodes"), "PassiveSkillTreePlanter: line and circles on the nodes of the build");
            TreeMemory(-12450, -11350, 0.5f);
            Wait(() => DrawnAt(new(500, 300)), 3);
            check(DrawnAt(new(500, 300), 25) && DrawnAt(new(500, 341), 25) && !DrawnAt(new(900, 300)), "PassiveSkillTreePlanter: they follow the tree");
            Event(Bool, 0, Widget("##on", 1, "PassiveSkillTreePlanter###name"), 0);
            game.SimulatedActivePanels = GamePanel.Hud;
            Frames(2);

            // Two uniques on the ground, the nearer one is somebody else's.
            Event(Bool, 0, Widget("##on", 1, "Pickit###name"), 1);
            GroundItem(10, 101, 300);
            GroundItem(11, 104, 600);
            game.SetSimulatedWorldItemAllocation(10, ownerAllocationKey: 99, isPermanentlyAllocated: true);
            Frames(20);
            check(game.LastSimulatedOverlayInput is null, "Pickit waits for its key");
            game.SimulateKeyEvent(0x70, KeyModifiers.None, isDown: true);
            Wait(() => game.LastSimulatedOverlayInput is { Kind: OverlaySyntheticInputKind.MouseClick }, 3);
            check(game.LastSimulatedOverlayInput is { Kind: OverlaySyntheticInputKind.MouseClick, Code: 1, X: 650, Y: 410 }, "Pickit clicks the label of the item that is free");
            game.SimulateKeyEvent(0x70, KeyModifiers.None, isDown: false);
            Event(Bool, 0, Widget("##on", 1, "Pickit###name"), 0);
            Frames(20);

            Event(Click, 1, Widget("MapHack###name", 13));
            Frames(2);
            check(Shown("Trace lines and target icons") && Shown("Toggle key: F7"), "plugin page opens");
            Event(Click, 1, Widget("Toggle key: F7###key", 8));
            Frames(2);
            check(Shown("Press a key"), "hotkey button waits for a key");
            Event(Captured, 0, 0, 0x77, 0);
            Frames(2);
            check(Shown("Toggle key: F8"), "the pressed key is taken");
            Event(Hotkey, 0, 0, 0x77, 0);
            Wait(() => !Config("global", "MapHack.json").GetProperty("Enable").GetBoolean(), 4);
            check(!Config("global", "MapHack.json").GetProperty("Enable").GetBoolean(), "its hotkey turns the MapHack off, saved");

            game.SetSimulatedEntityLifePools(new EntityLifePoolsSnapshot(1, Pool(30), Pool(90), Pool(0), false, false));
            object? inputBefore = game.LastSimulatedOverlayInput;
            Frames(20);
            check(Equals(game.LastSimulatedOverlayInput, inputBefore), "Auto Keys off: no key pressed");
            Event(Hotkey, 0, 0, 0x79, 0);
            Wait(() => game.LastSimulatedOverlayInput is { Kind: OverlaySyntheticInputKind.KeyPress }, 3);
            check(game.LastSimulatedOverlayInput is { Kind: OverlaySyntheticInputKind.KeyPress, Code: '1' }, "F10: life at 30% presses the life flask");
            check(Shown("Auto Keys ON (F10): life 30% mana 90%"), "Auto Keys status line");
            Event(Hotkey, 0, 0, 0x79, 0);

            Event(Click, 1, Widget("Core", 13));
            Directory.CreateDirectory(Path.Combine(data, "config", "bosses"));
            Wait(() => Shown("bosses"), 3);
            Event(Int, 0, Widget("List profiles", 4), 0, 0, 0, 0);
            Wait(() => Config("core.json").GetProperty("Profiles").GetString() == "bosses", 3);
            Frames(2);
            check(!IsOn("MapHack") && Config("global", "MapHack.json").GetProperty("Hotkey").GetString() == "F8", "the old profile keeps its values");

            Wait(() => Shown("HelloPlugin###name"), 120);
            check(Shown("HelloPlugin###name"), "player plugin compiled from Source and loaded");
            Event(Click, 1, Widget("HelloPlugin###name", 13));
            Frames(2);
            check(Shown("Range (cells)"), "its settings are in the menu");
            Event(Bool, 0, Widget("##on", 1, "HelloPlugin###name"), 0);
            Wait(() => File.Exists(ConfigPath("bosses", "HelloPlugin.json")), 4);
            check(!Config("bosses", "HelloPlugin.json").GetProperty("Enable").GetBoolean(), "the checkbox turns it off, saved");

            string code = Path.Combine(source, "HelloPlugin.cs");
            File.WriteAllText(code, File.ReadAllText(code).Replace("Range (cells)", "Reach").Replace("public override void Render()\n    {", "public override void Render()\n    {\n        throw new Exception(\"boom\");\n#pragma warning disable CS0162"));
            Event(Click, 1, Widget("Core", 13));
            Frames(2);
            Event(Click, 1, Widget("Compile Source now", 8));
            Frames(2);
            Event(Click, 1, Widget("HelloPlugin###name", 13));
            Wait(() => Shown("Reach"), 120);
            check(Shown("Reach"), "changed source compiled and reloaded while running");
            Event(Bool, 0, Widget("##on", 1, "HelloPlugin###name"), 1);
            Wait(() => Shown("HelloPlugin (stopped)"), 4);
            check(Shown("HelloPlugin (stopped)") && Shown("HUD S3ttings"), "a plugin that throws is stopped, the others go on");
            Directory.Delete(Path.Combine(data, "Plugins", "Compiled", "HelloPlugin"), true);
            Wait(() => !Shown("HelloPlugin (stopped)"), 4);
            check(!Shown("HelloPlugin (stopped)"), "a deleted plugin is gone");

            var unload = host.Loader.UnloadModAsync("filthy-cheater-mod");
            for (int i = 0; i < 200 && !unload.IsCompleted; i++) Frames(1);
            check(unload is { IsCompletedSuccessfully: true, Result.WasLoaded: true }, "the mod unloads");
            Console.WriteLine($"     memory given back: {unload.Result.UnloadedCleanly}");

            File.WriteAllText(manifest, released);
            host.Loader.LoadModFromDirectory(mod);
            Frames(20); // the menu is still open, the profile is now "bosses"
            Event(Bool, 0, Widget("##on", 1, "PassiveSkillTreePlanter###name"), 1);
            Event(Click, 1, Widget("PassiveSkillTreePlanter###name", 13));
            Frames(2);
            Event(Int, 0, Widget("Build Files", 4), 0, 0, 0, 0);
            Frames(2);
            game.SimulatedActivePanels = GamePanel.PassiveTree;
            TreeMemory(-9850, -10750, 0.25f);
            Wait(() => Shown("Could not find the nodes"), 3);
            check(!released.Contains("rawAccess") && Shown("Could not find the nodes") && !DrawnAt(new(900, 300)), "as released, without raw access: the planned nodes are a list");

            // The control the tree is drawn in, with its middle at (12450, 12450): place in its own units, pixels for one of them. The game counts 1600 units on a screen of 900 pixels.
            void TreeMemory(float x, float y, float scale)
            {
                nint panel = game.AllocateSimulatedMemory(0x500), view = game.AllocateSimulatedMemory(0x200);
                Put(panel + 0x4c8, view);
                Put(view + 0x138, new Vector2(12450));
                Put(view + 0x168, scale * 1600 / 900);
                AddControl(panel, true, new UiRect(0, 0, 1600 * 16 / 9f, 1600));
                AddControl(view, true, new UiRect(x, y, 24900, 24900));
                game.SetSimulatedPanelHandle(GamePanel.PassiveTree, panel);
            }

            // The game's table with nodes 7 and 8 of the test's tree.
            static byte[] PassiveSkills()
            {
                const int Row = 0x162, GraphId = 0x30, Ascendancy = 0x66, Descendancy = 0x12E;
                byte[] table = new byte[4 + 2 * Row + 8 + 8];
                table[0] = 2;
                for (int i = 0; i < 2; i++)
                {
                    Span<byte> row = table.AsSpan(4 + i * Row, Row);
                    row[GraphId] = (byte)(7 + i);
                    row.Slice(Ascendancy, 16).Fill(0xFE); // none
                    row.Slice(Descendancy, 16).Fill(0xFE);
                }
                table.AsSpan(4 + 2 * Row, 8).Fill(0xBB);
                return table;
            }

            // The simulation numbers its controls itself; where a plugin reads the memory, the number has to be its address.
            void AddControl(nint handle, bool shown, UiRect rect) =>
                ((System.Collections.IDictionary)typeof(SimulatedNativeBridge).GetField("_nativeUiControls", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game)!)[handle] =
                    new SimulatedNativeBridge.SimulatedNativeUiControl { Handle = handle, Key = $"control{handle}", IsStockControl = true, Visible = shown, Rect = rect };

            void GameMapMemory(Vector2 shift, Vector2 first, float zoom)
            {
                game.EnableSimulatedNativeUi = true;
                nint panel = game.AllocateSimulatedMemory(0x400), large = game.AllocateSimulatedMemory(0x400), small = game.AllocateSimulatedMemory(0x400);
                Put(panel + 0x330, large);
                Put(panel + 0x338, small);
                foreach (nint map in (nint[])[large, small])
                {
                    Put(map, 0x140000000L);
                    Put(map + 0x320, shift);
                    Put(map + 0x328, first);
                    Put(map + 0x360, zoom);
                }
                // The game's UI is always 1600 units high.
                foreach (var (handle, shown) in ((nint, bool)[])[(panel, true), (large, true), (small, false)])
                {
                    AddControl(handle, shown, new UiRect(0, 0, 1600 * 16 / 9f, 1600));
                }
                game.SetSimulatedPanelHandle(GamePanel.Minimap, panel);
            }

            void Put<T>(nint at, T value) where T : unmanaged => game.WriteMemory(at, MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

            // Where that monster stands on a large map: 10 cells to the right of the player.
            static Vector2 MonsterOnMap(Vector2 shift, float zoom)
            {
                var screen = new Vector2(1600, 900);
                return screen / 2f + shift + MapView.Delta(10, 0, 0, screen.Length(), MapView.LargeScale(screen, zoom));
            }

            // With `next`: the number after the place, a circle's radius or a line's other end.
            bool DrawnAt(Vector2 at, float? next = null)
            {
                ReadOnlySpan<byte> frame = game.LastSubmittedOverlayFrame;
                for (int i = 0; i + 12 <= frame.Length; i++)
                {
                    if (Vector2.Distance(MemoryMarshal.Read<Vector2>(frame[i..]), at) < 0.1f && (next is not { } n || MathF.Abs(MemoryMarshal.Read<float>(frame[(i + 8)..]) - n) < 0.1f)) return true;
                }
                return false;
            }

            void Monster(int hp)
            {
                var kind = WorldEntityKind.Monster | (hp > 0 ? WorldEntityKind.Alive : 0);
                game.AddSimulatedEntity(new WorldEntitySnapshot(2, 0x200, kind, "Metadata/Monsters/Badguy", 110, 100, new(1100, 1000, 0), hp, 100, ItemRarity.Unique));
            }

            void GroundItem(uint id, int x, float labelX)
            {
                var item = new HoveredItemInfo((nint)(id * 0x100), 0, id, 0, 0, 0, 1, 1, "Metadata/Items/Rings/Ring1", "Iron Ring", 1, 1, ItemRarity.Unique, false, false);
                game.AddSimulatedEntity(new WorldEntitySnapshot(id, (nint)(id * 0x100), WorldEntityKind.WorldItem | WorldEntityKind.Targetable, "Metadata/MiscellaneousObjects/WorldItem", x, 100, new(x * 10, 1000, 0),
                    0, 0, ItemRarity.Unique, true, item));
                game.SetSimulatedWorldItemFilterResult(id, ItemFilterResult.Unevaluated with { Evaluated = true, IsVisible = true, LabelRect = new UiRect(labelX, 400, 100, 20) });
            }

            static LifePoolSnapshot Pool(int current) => new(current, 100, 0, 0, 0, 100, 0f);

            int Status(string what) => host.Overlay.TryInvokeControlAction("filthy-cheater-mod/maphack_status", null, out string json)
                && JsonDocument.Parse(json).RootElement.TryGetProperty(what, out JsonElement n) ? n.GetInt32() : -1;

            void Frames(int n)
            {
                for (int i = 0; i < n; i++) { host.TickFrame(); Thread.Sleep(5); }
            }

            void Wait(Func<bool> until, int seconds)
            {
                long end = Environment.TickCount64 + seconds * 1000;
                while (!until() && Environment.TickCount64 < end) Frames(2);
            }

            // A checkbox: id, state, label.
            bool IsOn(string page) => (Before("##on", 4, page + "###name") >> 24) != 0;

            bool Shown(string text) => game.LastSubmittedOverlayFrame.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

            void Event(byte kind, byte flags, uint widget, params byte[] payload) => game.EnqueueSimulatedOverlayEvents(
                [kind, flags, (byte)payload.Length, 0, .. BitConverter.GetBytes(widget), .. payload]);

            // A widget's id stands before its label in LECE's frame: id, then `between` bytes, the label's length, the label.
            uint Widget(string label, int between, string? before = null) => Before(label, between + 4, before);

            // The number `back` bytes before a label.
            uint Before(string label, int back, string? before = null)
            {
                ReadOnlySpan<byte> frame = game.LastSubmittedOverlayFrame;
                if (before is not null) frame = frame[..frame.IndexOf(Encoding.UTF8.GetBytes(before))];
                byte[] text = Encoding.UTF8.GetBytes(label);
                byte[] written = [(byte)text.Length, 0, .. text];
                int at = frame.LastIndexOf(written);
                if (at < 0) throw new Exception($"FAILED: no widget '{label}' in the frame");
                return BitConverter.ToUInt32(frame[(at - back)..]);
            }

            string ConfigPath(params string[] path) => Path.Combine([data, "config", .. path]);
            JsonElement Config(params string[] path) => JsonDocument.Parse(File.ReadAllText(ConfigPath(path))).RootElement;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }
}
