using System.Text.Json;
using FilthyCheater.Client;

static void Check(bool ok, string what) { if (!ok) throw new Exception("FAILED: " + what); Console.WriteLine("ok   " + what); }
static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

var pairs = AutoKeys.Pairs("T=blood_rage, R = steelskin;3").ToArray();
Check(pairs.Length == 3 && pairs[0] == ("T", "blood_rage") && pairs[1] == ("R", "steelskin") && pairs[2] == ("3", ""), "rule pairs split by comma, space and semicolon");
Check(Keys.Parse("1") == '1' && Keys.Parse("q") == 'Q' && Keys.Parse("F5") == 0x74 && Keys.Parse("num3") == 0x63 && Keys.Parse("pgup") == 0x21, "key names");
Check(Keys.Parse("") == 0 && Keys.Parse("nonsense") == 0 && Keys.Parse("F99") == 0, "blank or unknown key is no key");
Check(AutoKeys.Seconds("4") == 4000 && AutoKeys.Seconds("0.5") == 500 && AutoKeys.Seconds("0.1") == 0 && AutoKeys.Seconds("x") == 0, "timed skill seconds");
Check(Enumerable.Range(0, 256).All(vk => vk == 0 || Keys.Parse(Keys.Name((ushort)vk)) == vk), "every key name reads back");
Check(MapIcons.TryClassify("StrongboxHeist", out var k1, out _) && k1 == MapIconKind.Strongbox, "strongbox before heist");
Check(MapIcons.TryClassify("SumgglersCache", out var k2, out _) && k2 == MapIconKind.Smuggler, "GGG's typo still a smuggler cache");
Check(MapIcons.TryClassify("HarvestPortal", out var harvestPortalKind, out var harvestPortalLabel)
    && harvestPortalKind == MapIconKind.Harvest && harvestPortalLabel == "古灵庄园"
    && MapIcons.TryClassify("HarvestOshabiBoss", out var harvestBossKind, out var harvestBossLabel)
    && harvestBossKind == MapIconKind.Harvest && harvestBossLabel == "古灵庄园",
    "an unfinished Sacred Grove portal and its boss are Harvest 古灵庄园 anchors");
Check(MapIcons.IsHarvestGroveDisplayName("古灵庄园(The Sacred Grove)")
    && MapIcons.IsHarvestGroveDisplayName("古灵庄园")
    && MapIcons.IsHarvestGroveDisplayName("The Sacred Grove")
    && !MapIcons.IsHarvestGroveDisplayName("区域入口")
    && !MapIcons.IsHarvestGroveDisplayName("石塔入口"),
    "only the generic AreaTransition named Sacred Grove is promoted to the Harvest label");
Check(MapIcons.IsReturnHarvestPortal("HarvestPortal", "圆形秘窖[飞天怪](Silo)")
    && !MapIcons.IsReturnHarvestPortal("HarvestPortal", "古灵庄园(The Sacred Grove)")
    && !MapIcons.IsReturnHarvestPortal("Entrance", "圆形秘窖[飞天怪](Silo)")
    && !MapIcons.IsReturnHarvestPortal("HarvestPortal", ""),
    "the HarvestPortal return side is demoted instead of stealing the single Harvest slot");
Check(MapIcons.IsHarvestActivityIcon("HarvestCollectorBlue", isHidden: false)
    && !MapIcons.IsHarvestActivityIcon("HarvestCollectorBlue", isHidden: true)
    && MapIcons.IsHarvestActivityIcon("HarvestPlantBoosterBlue", isHidden: false)
    && MapIcons.IsHarvestActivityIcon("HarvestOshabiBoss", isHidden: false)
    && !MapIcons.IsHarvestActivityIcon("HarvestPortal", isHidden: false)
    && !MapIcons.IsHarvestActivityIcon("HarvestHorticraftingStation", isHidden: false)
    && !MapIcons.IsHarvestActivityIcon("HarvestSeedCache", isHidden: false),
    "visible Harvest extractors/tree/boss signal an active grove; the portal and persistent station do not");
Check(MapIcons.IsAscendancyTrialPortal("EntrancePortal", "升华试炼")
    && MapIcons.IsAscendancyTrialPortal("EntrancePortal", "Trial of Ascendancy")
    && !MapIcons.IsAscendancyTrialPortal("EntrancePortal", "区域出口")
    && !MapIcons.IsAscendancyTrialPortal("Entrance", "升华试炼")
    && !MapIcons.IsAscendancyTrialPortal("LabyrinthDoor", "升华试炼"),
    "only the named Ascendancy Trial entrance portal is recognized");
Check(MapIcons.LabelForIcon("EntrancePortal", MapIconKind.Exit, "区域出口", "升华试炼(Trial of Ascendancy)") == "升华试炼"
    && MapIcons.LabelForIcon("EntrancePortal", MapIconKind.Exit, "区域出口", "圆形秘窖(Silo)") == "区域出口"
    && MapIcons.LabelForIcon("LabyrinthDoor", MapIconKind.Exit, "区域出口", "升华试炼") == "区域出口"
    && MapIcons.LabelForIcon("HarvestPortal", MapIconKind.Harvest, "古灵庄园", "升华试炼") == "古灵庄园",
    "only the Exit EntrancePortal with the trial name is relabelled 升华试炼");
foreach (string subicon in new[]
         {
             "HarvestCollectorBlue", "HarvestCondenserNeutral", "HarvestDisperserPurple",
             "HarvestStanchionYellow", "HarvestHorticraftingStation", "HarvestPlantBoosterRed", "HarvestSeedCache",
         })
    Check(!MapIcons.TryClassify(subicon, out _, out _),
        "Harvest ambient garden subicon is not an event label: " + subicon);
Check(MapIcons.IsSmugglersCacheIcon("HeistSumgglersCache")
    && MapIcons.TryClassify("HeistSumgglersCache", out var cacheKind, out var cacheLabel)
    && cacheKind == MapIconKind.Smuggler && cacheLabel == "走私者秘藏",
    "the real HeistSumgglersCache row is a Smuggler's Cache, not a Heist objective");
Check(MapIcons.TryClassify("HeistAgility", out var heistKind, out _) && heistKind == MapIconKind.Heist,
    "real Heist contract/lock icons stay Heist");
Check(MapIcons.IsCompletedEntityIcon(MapIconKind.Smuggler, true, true, true, isOpened: true)
    && !MapIcons.IsCompletedEntityIcon(MapIconKind.Smuggler, true, true, true, isOpened: false)
    && !MapIcons.IsCompletedEntityIcon(MapIconKind.Heist, true, true, true, isOpened: true),
    "an opened Smuggler's Cache completes under Smuggler kind, not under Heist");
Check(!MapIcons.TryClassify("PlayerArrow", out _, out _), "unknown icon is skipped");
Check(MapIcons.TryClassify("BlightCore", out var blightCore, out var blightLabel)
    && blightCore == MapIconKind.Blight && blightLabel == "菌潮", "the Blight pump is the one event label");
foreach (string piece in new[]
         {
             "BlightPath", "BlightPathInactive", "BlightSpawner", "BlightMonster",
             "BlightPortalCold", "BlightPortalFire", "BlightPortalLightning", "BlightPortalMinion",
             "BlightPortalPhysical", "RewardBlight", "RewardChestBlight",
         })
{
    Check(MapIcons.IsBlightSubIcon(piece) && !MapIcons.TryClassify(piece, out _, out _),
    "Blight lane/portal/reward piece is not a second 菌潮 map icon: " + piece);
}
Check(!MapIcons.IsBlightSubIcon("BlightCore") && !MapIcons.IsBlightSubIcon("Shrine"),
    "the pump anchor and unrelated icons are not suppressed as Blight pieces");
Check(!MapIcons.IsBlightSubIcon("BlightBoss") && !MapIcons.TryClassify("BlightBoss", out _, out _),
    "BlightBoss stays a Boss target, not a second 菌潮 map icon");
Check(MapIcons.IsCompletedBlightTransition(true, 4)
    && MapIcons.IsCompletedBlightTransition(true, 5)
    && !MapIcons.IsCompletedBlightTransition(true, 3)
    && !MapIcons.IsCompletedBlightTransition(false, 4),
    "the Blight pump retires when its Transitionable state reaches victory/defeat 4");
foreach (var (anchor, expectedKind, expectedLabel) in new (string, MapIconKind, string)[]
         {
             ("Entrance", MapIconKind.Exit, "区域入口"),
             ("EntrancePortal", MapIconKind.Exit, "区域出口"),
             ("AreaTransition", MapIconKind.Exit, "区域出口"),
             ("Stairs", MapIconKind.Exit, "楼梯"),
             ("AncestralArenaEntrance", MapIconKind.Exit, "区域出口"),
             ("AzmeriWoodsEntrance", MapIconKind.Exit, "区域出口"),
             ("ExpeditionCavernEntrance", MapIconKind.Exit, "区域出口"),
             ("IncursionDoorLocked", MapIconKind.Exit, "区域出口"),
             ("IncursionDoorOpen", MapIconKind.Exit, "区域出口"),
             ("LabyrinthDoor", MapIconKind.Exit, "区域出口"),
             ("SynthesisFragmentEntrance", MapIconKind.Exit, "区域出口"),
             ("VaalSideArea", MapIconKind.Exit, "腐化区域入口"),
             ("LabyrinthLever", MapIconKind.Switch, "拉杆"),
             ("HarvestPlantBoosterBlue", MapIconKind.Harvest, "古灵庄园"),
             ("Abyss", MapIconKind.Abyss, "深渊"),
             ("AbyssPitActive", MapIconKind.Abyss, "深渊"),
             ("AbyssCrackActive", MapIconKind.Abyss, "深渊"),
             ("AbyssChestActive", MapIconKind.Abyss, "深渊"),
             ("AfflictionInitiator", MapIconKind.Delirium, "惊悸迷雾"),
             ("DeliriumBoss1", MapIconKind.Delirium, "惊悸迷雾"),
             ("DeliriumBossFinal", MapIconKind.Delirium, "惊悸迷雾"),
             ("RitualRune", MapIconKind.Ritual, "仪式"),
             ("ExpeditionDetonator", MapIconKind.Expedition, "先祖秘藏"),
             ("ExpeditionBoss", MapIconKind.Expedition, "先祖秘藏"),
             ("LegionInitiator", MapIconKind.Legion, "永恒军团"),
             ("LegionGeneric", MapIconKind.Legion, "永恒军团"),
             ("IncursionCraftingBench", MapIconKind.Incursion, "穿越"),
             ("IncursionArchitectReplace", MapIconKind.Incursion, "穿越"),
             ("IncursionArchitectUpgrade", MapIconKind.Incursion, "穿越"),
             ("Labyrinth", MapIconKind.Trial, "试炼"),
         })
{
    Check(MapIcons.TryClassify(anchor, out var actualKind, out var actualLabel)
        && actualKind == expectedKind && actualLabel == expectedLabel,
        "verified primary icon anchor: " + anchor);
}
foreach (string subicon in new[]
         {
             "AbyssPitInactive", "AbyssCrackInactive", "AbyssChestInactive", "AbyssPillar", "AbyssCrack",
             "RitualRuneFinished", "RewardChestDelirium", "RewardChestRitual", "RewardChestExpedition",
             "RewardChestLegion", "RewardChestHeist", "RewardChestLabyrinth",
             "ExpeditionChest1", "ExpeditionChest2", "ExpeditionChest3", "ExpeditionDynamite",
             "ExpeditionSpecialRemnant", "ExpeditionStash", "ExpeditionFaridunComander",
             "LegionCocoonCrystal", "IncursionCraftingBenchGem",
             "IncursionCraftingBenchSacrifice",
             "LabyrinthEnchant", "LabyrinthGoldKey", "LabyrinthSilverKey",
             "RewardLabyrinth",
         })
    Check(!MapIcons.TryClassify(subicon, out _, out _),
        "retired/reward/internal event icon is not an event label: " + subicon);
uint seenEvents = 0;
Check(MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Abyss)
    && !MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Abyss)
    && MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Harvest)
    && !MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Harvest)
    && MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Shrine)
    && MapIcons.TryTakeEventSlot(ref seenEvents, MapIconKind.Shrine),
    "multi-anchor league events take one slot, distinct shrines do not");
Check(MapIcons.IsSingleEventMarker(MapIconKind.Abyss) && MapIcons.IsSingleEventMarker(MapIconKind.Delirium)
    && MapIcons.IsSingleEventMarker(MapIconKind.Expedition) && MapIcons.IsSingleEventMarker(MapIconKind.Legion)
    && MapIcons.IsSingleEventMarker(MapIconKind.Harvest) && MapIcons.IsSingleEventMarker(MapIconKind.Heist)
    && MapIcons.IsSingleEventMarker(MapIconKind.Incursion) && MapIcons.IsSingleEventMarker(MapIconKind.Trial)
    && !MapIcons.IsSingleEventMarker(MapIconKind.Ritual) && !MapIcons.IsSingleEventMarker(MapIconKind.Strongbox)
    && !MapIcons.IsSingleEventMarker(MapIconKind.Essence) && !MapIcons.IsSingleEventMarker(MapIconKind.Altar),
    "single-event marker set keeps multi-altar/multi-shrine kinds independent");
var list = new List<MapIcon>();
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Shrine, "Shrine", 10, 10, 0, 0, 0));
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Shrine, "Shrine", 12, 11, 0, 0, 0));
MapIcons.AddDeduped(list, new MapIcon(MapIconKind.Essence, "Essence", 12, 11, 0, 0, 0));
Check(list.Count == 2, "same kind within 3 cells is one icon");
if (args is ["maphack-icons"]) { Console.WriteLine("all ok"); return; }

var map = new MapHackSettings();
Check(map.IconKinds.Value == (1u << Enum.GetValues<MapIconKind>().Length) - 1 && map.IsTargetEnabled(MapTargetKind.Boss), "every icon kind and target is on at first");
map.IconKinds.Load(Json("""["shrine", "Strongbox", "nope"]"""));
Check(map.IconKinds.Value == ((1u << (int)MapIconKind.Shrine) | (1u << (int)MapIconKind.Strongbox)), "icon kind names to mask");
SettingsContainer.FromJson(map, Json("""{"MaxTraceTargets": 99, "MobMinRarity": "rare", "Reveal": "yes", "Hotkey": "junk", "LargeMapZoom": 1.5, "Gone": 1}"""));
Check(map.MaxTraceTargets == 12 && map.MobMinRarity.Index == 2 && map.Reveal && map.Hotkey.Name == "F9" && map.LargeMapZoom == 1.5f, "settings: clamped, any spelling, wrong types ignored");
var copy = new MapHackSettings();
SettingsContainer.FromJson(copy, Json(SettingsContainer.ToJson(map).ToJsonString()));
Check(SettingsContainer.ToJson(copy).ToJsonString() == SettingsContainer.ToJson(map).ToJsonString(), "settings read back as written");
List<SettingsHolder> menu = SettingsParser.Parse(map);
Check(menu.Select(m => m.Name).SequenceEqual(["Toggle key", "Map", "Trace lines and target icons", "Monsters", "Map icons"]) && menu[1].Children.Count == 4, "menu groups by index and parentIndex");

if (args is not ["host"]) LogicCheck.Run(Check);
if (args is not ["logic"]) HostCheck.Run(Check);
Console.WriteLine("all ok");
