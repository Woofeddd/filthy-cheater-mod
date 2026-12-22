using System.Text.Json;
using System.Text.Json.Nodes;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Many named colors under one header; saved by name.</summary>
public sealed class ColorsNode(params IEnumerable<(string Name, uint Abgr)> colors) : Node
{
    readonly Dictionary<string, ColorNode> _colors = colors.DistinctBy(c => c.Name).ToDictionary(c => c.Name,
        c => new ColorNode((byte)c.Abgr, (byte)(c.Abgr >> 8), (byte)(c.Abgr >> 16), (byte)(c.Abgr >> 24)));

    public uint this[string name] => _colors[name];

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        ui.BeginCollapsingHeader(label);
        foreach (var (name, color) in _colors) color.Draw(ui, SettingsParser.Words(name));
        ui.EndCollapsingHeader();
    }

    protected internal override JsonNode Save() => new JsonObject(_colors.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)c.Value.Save())));

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return;
        foreach (JsonProperty saved in json.EnumerateObject())
        {
            if (_colors.TryGetValue(saved.Name, out ColorNode? color)) color.Load(saved.Value);
        }
    }
}
