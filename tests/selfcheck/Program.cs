using System.Text.Json;
using FilthyCheater.Client;
using FilthyCheater.Core;
using LocalExile.Client.Sdk.Engine;

static void Check(bool ok, string what) { if (!ok) throw new Exception("FAILED: " + what); Console.WriteLine("ok   " + what); }
static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;
static MinimapIconInfo TestIcon(string iconId, bool hidden = false, uint entityId = 101) =>
    new(entityId, iconId, 0f, 0f, 0, 0, 0, 0, hidden, false);
static WorldEntitySnapshot TestEntity(uint entityId, WorldEntityKind kind, int hp = 100) =>
    new(entityId, 0, kind, "Metadata/Test", 0, 0, default, hp, Math.Max(hp, 100));
static WorldEntityExtraInfo TestExtra(uint entityId, bool hasTransitionable = false, byte transitionableState = 0,
    string displayName = "") =>
    new(entityId, 0, 0f, 0f, 0f, 0f, 0, hasTransitionable, transitionableState, false, false, false, false, displayName);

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

// 2026-12-26 lifecycle regression matrix. These use the real record types and the same IsFinished /
// ResolveHarvestAnchor methods MapHack calls. The old tests only proved helper booleans and missed two wiring bugs:
// a completed Harvest anchor was intentionally relabelled Exit, and GetEntity's raw snapshot never carried the
// enriched pump Transitionable fields (only GetEntityExtra does).
var harvestPortalIcon = TestIcon("HarvestPortal", entityId: 101);
var livePortal = TestEntity(101, WorldEntityKind.AreaTransition | WorldEntityKind.Targetable | WorldEntityKind.Alive);
Check(MapIcons.ResolveHarvestAnchor("HarvestPortal", MapIconKind.Harvest, "古灵庄园(The Sacred Grove)", true) == MapIconKind.Harvest
    && !MapIcons.IsFinished(harvestPortalIcon, MapIconKind.Harvest, livePortal, revealed: false, harvestActive: true),
    "an active forward Harvest portal stays 古灵庄园");
Check(MapIcons.ResolveHarvestAnchor("HarvestPortal", MapIconKind.Harvest, "古灵庄园(The Sacred Grove)", false) is null
    && MapIcons.IsFinished(harvestPortalIcon, MapIconKind.Harvest, livePortal, revealed: false, harvestActive: false),
    "a completed Harvest portal is omitted by the shared resolver and IsFinished, never demoted to Exit/区域出口");
Check(MapIcons.ResolveHarvestAnchor("HarvestPortal", MapIconKind.Harvest, "圆形秘窖(Silo)", true) == MapIconKind.Exit
    && MapIcons.ResolveHarvestAnchor("HarvestPortal", MapIconKind.Harvest, "圆形秘窖(Silo)", false) == MapIconKind.Exit
    && !MapIcons.IsFinished(harvestPortalIcon, MapIconKind.Exit, livePortal, revealed: false, harvestActive: false),
    "the grove-side return portal stays an ordinary Exit after completion");
Check(MapIcons.ResolveHarvestAnchor("Entrance", MapIconKind.Exit, "古灵庄园(Sacred Grove)", true) == MapIconKind.Harvest
    && MapIcons.ResolveHarvestAnchor("Entrance", MapIconKind.Exit, "古灵庄园(Sacred Grove)", false) is null
    && MapIcons.ResolveHarvestAnchor("EntrancePortal", MapIconKind.Exit, "区域出口", false) == MapIconKind.Exit
    && MapIcons.ResolveHarvestAnchor("AreaTransition", MapIconKind.Exit, "圆形秘窖(Silo)", false) == MapIconKind.Exit,
    "generic named Grove Exit is promoted only while active; ordinary exits are never hidden");
Check(!MapIcons.IsHarvestActivityIcon("HarvestHorticraftingStation", isHidden: false)
    && !MapIcons.IsHarvestActivityIcon("HarvestPortal", isHidden: false)
    && !MapIcons.IsFinished(harvestPortalIcon, MapIconKind.Harvest, livePortal, revealed: false, harvestActive: true),
    "persistent garden objects or the portal alone cannot keep a finished Harvest label active");

var essenceIcon = TestIcon("Essence", hidden: true, entityId: 202);
var liveEssence = TestEntity(202, WorldEntityKind.Targetable | WorldEntityKind.Alive);
var deadEssence = liveEssence with { Kind = WorldEntityKind.Targetable, Hp = 0 };
Check(!liveEssence.IsMonster && liveEssence.IsAlive && liveEssence.Hp > 0
    && !MapIcons.IsFinished(essenceIcon, MapIconKind.Essence, liveEssence, revealed: false),
    "an alive non-monster Essence marker is not completed");
Check(!deadEssence.IsMonster && !deadEssence.IsAlive && deadEssence.Hp <= 0
    && MapIcons.IsFinished(essenceIcon, MapIconKind.Essence, deadEssence, revealed: false),
    "a dead non-monster Essence marker is finished even hidden and not remembered as revealed");

var blightIcon = TestIcon("BlightCore", entityId: 303);
var rawPump = TestEntity(303, WorldEntityKind.Targetable | WorldEntityKind.Alive, hp: 40);
Check(!rawPump.HasTransitionable && rawPump.TransitionableState == 0
    && !MapIcons.IsFinished(blightIcon, MapIconKind.Blight, rawPump, revealed: false),
    "a raw GetEntity Blight snapshot has default Transitionable fields and alone is not completed");
var finishedPump = MapIcons.WithCompletionMetadata(rawPump, TestExtra(303, hasTransitionable: true, transitionableState: 4));
Check(finishedPump.HasTransitionable && finishedPump.TransitionableState == 4
    && MapIcons.IsFinished(blightIcon, MapIconKind.Blight, finishedPump, revealed: false),
    "GetEntityExtra says pump Transitionable=4: finished even without reveal memory");
var activePump = MapIcons.WithCompletionMetadata(rawPump, TestExtra(303, hasTransitionable: true, transitionableState: 3));
Check(!MapIcons.IsFinished(blightIcon, MapIconKind.Blight, activePump, revealed: false), "Blight state 3 is still active");
Check(!MapIcons.IsFinished(blightIcon, MapIconKind.Blight, MapIcons.WithCompletionMetadata(rawPump, null), revealed: false),
    "missing extra metadata must not fabricate a completed Blight pump");
Check(MapIcons.IsCompletedEntityIcon(MapIconKind.Shrine, true, true, false)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.Delve, true, true, false)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.MapOre, true, true, false)
    && !MapIcons.IsCompletedEntityIcon(MapIconKind.Shrine, true, true, true)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.Syndicate, true, false, true)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.Smuggler, true, true, true, isOpened: true)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.Strongbox, true, true, true, isOpened: true)
    && !MapIcons.IsCompletedEntityIcon(MapIconKind.Smuggler, true, true, true, isOpened: false)
    && MapIcons.IsCompletedEntityIcon(MapIconKind.Essence, true, false, false)
    && !MapIcons.IsCompletedEntityIcon(MapIconKind.Essence, true, true, true),
    "previously fixed shrine/delve/ore/syndicate/chest/Essence completion rules remain intact");
var liveMonster = TestEntity(505, WorldEntityKind.Monster | WorldEntityKind.Alive | WorldEntityKind.Targetable);
var deadMonster = liveMonster with { Kind = WorldEntityKind.Monster | WorldEntityKind.Targetable, Hp = 0 };
Check(!MapIcons.IsFinished(TestIcon("Breach", entityId: 505), MapIconKind.Breach, liveMonster, revealed: false)
    && MapIcons.IsFinished(TestIcon("Breach", entityId: 505), MapIconKind.Breach, deadMonster, revealed: false),
    "the generic dead-monster fallback still retires other event anchors and keeps live ones");
foreach (MapIconKind kind in Enum.GetValues<MapIconKind>())
{
    var hiddenProbe = TestIcon("HiddenProbe", hidden: true, entityId: 606);
    Check(MapIcons.IsFinished(hiddenProbe, kind, null, revealed: true),
        "revealed-then-hidden is finished for every icon kind: " + kind);
    if (kind != MapIconKind.Harvest)
        Check(!MapIcons.IsFinished(hiddenProbe, kind, null, revealed: false),
            "an unseen hidden icon stays eligible for HiddenIcons for: " + kind);
}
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
// 2026-12-26: the settings-panel font default is 14 px while non-panel overlays keep 18 px. Exercise the real
// ThemeEditor load/save path, not just constants. The checked-in user theme predates both fields, so missing keys
// must fall back to the split defaults; explicit legacy FontSize choices still seed both sizes.
string themeDir = Path.Combine(AppContext.BaseDirectory, "filthy-theme-default-check-" + Guid.NewGuid().ToString("N"));
try
{
    // Create the parent config directory first: ThemeEditor.try Save logs an IO failure instead of throwing,
    // so relying on Save to create both directory levels would make this test fail with a less useful error.
    Directory.CreateDirectory(Path.Combine(themeDir, SettingsContainer.ThemesFolder));
    var freshThemeSettings = new CoreSettings();
    var freshTheme = new ThemeEditor(themeDir, freshThemeSettings);
    string defaultThemeFile = Path.Combine(themeDir, SettingsContainer.ThemesFolder, "Default.hudtheme");
    using (JsonDocument freshThemeJson = JsonDocument.Parse(File.ReadAllText(defaultThemeFile)))
    {
        Check(freshTheme.PanelFontSize == 14f && freshTheme.OverlayFontSize == 18f
            && freshThemeJson.RootElement.GetProperty("PanelFontSize")[0].GetSingle() == 14f
            && freshThemeJson.RootElement.GetProperty("OverlayFontSize")[0].GetSingle() == 18f,
            "new theme: settings-panel font defaults to 14 px and non-panel overlay font stays 18 px");
    }
    File.WriteAllText(defaultThemeFile, """{"FontSize":[22]}""");
    var legacyTheme = new ThemeEditor(themeDir, new CoreSettings());
    Check(legacyTheme.PanelFontSize == 22f && legacyTheme.OverlayFontSize == 22f,
        "an explicit valid legacy FontSize choice still seeds both sizes");
    File.WriteAllText(defaultThemeFile, """{"FontSize":"bad"}""");
    var invalidLegacyTheme = new ThemeEditor(themeDir, new CoreSettings());
    Check(invalidLegacyTheme.PanelFontSize == 14f && invalidLegacyTheme.OverlayFontSize == 18f,
        "invalid legacy font data falls back to panel 14 / overlay 18, not the old shared 18");
}
finally
{
    try { Directory.Delete(themeDir, recursive: true); } catch { }
}
// Live full-tree comparison 2026-12-26: the open Betrayal board had 16 visible BetrayalTraitorInfo controls;
// the normal hideout dump had none. It has no GamePanel flag and its container (4814x3104) misses the generic bounds.
Check(MapIcons.IsKnownNativeBlockingMarker("BetrayalTraitorInfo", "")
    && MapIcons.IsKnownNativeBlockingMarker("", "升华试炼(Trial of Ascendancy)")
    && MapIcons.IsKnownNativeBlockingMarker("", "升华试炼"),
    "native blocking markers: Betrayal traitor card id and existing ascendancy trial title");
Check(!MapIcons.IsKnownNativeBlockingMarker("HUD", "背叛者帮助")
    && !MapIcons.IsKnownNativeBlockingMarker("betrayal_legend_button", "")
    && !MapIcons.IsKnownNativeBlockingMarker("BetrayalTraitorInfoChild", "地图")
    && !MapIcons.IsKnownNativeBlockingMarker("betrayaltraitorinfo", ""),
    "native blocking markers are exact names, not HUD/legend buttons, prefixes or loose case matches");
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
