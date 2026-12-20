using FilthyCheater.Client;

static void Check(bool ok, string what) { if (!ok) throw new Exception("FAILED: " + what); Console.WriteLine("ok   " + what); }

var pairs = AutoKeys.Pairs("T=blood_rage, R = steelskin;3").ToArray();
Check(pairs.Length == 3 && pairs[0] == ("T", "blood_rage") && pairs[1] == ("R", "steelskin") && pairs[2] == ("3", ""), "rule pairs split by comma, space and semicolon");
Check(AutoKeys.Key("1") == '1' && AutoKeys.Key("q") == 'Q' && AutoKeys.Key("F5") == 0x74, "key names");
Check(AutoKeys.Key("") == 0 && AutoKeys.Key("nonsense") == 0 && AutoKeys.Key("F9") == 0x78, "blank or unknown key is no key, F9 stays F9");
Check(AutoKeys.Seconds("4") == 4000 && AutoKeys.Seconds("0.5") == 500 && AutoKeys.Seconds("0.1") == 0 && AutoKeys.Seconds("x") == 0, "timed skill seconds");
Check(MapIcons.TryClassify("StrongboxHeist", out var k1, out _) && k1 == MapIconKind.Strongbox, "strongbox before heist");
Check(MapIcons.TryClassify("SumgglersCache", out var k2, out _) && k2 == MapIconKind.Smuggler, "GGG's typo still a smuggler cache");
Check(!MapIcons.TryClassify("PlayerArrow", out _, out _), "unknown icon is skipped");
var list = new List<MapIcon>();
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Shrine, "Shrine", 10, 10, 0, 0, 0));
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Shrine, "Shrine", 12, 11, 0, 0, 0));
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Essence, "Essence", 12, 11, 0, 0, 0));
Check(list.Count == 2, "same kind within 3 cells is one icon");
Check(Combat.Short(950) == "950" && Combat.Short(12_345) == "12.3k" && Combat.Short(2_500_000) == "2.50M", "short numbers");
Check(MapIcons.Mask(null) == uint.MaxValue, "no icon kinds set means all");
Check(MapIcons.Mask(["shrine", "Strongbox", "nope"]) == ((1u << (int)MapIconKind.Shrine) | (1u << (int)MapIconKind.Strongbox)), "icon kind names to mask");
Check(MapIcons.KindKeys.Length == Enum.GetValues<MapIconKind>().Length && MapIcons.KindKeys[0] == "waypoint", "one setting name per icon kind");
