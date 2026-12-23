using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>One setting of a plugin: draws itself in the menu and reads and writes itself as JSON.</summary>
public abstract class Node
{
    public event Action? OnValueChanged;

    protected void RaiseChanged() => OnValueChanged?.Invoke();

    protected internal abstract void Draw(IOverlayDraw ui, string label);

    /// <summary>Null: nothing to save (buttons, headings).</summary>
    protected internal virtual JsonNode? Save() => null;

    /// <summary>JSON of the wrong type leaves the value as it is.</summary>
    protected internal virtual void Load(JsonElement json) { }
}

/// <summary>A node holding one value; usable in place of the value itself.</summary>
public abstract class ValueNode<T>(T value) : Node
{
    T _value = value;

    public T Value
    {
        get => _value;
        set
        {
            value = Coerce(value);
            if (EqualityComparer<T>.Default.Equals(_value, value)) return;
            _value = value;
            RaiseChanged();
        }
    }

    protected virtual T Coerce(T value) => value;

    public static implicit operator T(ValueNode<T> node) => node._value;
}

/// <summary>On or off: a checkbox.</summary>
public sealed class ToggleNode(bool value = false) : ValueNode<bool>(value)
{
    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        bool v = Value;
        if (ui.Checkbox(label, ref v)) Value = v;
    }

    protected internal override JsonNode Save() => JsonValue.Create(Value);

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind is JsonValueKind.True or JsonValueKind.False) Value = json.GetBoolean();
    }
}

/// <summary>A number between two bounds: a slider.</summary>
public sealed class RangeNode<T>(T value, T min, T max) : ValueNode<T>(value) where T : struct, INumber<T>
{
    public T Min { get; } = min;
    public T Max { get; } = max;

    protected override T Coerce(T value) => T.Clamp(value, Min, Max);

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        ui.SetNextItemWidth(200f);
        if (typeof(T) == typeof(int))
        {
            int i = int.CreateChecked(Value);
            if (ui.SliderInt(label, ref i, int.CreateChecked(Min), int.CreateChecked(Max))) Value = T.CreateChecked(i);
            return;
        }
        float f = float.CreateChecked(Value);
        if (ui.SliderFloat(label, ref f, float.CreateChecked(Min), float.CreateChecked(Max))) Value = T.CreateSaturating(f);
    }

    protected internal override JsonNode Save() => JsonValue.Create(double.CreateChecked(Value));

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Number || !json.TryGetDouble(out double d)) return;
        Value = T.CreateSaturating(typeof(T) == typeof(int) ? Math.Round(d) : d);
    }
}

/// <summary>A line of text.</summary>
public sealed class TextNode(string value = "", string hint = "") : ValueNode<string>(value)
{
    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        string v = Value;
        ui.SetNextItemWidth(200f);
        if (ui.InputText(label, ref v, hint, 256).Changed) Value = v;
    }

    protected internal override JsonNode? Save() => JsonValue.Create(Value);

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.String) Value = json.GetString()!;
    }
}

/// <summary>One of several names: a dropdown.</summary>
public sealed class ListNode(string value, params IEnumerable<string> values) : ValueNode<string>(value)
{
    public List<string> Values { get; } = [.. values];

    /// <summary>Chinese names shown in the dropdown; Values stay the stable identifiers that are saved.</summary>
    public IReadOnlyList<string>? DisplayNames { get; set; }

    public int Index => Values.IndexOf(Value);

    // Any spelling of a known name; an unknown one changes nothing.
    protected override string Coerce(string value) =>
        Values.Find(v => v.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? Value;

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        int i = Math.Max(0, Index);
        ui.SetNextItemWidth(200f);
        IReadOnlyList<string> shown = DisplayNames is { } names && names.Count == Values.Count ? names : Values;
        if (ui.Combo(label, ref i, shown) && i >= 0 && i < Values.Count) Value = Values[i];
    }

    protected internal override JsonNode? Save() => JsonValue.Create(Value);

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.String) Value = json.GetString()!;
    }
}

/// <summary>Any number of up to 32 names (all on at first): checkboxes under a header. <c>Value</c> is a bit per name.</summary>
public sealed class ChoicesNode(params string[] values) : ValueNode<uint>((uint)((1UL << values.Length) - 1))
{
    /// <summary>Chinese names shown next to each checkbox; Values stay the stable identifiers that are saved.</summary>
    public string[]? DisplayNames { get; set; }

    public bool this[int index] => (Value & (1u << index)) != 0;

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        // Content always goes out: LECE skips it natively while the header is closed.
        ui.BeginCollapsingHeader(label);
        string[] shown = DisplayNames is { } names && names.Length == values.Length ? names : values;
        for (int i = 0; i < values.Length; i++)
        {
            bool on = this[i];
            if (i % 3 != 0) ui.SameLine(150f * (i % 3));
            if (ui.Checkbox(shown[i], ref on)) Value = on ? Value | (1u << i) : Value & ~(1u << i);
        }
        ui.EndCollapsingHeader();
    }

    protected internal override JsonNode Save() => new JsonArray([.. values.Where((_, i) => this[i]).Select(v => (JsonNode?)v)]);

    protected internal override void Load(JsonElement json)
    {
        string[]? names = json.ValueKind switch
        {
            JsonValueKind.Array => [.. json.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)],
            JsonValueKind.String => json.GetString()!.Split(',', StringSplitOptions.TrimEntries),
            _ => null,
        };
        if (names is null) return;
        uint mask = 0;
        for (int i = 0; i < values.Length; i++)
        {
            if (names.Contains(values[i], StringComparer.OrdinalIgnoreCase)) mask |= 1u << i;
        }
        Value = mask;
    }
}

/// <summary>A color (ABGR, as LECE's drawing takes it): a color picker.</summary>
public sealed class ColorNode(byte r, byte g, byte b, byte a = 255) : ValueNode<uint>(OverlayColors.Rgba(r, g, b, a))
{
    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        float r = Channel(0), g = Channel(8), b = Channel(16), a = Channel(24);
        if (ui.ColorEdit4(label, ref r, ref g, ref b, ref a, OverlayColorEditFlags.NoInputs | OverlayColorEditFlags.AlphaBar | OverlayColorEditFlags.AlphaPreviewHalf))
        {
            Value = Pack([r, g, b, a]);
        }

        float Channel(int shift) => ((Value >> shift) & 0xFF) / 255f;
    }

    internal static uint Pack(ReadOnlySpan<float> rgba)
    {
        return OverlayColors.Rgba(Byte(rgba[0]), Byte(rgba[1]), Byte(rgba[2]), Byte(rgba[3]));

        static byte Byte(float f) => (byte)MathF.Round(Math.Clamp(f, 0f, 1f) * 255f);
    }

    protected internal override JsonNode Save() => JsonValue.Create(Value);

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.Number && json.TryGetUInt32(out uint v)) Value = v;
    }
}

/// <summary>A key, set by pressing it. Read it with <see cref="PressedOnce"/> in Tick or Render, or with
/// <see cref="OnPressed"/>, which also comes while the plugin is off (for a key that turns it on).</summary>
public sealed class HotkeyNode(string key) : ValueNode<ushort>(Keys.Parse(key))
{
    bool _pressed;

    /// <summary>The node waiting for its new key, if any.</summary>
    internal static HotkeyNode? Capturing { get; set; }

    public event Action? OnPressed;

    public string Name => Keys.Name(Value);

    public bool PressedOnce()
    {
        bool pressed = _pressed;
        _pressed = false;
        return pressed;
    }

    internal void Press()
    {
        _pressed = true;
        OnPressed?.Invoke();
    }

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        bool capturing = Capturing == this;
        if (ui.Button((capturing ? "请按下按键（Esc 取消）" : $"{label}：{Name}") + "###key")) Capturing = capturing ? null : this;
    }

    protected internal override JsonNode? Save() => JsonValue.Create(Name);

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.String) return;
        string name = json.GetString()!;
        ushort vk = Keys.Parse(name);
        if (vk != 0 || name == Keys.Name(0)) Value = vk;
    }
}

/// <summary>A button.</summary>
public sealed class ButtonNode : Node
{
    public event Action? OnPressed;

    protected internal override void Draw(IOverlayDraw ui, string label)
    {
        if (ui.Button(label)) OnPressed?.Invoke();
    }
}

/// <summary>Texts by name, without a line in the menu: for lists that come from the player's files.</summary>
public sealed class TextsNode : Node
{
    readonly SortedDictionary<string, string> _texts = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Names => _texts.Keys;

    public string? this[string name]
    {
        get => _texts.GetValueOrDefault(name);
        set
        {
            if (this[name] == value) return;
            if (value is null) _texts.Remove(name);
            else _texts[name] = value;
            RaiseChanged();
        }
    }

    protected internal override void Draw(IOverlayDraw ui, string label) { }

    protected internal override JsonNode Save() => new JsonObject(_texts.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)JsonValue.Create(t.Value))));

    protected internal override void Load(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return;
        foreach (JsonProperty saved in json.EnumerateObject())
        {
            if (saved.Value.ValueKind == JsonValueKind.String) this[saved.Name] = saved.Value.GetString();
        }
    }
}

/// <summary>Nothing by itself: the heading of a group of settings (<see cref="MenuAttribute"/> index and parentIndex).</summary>
public sealed class EmptyNode : Node
{
    protected internal override void Draw(IOverlayDraw ui, string label) { }
}
