using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>A plugin's settings: a class with <see cref="Node"/> properties (or further ISettings, as a group). The menu
/// and the settings file come from the properties.</summary>
public interface ISettings
{
    ToggleNode Enable { get; set; }
}

/// <summary>Label, tooltip and group of a setting. Settings whose parentIndex is another one's index are drawn under it.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class MenuAttribute(string menuName, string tooltip = "", int index = -1, int parentIndex = -1) : Attribute
{
    public MenuAttribute(string menuName, int index, int parentIndex = -1) : this(menuName, "", index, parentIndex) { }

    public string MenuName { get; } = menuName;
    public string Tooltip { get; } = tooltip;
    public int Index { get; } = index;
    public int ParentIndex { get; } = parentIndex;
}

/// <summary>Saved, but not shown in the menu.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class IgnoreMenuAttribute : Attribute;

/// <summary>One line of the settings menu with the lines under it.</summary>
internal sealed record SettingsHolder(string Id, string Name, string Tooltip, Node? Node)
{
    public List<SettingsHolder> Children { get; } = [];

    public void Draw(IOverlayDraw ui)
    {
        ui.PushId(Id);
        if (Children.Count == 0)
        {
            Node?.Draw(ui, Name);
            Help(ui);
        }
        else
        {
            // The group's name stands over its frame; a node of its own (a group's switch) below it.
            ui.Spacing();
            ui.Indent(10f);
            ui.Text(Name);
            Help(ui);
            ui.Unindent(10f);
            ui.BeginChild("group", 0f, 0f, OverlayChildFlags.Borders | OverlayChildFlags.AutoResizeY);
            foreach (SettingsHolder child in Children) child.Draw(ui);
            ui.EndChild();
            Node?.Draw(ui, Name);
        }
        ui.PopId();
    }

    void Help(IOverlayDraw ui)
    {
        if (Tooltip.Length == 0) return;
        ui.SameLine();
        ui.TextDisabled("(?)");
        ui.BeginItemTooltip();
        ui.Text(Tooltip);
        ui.EndTooltip();
    }
}

/// <summary>Turns a settings class into the lines of the menu.</summary>
internal static partial class SettingsParser
{
    [GeneratedRegex(@"\B[A-Z]")]
    private static partial Regex InnerCapital();

    /// <summary>"KillsTextSize" to "Kills Text Size".</summary>
    public static string Words(string name) => InnerCapital().Replace(name, " $0");

    /// <param name="group">Settings inside a plugin's settings: their Enable is a line of its own, not the plugin's checkbox.</param>
    public static List<SettingsHolder> Parse(ISettings settings, bool group = false)
    {
        var roots = new List<SettingsHolder>();
        var placed = new List<(SettingsHolder Holder, int Parent)>();
        var byIndex = new Dictionary<int, SettingsHolder>();
        foreach (var (property, value) in Properties(settings))
        {
            var menu = property.GetCustomAttribute<MenuAttribute>();
            if (property.IsDefined(typeof(IgnoreMenuAttribute)) || (property.Name == nameof(ISettings.Enable) && menu is null && !group)) continue;
            var holder = new SettingsHolder(property.Name, menu?.MenuName ?? Words(property.Name),
                menu?.Tooltip ?? string.Empty, value as Node);
            if (value is ISettings inner) holder.Children.AddRange(Parse(inner, group: true));
            if (menu is { Index: not -1 }) byIndex[menu.Index] = holder;
            placed.Add((holder, menu?.ParentIndex ?? -1));
        }
        foreach (var (holder, parent) in placed)
        {
            (byIndex.TryGetValue(parent, out SettingsHolder? p) && p != holder ? p.Children : roots).Add(holder);
        }
        return roots;
    }

    public static IEnumerable<(PropertyInfo Property, object Value)> Properties(ISettings settings) =>
        settings.GetType().GetProperties()
            .Where(p => p.GetIndexParameters().Length == 0 && (p.PropertyType.IsAssignableTo(typeof(Node)) || p.PropertyType.IsAssignableTo(typeof(ISettings))))
            .Select(p => (p, p.GetValue(settings)!))
            .Where(p => p.Item2 is not null);

    /// <summary>Every node, those of inner settings too.</summary>
    public static IEnumerable<Node> Nodes(ISettings settings) =>
        Properties(settings).SelectMany(p => p.Value is ISettings inner ? Nodes(inner) : [(Node)p.Value]);
}

/// <summary>Reads and writes settings: <c>config/&lt;profile&gt;/&lt;plugin&gt;.json</c>, and <c>config/core.json</c> for the framework.</summary>
public sealed class SettingsContainer
{
    const string Core = "core";
    internal const string ThemesFolder = "themes";
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    internal SettingsContainer(string directory)
    {
        ConfigDirectory = directory;
        IsNew = !Directory.Exists(directory);
    }

    public string ConfigDirectory { get; }
    public string Profile { get; internal set; } = "global";

    /// <summary>No config folder yet: the first start of the framework.</summary>
    internal bool IsNew { get; }

    /// <summary>The profile folders; "global" always.</summary>
    internal IEnumerable<string> Profiles() => (Directory.Exists(ConfigDirectory)
        ? Directory.EnumerateDirectories(ConfigDirectory).Select(d => Path.GetFileName(d)).Where(d => d != ThemesFolder) : []).Append("global")
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    internal void Save(CoreSettings settings) => Write(Path.Combine(ConfigDirectory, Core + ".json"), ToJson(settings));

    internal void Load(CoreSettings settings) => Read(Path.Combine(ConfigDirectory, Core + ".json"), settings);

    internal void Save(string plugin, ISettings settings) => Write(PluginFile(plugin), ToJson(settings));

    internal void Load(string plugin, ISettings settings) => Read(PluginFile(plugin), settings);

    string PluginFile(string plugin) => Path.Combine(ConfigDirectory, Profile, plugin + ".json");

    static void Write(string path, JsonObject json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", json.ToJsonString(Indented));
        File.Move(path + ".tmp", path, true);
    }

    static void Read(string path, ISettings settings)
    {
        if (!File.Exists(path)) return;
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(path), Lenient);
            FromJson(settings, json.RootElement);
        }
        catch (JsonException e)
        {
            // The next save would overwrite it: keep the player's file.
            File.Copy(path, path + ".broken", true);
            DebugWindow.LogError($"{Path.GetFileName(path)} is not valid JSON, kept as .broken, defaults used: {e.Message}", 10f);
        }
    }

    internal static JsonObject ToJson(ISettings settings)
    {
        var json = new JsonObject();
        foreach (var (property, value) in SettingsParser.Properties(settings))
        {
            JsonNode? saved = value is ISettings inner ? ToJson(inner) : ((Node)value).Save();
            if (saved is not null) json[property.Name] = saved;
        }
        return json;
    }

    internal static void FromJson(ISettings settings, JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return;
        foreach (var (property, value) in SettingsParser.Properties(settings))
        {
            if (!json.TryGetProperty(property.Name, out JsonElement saved)) continue;
            if (value is ISettings inner) FromJson(inner, saved);
            else ((Node)value).Load(saved);
        }
    }

    /// <summary>Settings of 0.2.0 (LECE's one flat list, "mobPacks"): the same names as the properties here, and the
    /// plugin's own name ("mapHack") for its Enable.</summary>
    internal static void Import(string plugin, ISettings settings, IReadOnlyDictionary<string, object?> old)
    {
        foreach (var (property, value) in SettingsParser.Properties(settings))
        {
            string key = property.Name == nameof(ISettings.Enable) ? plugin : property.Name;
            object? saved = old.FirstOrDefault(o => o.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
            if (saved is not null && value is Node node) node.Load(saved is JsonElement e ? e : JsonSerializer.SerializeToElement(saved));
        }
    }
}
