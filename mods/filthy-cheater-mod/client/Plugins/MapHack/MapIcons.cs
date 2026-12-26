using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal enum MapIconKind : byte
{
    Waypoint, Checkpoint, Exit, Shrine, Strongbox, Essence, Breach, Abyss, Ritual, Expedition, Legion, Blight, Harvest,
    Delirium, Ultimatum, Heist, Syndicate, Incursion, Delve, Altar, Smuggler, Trial, Switch, Quest, MapOre,
}

internal readonly record struct MapIcon(MapIconKind Kind, string Label, float Gx, float Gy, float Wx, float Wy, float Wz, uint EntityId = 0);

/// <summary>
/// Remember which minimap icons were already revealed, per area instance (area id + generation seed). The old set
/// was cleared on every area change, so completed hidden icons came back after returning from the hideout to the
/// same map instance, and entity ids from one area could collide with another area.
/// </summary>
internal sealed class IconRevealMemory
{
    const int MaxAreas = 24;
    readonly Dictionary<string, HashSet<uint>> _sets = new(StringComparer.Ordinal);
    readonly Queue<string> _order = new();

    public HashSet<uint> ForArea(string? key)
    {
        if (string.IsNullOrEmpty(key)) return [];
        if (_sets.TryGetValue(key, out HashSet<uint>? found)) return found;
        HashSet<uint> set = [];
        _sets[key] = set;
        _order.Enqueue(key);
        while (_sets.Count > MaxAreas && _order.Count > 0)
        {
            string oldest = _order.Dequeue();
            if (!string.Equals(oldest, key, StringComparison.Ordinal)) _sets.Remove(oldest);
        }
        return set;
    }
}

/// <summary>
/// Map icons: every minimap icon of the area (the game's hidden ones too: strongboxes, shrines, essences, league
/// mechanics before you discover them) and the strongboxes among the chests around you, as a colored glyph on the map.
/// </summary>
internal static class MapIcons
{
    public const int MaxIconsPerFrame = 160;

    // Per kind: glyph, color. Same order as MapIconKind.
    private static readonly (string Glyph, uint Color)[] Style =
    [
        ("W", OverlayColors.Rgba(255, 226, 72, 255)),   // Waypoint
        ("C", OverlayColors.Rgba(255, 226, 72, 255)),   // Checkpoint
        (">", OverlayColors.Rgba(212, 120, 255, 255)),  // Exit
        ("S", OverlayColors.Rgba(90, 230, 120, 255)),   // Shrine
        ("$", OverlayColors.Rgba(255, 190, 40, 255)),   // Strongbox
        ("E", OverlayColors.Rgba(200, 110, 255, 255)),  // Essence
        ("B", OverlayColors.Rgba(170, 90, 255, 255)),   // Breach
        ("A", OverlayColors.Rgba(60, 220, 190, 255)),   // Abyss
        ("R", OverlayColors.Rgba(255, 70, 70, 255)),    // Ritual
        ("X", OverlayColors.Rgba(255, 150, 60, 255)),   // Expedition
        ("L", OverlayColors.Rgba(220, 220, 255, 255)),  // Legion
        ("Bl", OverlayColors.Rgba(190, 230, 60, 255)),  // Blight
        ("H", OverlayColors.Rgba(80, 200, 255, 255)),   // Harvest
        ("D", OverlayColors.Rgba(235, 235, 235, 255)),  // Delirium
        ("U", OverlayColors.Rgba(255, 110, 40, 255)),   // Ultimatum
        ("He", OverlayColors.Rgba(150, 200, 255, 255)), // Heist
        ("Sy", OverlayColors.Rgba(120, 255, 120, 255)), // Syndicate
        ("I", OverlayColors.Rgba(255, 200, 120, 255)),  // Incursion
        ("Dv", OverlayColors.Rgba(120, 180, 255, 255)), // Delve
        ("Al", OverlayColors.Rgba(255, 120, 200, 255)), // Altar
        ("Sm", OverlayColors.Rgba(200, 160, 110, 255)), // Smuggler
        ("T", OverlayColors.Rgba(255, 255, 160, 255)),  // Trial
        ("Sw", OverlayColors.Rgba(180, 180, 180, 255)), // Switch
        ("Q", OverlayColors.Rgba(120, 255, 255, 255)),  // Quest
        ("Or", OverlayColors.Rgba(240, 205, 120, 255)), // MapOre (Settlers map ore, not Delve)
    ];

    private static readonly uint BaseOutline = OverlayColors.Rgba(8, 10, 14, 225);
    private static readonly uint BaseText = OverlayColors.Rgba(10, 10, 14, 255);
    private static readonly uint BaseBadgeBg = OverlayColors.Rgba(14, 16, 22, 205);
    private static float _opacity = 1f;
    private static uint ColOutline = BaseOutline;
    private static uint ColText = BaseText;
    private static uint ColBadgeBg = BaseBadgeBg;

    /// <summary>Scales only alpha of the icon layer, following the shared MapHack Opacity setting.</summary>
    public static void SetOpacity(float opacity)
    {
        if (!float.IsFinite(opacity)) opacity = 1f;
        opacity = Math.Clamp(opacity, 0.1f, 1f);
        if (MathF.Abs(opacity - _opacity) < 0.0001f) return;
        _opacity = opacity;
        ColOutline = MapHackDraw.Fade(BaseOutline, opacity);
        ColText = MapHackDraw.Fade(BaseText, opacity);
        ColBadgeBg = MapHackDraw.Fade(BaseBadgeBg, opacity);
    }

    // Substring of the minimap icon id -> kind and label; first match wins (order matters: "Strongbox" before "Heist").
    private static readonly (string Key, MapIconKind Kind, string Label)[] Rules =
    [
        ("Waypoint", MapIconKind.Waypoint, "传送点"),
        ("Checkpoint", MapIconKind.Checkpoint, "检查点"),
        ("AreaTransition", MapIconKind.Exit, "区域出口"),
        ("EntrancePortal", MapIconKind.Exit, "区域出口"),
        ("Stairs", MapIconKind.Exit, "楼梯"),
        ("Shrine", MapIconKind.Shrine, "神龛"),
        ("Strongbox", MapIconKind.Strongbox, "保险箱"),
        ("Blight", MapIconKind.Blight, "菌潮"),
        ("Heist", MapIconKind.Heist, "夺宝奇兵"),
        ("Altar", MapIconKind.Altar, "祭坛"),
        ("Smuggler", MapIconKind.Smuggler, "走私者秘藏"),
        ("Sumggler", MapIconKind.Smuggler, "走私者秘藏"), // GGG typo in MinimapIcons.datc64
        ("Switch", MapIconKind.Switch, "开关"),
        ("Lever", MapIconKind.Switch, "拉杆"),
        ("Quest", MapIconKind.Quest, "任务"),
    ];

    /// <summary>Setting names of the kinds ("shrine", "strongbox", ...), in MapIconKind order.</summary>
    public static readonly string[] KindKeys = [.. Enum.GetNames<MapIconKind>().Select(n => n.ToLowerInvariant())];

    /// <summary>Localized captions shown for each kind, in MapIconKind order; KindKeys stay the persisted setting values.</summary>
    public static readonly string[] KindLabels =
    [
        "传送点", "检查点", "区域出口", "神龛", "保险箱", "精华", "裂隙", "深渊", "仪式", "先祖秘藏", "永恒军团", "菌潮",
        "庄园", "惊悸迷雾", "最后通牒", "夺宝奇兵", "不朽辛迪加", "穿越", "地心探索", "祭坛", "走私者秘藏", "试炼", "开关", "任务",
        "矿藏",
    ];
    // OreType* is the five Settlers map-ore outcrops, not Delve. Keep their exact ids out of the Delve bucket;
    // this also stops unrelated future "OreType..." icons being painted as Delve objectives.
    private static readonly (string Id, MapIconKind Kind, string Label)[] ExactRules =
    [
        // Area entrances/exits are navigation anchors, not league event labels. Keep them explicit so the
        // league-family narrowing below does not swallow IncursionDoor*, LabyrinthDoor or ExpeditionCavernEntrance
        // together with their old broad event prefix.
        ("Entrance", MapIconKind.Exit, "区域入口"),
        ("AncestralArenaEntrance", MapIconKind.Exit, "区域出口"),
        ("AzmeriWoodsEntrance", MapIconKind.Exit, "区域出口"),
        ("ExpeditionCavernEntrance", MapIconKind.Exit, "区域出口"),
        ("IncursionDoorLocked", MapIconKind.Exit, "区域出口"),
        ("IncursionDoorOpen", MapIconKind.Exit, "区域出口"),
        ("LabyrinthDoor", MapIconKind.Exit, "区域出口"),
        ("SynthesisFragmentEntrance", MapIconKind.Exit, "区域出口"),
        // Vaal side-area entrances use the dedicated MinimapIcons.VaalSideArea row (not an *Entrance* name).
        ("VaalSideArea", MapIconKind.Exit, "腐化区域入口"),
        // LabyrinthLever.ot is reused by many map switch objects outside the Labyrinth, not just a trial piece.
        ("LabyrinthLever", MapIconKind.Switch, "拉杆"),
        ("OreTypeVerisium", MapIconKind.MapOre, "矿藏"),
        ("OreTypePetrifiedWood", MapIconKind.MapOre, "矿藏"),
        ("OreTypeDemonCopper", MapIconKind.MapOre, "矿藏"),
        ("OreTypeCrimsonIron", MapIconKind.MapOre, "矿藏"),
        ("OreTypeBismuth", MapIconKind.MapOre, "矿藏"),
        // League events have many decorative/transient rows sharing the league name. Only the actual primary
        // anchors are listed here; Reward*, *Inactive and RitualRuneFinished were previously picked up by broad
        // substring rules and produced duplicate or stale labels. Keep these exact after reviewing the table.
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
        ("HarvestPortal", MapIconKind.Harvest, "古灵庄园"),
        // soultree.ot (Oshabi's tree before the boss emerges) uses this row; the generic planter rows stay excluded.
        ("HarvestPlantBoosterBlue", MapIconKind.Harvest, "古灵庄园"),
        ("HarvestOshabiBoss", MapIconKind.Harvest, "古灵庄园"),
        ("Essence", MapIconKind.Essence, "精华"),
        ("Breach", MapIconKind.Breach, "裂隙"),
        ("Abyss", MapIconKind.Abyss, "深渊"),
        ("UltimatumAltar", MapIconKind.Ultimatum, "最后通牒"),
        // IncursionPortalBase.ot (Alva's IncursionPortal1/2) uses the IncursionCraftingBench icon row.
        ("IncursionCraftingBench", MapIconKind.Incursion, "穿越"),
        ("IncursionArchitectReplace", MapIconKind.Incursion, "穿越"),
        ("IncursionArchitectUpgrade", MapIconKind.Incursion, "穿越"),
        ("Labyrinth", MapIconKind.Trial, "试炼"),
        ("DelveMineralVein", MapIconKind.Delve, "地心探索"),
        ("BetrayalSymbolCatarina", MapIconKind.Syndicate, "不朽辛迪加"),
        ("BetrayalSymbolDjinn", MapIconKind.Syndicate, "不朽辛迪加"),
        ("BetrayalSymbolCart", MapIconKind.Syndicate, "不朽辛迪加"),
    ];

    /// <summary>Bit per kind from the chosen names; not set means every kind.</summary>
    public static uint Mask(IReadOnlyList<string>? names)
    {
        if (names is null) return uint.MaxValue;
        uint mask = 0;
        foreach (string n in names)
        {
            int i = Array.IndexOf(KindKeys, n.Trim().ToLowerInvariant());
            if (i >= 0) mask |= 1u << i;
        }
        return mask;
    }

    /// <summary>One league encounter can expose several valid anchor rows; keep a single visible representative.</summary>
    public static bool IsSingleEventMarker(MapIconKind kind) => kind switch
    {
        MapIconKind.Abyss or MapIconKind.Breach or MapIconKind.Blight or MapIconKind.Delirium
            or MapIconKind.Expedition or MapIconKind.Legion or MapIconKind.Harvest or MapIconKind.Ultimatum
            or MapIconKind.Heist or MapIconKind.Syndicate or MapIconKind.Incursion or MapIconKind.Trial => true,
        _ => false,
    };

    /// <summary>Returns false for later icons of the same single-event kind during one refresh pass.</summary>
    public static bool TryTakeEventSlot(ref uint seenKinds, MapIconKind kind)
    {
        if (!IsSingleEventMarker(kind)) return true;
        uint bit = 1u << (int)kind;
        if ((seenKinds & bit) != 0) return false;
        seenKinds |= bit;
        return true;
    }

    /// <summary>
    /// Hidden icons are shown before discovery, but once the game has revealed an icon it must not come back
    /// when it turns hidden again after completion/opening. The area reset clears the remembered ids.
    /// </summary>
    public static bool ShouldDraw(MinimapIconInfo icon, bool includeHidden, HashSet<uint> revealed)
    {
        if (string.IsNullOrEmpty(icon.IconId)) return false;
        if (!icon.IsHidden)
        {
            if (icon.EntityId != 0) revealed.Add(icon.EntityId);
            return true;
        }
        return includeHidden && !revealed.Contains(icon.EntityId);
    }

    /// <summary>
    /// Some completed events keep the game's minimap icon visible (IsHidden stays false). A claimed map shrine
    /// keeps life 1 but is no longer targetable; an idle shrine is targetable. Delve veins and Settlers map ores
    /// use the same interaction-target rule; a defeated Syndicate member is no longer alive. A Smuggler's Cache
    /// or strongbox is opened through the entity's Opened flag, also while the game still lists a hidden icon.
    /// A completed Essence monolith is a dead, non-monster MinimapIcon marker; that death state is its completion
    /// signal even when a new client has no reveal memory for the icon it hid.
    /// </summary>
    public static bool IsCompletedEntityIcon(MapIconKind kind, bool hasEntity, bool isAlive, bool isTargetable,
        bool isOpened = false)
    {
        if (!hasEntity) return false;
        return kind switch
        {
            MapIconKind.Shrine or MapIconKind.Delve or MapIconKind.MapOre => !isTargetable,
            MapIconKind.Syndicate or MapIconKind.Essence => !isAlive,
            MapIconKind.Smuggler or MapIconKind.Strongbox => isOpened,
            _ => false,
        };
    }

    /// <summary>
    /// WorldService.GetEntity returns the raw bridge snapshot. The Transitionable fields live in GetEntityExtra and
    /// are only merged into snapshots by those WorldService paths that explicitly enrich them. Completion code uses
    /// GetEntity, so it must apply the same authoritative extra metadata before asking whether a pump is finished.
    /// Missing extra data must never fabricate a completed state.
    /// </summary>
    public static WorldEntitySnapshot WithCompletionMetadata(WorldEntitySnapshot snapshot, WorldEntityExtraInfo? extra) =>
        extra is null
            ? snapshot
            : snapshot with
            {
                HasTransitionable = extra.HasTransitionable,
                TransitionableState = extra.TransitionableState,
            };

    /// <summary>The Blight pump reaches Transitionable 4 on victory or defeat and hides its icon then.</summary>
    public static bool IsCompletedBlightTransition(bool hasTransitionable, int transitionableState) =>
        hasTransitionable && transitionableState >= 4;

    /// <summary>
    /// The single completion decision shared by the map-icon layer and the target (path) layer. A revealed icon that
    /// the game hides again is finished for every kind. The per-kind entity rules only add fallbacks for icons the
    /// game leaves visible (Shrine / Delve / MapOre / Syndicate), for a dead Essence marker, and for terminal world
    /// state such as the Blight pump Transitionable=4 or an opened cache. Harvest anchors are complete exactly when
    /// no active extractor / SoulTree signal remains: they must then be omitted from BOTH layers (and never renamed
    /// to 区域出口). Return portals are classified as Exit before reaching this decision.
    /// </summary>
    public static bool IsFinished(in MinimapIconInfo icon, MapIconKind kind, WorldEntitySnapshot? entity,
        bool revealed, bool harvestActive = true)
    {
        if (icon.IsHidden && revealed) return true;
        if (kind == MapIconKind.Harvest && !harvestActive) return true;
        if (entity is not { } e) return false;
        // The enriched pump state becomes 4 on victory or defeat. Raw snapshots leave these properties at defaults;
        // MapHack must pass WithCompletionMetadata(entity, GetEntityExtra(...)) here.
        if (kind == MapIconKind.Blight && IsCompletedBlightTransition(e.HasTransitionable, e.TransitionableState)) return true;
        bool opened = (e.Kind & WorldEntityKind.Opened) != 0;
        if (IsCompletedEntityIcon(kind, true, e.IsAlive, e.IsTargetable, opened)) return true;
        return e.IsMonster && (!e.IsAlive || e.Hp <= 0);
    }

    private static bool IsBlightEventAnchor(string iconId) =>
        iconId.Equals("BlightCore", StringComparison.OrdinalIgnoreCase)
        || iconId.Equals("BlightBoss", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// BlightPath/BlightPathInactive dot every lane cell, and BlightSpawner/BlightPortal*/Reward*Blight are
    /// transient lane or reward pieces. They share the "Blight" substring but are not one objective per event.
    /// Only BlightCore is the map-event anchor; BlightBoss is owned by the Boss target rule instead.
    /// </summary>
    public static bool IsBlightSubIcon(string iconId) =>
        !string.IsNullOrEmpty(iconId)
        && iconId.Contains("Blight", StringComparison.OrdinalIgnoreCase)
        && !IsBlightEventAnchor(iconId);

    /// <summary>
    /// The real MinimapIcons row is HeistSumgglersCache (GGG's "Sumggler" typo, with a Heist prefix). It is the
    /// Smuggler's Cache map objective, not a Heist contract/lock icon, so it must be matched before the broad Heist
    /// rule; otherwise the opened cache is judged with the Heist completion rule and its label never clears.
    /// </summary>
    public static bool IsSmugglersCacheIcon(string iconId) =>
        iconId.Equals("HeistSumgglersCache", StringComparison.OrdinalIgnoreCase)
        || iconId.Equals("HeistSmugglersCache", StringComparison.OrdinalIgnoreCase)
        || iconId.Equals("SumgglersCache", StringComparison.OrdinalIgnoreCase)
        || iconId.Equals("SmugglersCache", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] NativePopupTitleMarkers = ["升华试炼"];
    // Native Betrayal board card widgets. Verified live 2026-12-26: 16 visible BetrayalTraitorInfo controls
    // (350–442 UI units square) exist while the page is open; a normal-state full tree contains none.
    // BetrayalTraitorsWindow has no GamePanel flag (ActivePanels was only Hud,Minimap), and its root container
    // is 4814x3104 at depth3, so both IsPanelOpen and the generic big-window bounds miss it.
    private static readonly string[] NativePopupControlIdMarkers = ["BetrayalTraitorInfo"];

    /// <summary>
    /// Pure marker predicate for the bounded native-UI probe: the Betrayal investigation board's traitor card id or
    /// the existing Labyrinth trial title. Exact id match (not the legend button or loose contains); the probe itself
    /// additionally requires the control to be visible and reachable in the UI tree.
    /// </summary>
    public static bool IsKnownNativeBlockingMarker(string? id, string? text)
    {
        if (!string.IsNullOrEmpty(id))
            for (int i = 0; i < NativePopupControlIdMarkers.Length; i++)
                if (string.Equals(id, NativePopupControlIdMarkers[i], StringComparison.Ordinal)) return true;
        if (!string.IsNullOrEmpty(text))
            for (int i = 0; i < NativePopupTitleMarkers.Length; i++)
                if (text.Contains(NativePopupTitleMarkers[i], StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>
    /// LocalExile creates the Harvest portal as a plain AreaTransition (generic Entrance icon). Only a generic exit
    /// with this native display name is the Sacred Grove portal; ordinary entrances keep Exit/区域入口.
    /// </summary>
    public static bool IsHarvestGroveDisplayName(string? name) =>
        !string.IsNullOrEmpty(name)
        && (name.Contains("古灵庄园", StringComparison.Ordinal)
            || name.Contains("Sacred Grove", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// HarvestPortal is shared by the map-side grove entrance and the grove-side return portal. Only the former
    /// has the grove display name; the return side is an ordinary exit and must not claim the Harvest event slot.
    /// </summary>
    public static bool IsReturnHarvestPortal(string iconId, string? nativeDisplayName) =>
        iconId.Equals("HarvestPortal", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(nativeDisplayName)
        && !IsHarvestGroveDisplayName(nativeDisplayName);

    /// <summary>
    /// Visible Harvest extractors are the native in-progress signal for a grove; they call HideMinimapIcon when
    /// their crop is done or withered. The SoulTree/Oshabi boss anchors cover the Grove boss area. The portal,
    /// horticrafting station, tanks and poles stay visible after completion and must not keep the event label alive.
    /// </summary>
    public static bool IsHarvestActivityIcon(string? iconId, bool isHidden)
    {
        if (isHidden || string.IsNullOrEmpty(iconId)) return false;
        return iconId.StartsWith("HarvestCollector", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("HarvestPlantBoosterBlue", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("HarvestOshabiBoss", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One Harvest-anchor decision for both the glyph/label layer and the target/path layer. Returns the effective
    /// kind, or null when the anchor must be omitted. A return portal stays an ordinary Exit. A forward portal
    /// (HarvestPortal, PlantBooster or a generic Exit carrying the grove name) is Harvest only while activity is
    /// visible and is omitted when finished — never demoted/relabelled to Exit or 区域出口.
    /// </summary>
    public static MapIconKind? ResolveHarvestAnchor(string iconId, MapIconKind kind, string? nativeDisplayName,
        bool harvestActivity)
    {
        if (kind == MapIconKind.Harvest)
        {
            if (IsReturnHarvestPortal(iconId, nativeDisplayName)) return MapIconKind.Exit;
            return harvestActivity ? MapIconKind.Harvest : null;
        }
        if (kind == MapIconKind.Exit && IsHarvestGroveDisplayName(nativeDisplayName))
            return harvestActivity ? MapIconKind.Harvest : null;
        return kind;
    }

    /// <summary>
    /// LabyrinthTrialPortal.ot (the map-side Ascendancy Trial gate) uses MinimapIcons row 28, EntrancePortal.
    /// Only that named gate gets the trial label; ordinary EntrancePortal/area exits stay Exit/区域出口.
    /// </summary>
    public static bool IsAscendancyTrialPortal(string iconId, string? nativeDisplayName) =>
        iconId.Equals("EntrancePortal", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(nativeDisplayName)
        && (nativeDisplayName.Contains("升华试炼", StringComparison.Ordinal)
            || nativeDisplayName.Contains("Trial of Ascendancy", StringComparison.OrdinalIgnoreCase));

    /// <summary>Applies the display-name context to the reviewed icon label without widening its icon kind.</summary>
    public static string LabelForIcon(string iconId, MapIconKind kind, string label, string? nativeDisplayName) =>
        kind == MapIconKind.Exit && IsAscendancyTrialPortal(iconId, nativeDisplayName) ? "升华试炼" : label;

    public static bool TryClassify(string iconId, out MapIconKind kind, out string label)
    {
        // "Some monster is here" markers are shared by many mechanics (BlightMonster is also baked into every
        // Breach Hive Hiveborn) and are not league objectives. Drawing them as Blight used to cover a Hive with
        // "菌潮" labels; targets already skip any icon id containing "Monster" for the same reason.
        if (iconId.Contains("Monster", StringComparison.OrdinalIgnoreCase))
        {
            kind = default;
            label = string.Empty;
            return false;
        }
        // Reward chests and retired pieces belong to an event but never identify a live objective.
        if (iconId.StartsWith("Reward", StringComparison.OrdinalIgnoreCase)
            || iconId.EndsWith("Inactive", StringComparison.OrdinalIgnoreCase)
            || iconId.Equals("RitualRuneFinished", StringComparison.OrdinalIgnoreCase))
        {
            kind = default;
            label = string.Empty;
            return false;
        }
        // The map-icon layer must not repeat the label for every Blight lane/reward marker. BlightBoss remains
        // a Boss target (handled by TryClassifyMinimapIcon) rather than a second "菌潮" map icon.
        if (IsBlightSubIcon(iconId) || iconId.Equals("BlightBoss", StringComparison.OrdinalIgnoreCase))
        {
            kind = default;
            label = string.Empty;
            return false;
        }
        if (IsSmugglersCacheIcon(iconId))
        {
            kind = MapIconKind.Smuggler;
            label = "走私者秘藏";
            return true;
        }
        foreach (var (id, exactKind, exactLabel) in ExactRules)
        {
            if (iconId.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                kind = exactKind;
                label = exactLabel;
                return true;
            }
        }
        // Anything left in these league families after the exact anchors above is a sub/retired state. This
        // guard matters for rows such as LabyrinthLever, which would otherwise fall through to the generic Lever rule.
        if (iconId.StartsWith("Abyss", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Affliction", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Delirium", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Ritual", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Expedition", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Legion", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Harvest", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Ultimatum", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Incursion", StringComparison.OrdinalIgnoreCase)
            || iconId.StartsWith("Labyrinth", StringComparison.OrdinalIgnoreCase))
        {
            kind = default;
            label = string.Empty;
            return false;
        }
        foreach (var (key, k, l) in Rules)
        {
            if (iconId.Contains(key, StringComparison.OrdinalIgnoreCase))
            {
                kind = k;
                label = l;
                return true;
            }
        }
        kind = default;
        label = string.Empty;
        return false;
    }

    /// <summary>Adds the icon unless one of the same kind sits within 3 cells (the game's icon and the chest itself).</summary>
    public static void AddDeduped(List<MapIcon> list, in MapIcon icon)
    {
        foreach (MapIcon o in list)
        {
            if (icon.EntityId != 0 && o.EntityId == icon.EntityId) return;
            if (o.Kind == icon.Kind && MathF.Abs(o.Gx - icon.Gx) <= 3f && MathF.Abs(o.Gy - icon.Gy) <= 3f) return;
        }
        list.Add(icon);
    }

    public static void Draw(IOverlayDraw ui, in MapHackDraw.FrameProjector proj, ReadOnlySpan<MapIcon> icons, float scale,
        bool labels, ReadOnlySpan<MapTarget> targets)
    {
        float w = proj.ScreenW, h = proj.ScreenH;
        bool large = proj.LargeMapMode;
        int drawn = 0;
        for (int i = 0; i < icons.Length && drawn < MaxIconsPerFrame; i++)
        {
            ref readonly MapIcon icon = ref icons[i];
            if (!proj.TryProject(icon.Gx, icon.Gy, icon.Wx, icon.Wy, icon.Wz, out float sx, out float sy)) continue;
            if (sx < -16f || sx > w + 16f || sy < -16f || sy > h + 16f) continue;
            // RefreshTargets and RefreshIcons read the same native minimap icon. When that marker is also a drawn
            // target, let the target layer own the icon and tag instead of drawing two overlapping sets.
            if (TryFindOverlappingDrawnTarget(in proj, targets, sx, sy)) continue;
            drawn++;

            var (glyph, baseCol) = Style[(int)icon.Kind];
            uint col = MapHackDraw.Fade(baseCol, _opacity);
            float r = (glyph.Length > 1 ? 9f : 7.5f) * scale;
            ui.DrawCircle(sx, sy, r + 1.6f, ColOutline, filled: true, segments: 14);
            ui.DrawCircle(sx, sy, r, col, filled: true, segments: 14);
            ui.DrawText(sx - glyph.Length * 3.2f * scale, sy - 6.5f * scale, ColText, glyph, 0.9f * scale);

            // Names only on the large map: in the world view the glyphs alone keep the screen readable.
            if (labels && large && icon.Label.Length > 0)
            {
                float lx = sx + r + 4f, ly = sy - 10f;
                OverlayVec2 measured = ui.CalcTextSize(icon.Label);
                float lw = measured.X + 8f;
                float lh = measured.Y + 6f;
                ui.DrawRect(lx, ly, lx + lw, ly + lh, ColBadgeBg, filled: true, rounding: 3f);
                ui.DrawText(lx + 4f, ly + 3f, col, icon.Label);
            }
        }
    }

    private static bool TryFindOverlappingDrawnTarget(
        in MapHackDraw.FrameProjector proj,
        ReadOnlySpan<MapTarget> targets,
        float iconX,
        float iconY)
    {
        for (int i = 0; i < targets.Length; i++)
        {
            MapTarget target = targets[i];
            if (!proj.TryProjectDirection(target.Gx, target.Gy, target.Wx, target.Wy, target.Wz,
                out float sx, out float sy, out bool onScreen) || !onScreen) continue;
            float dx = sx - iconX;
            float dy = sy - iconY;
            if (dx * dx + dy * dy <= 1f) return true;
        }
        return false;
    }
}
