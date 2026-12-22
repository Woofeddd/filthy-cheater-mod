using System.Text.Json;
using System.Text.Json.Nodes;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>The look of the mod's windows: files <c>config/themes/*.hudtheme</c>, and the menu page that changes them.</summary>
internal sealed class ThemeEditor
{
    const string Default = "Default", Extension = ".hudtheme";
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    sealed record Var(string Name, OverlayStyleVar Id, float Min, float Max, float X, float? Y = null);

    static readonly Var[] Vars =
    [
        new("Alpha", OverlayStyleVar.Alpha, 0f, 100f, 100f), // percent
        new("WindowPadding", OverlayStyleVar.WindowPadding, 0f, 20f, 8f, 8f),
        new("FramePadding", OverlayStyleVar.FramePadding, 0f, 20f, 4f, 3f),
        new("ItemInnerSpacing", OverlayStyleVar.ItemInnerSpacing, 0f, 20f, 4f, 4f),
        new("ItemSpacing", OverlayStyleVar.ItemSpacing, 0f, 20f, 8f, 4f),
        new("GrabMinSize", OverlayStyleVar.GrabMinSize, 0f, 20f, 10f),
        new("GrabRounding", OverlayStyleVar.GrabRounding, 0f, 12f, 0f),
        new("IndentSpacing", OverlayStyleVar.IndentSpacing, 0f, 30f, 21f),
        new("ScrollbarRounding", OverlayStyleVar.ScrollbarRounding, 0f, 19f, 9f),
        new("ScrollbarSize", OverlayStyleVar.ScrollbarSize, 0f, 20f, 16f),
        new("WindowTitleAlign", OverlayStyleVar.WindowTitleAlign, 0f, 1f, 0.5f, 0.5f),
        new("WindowRounding", OverlayStyleVar.WindowRounding, 0f, 14f, 7f),
        new("ChildWindowRounding", OverlayStyleVar.ChildRounding, 0f, 16f, 0f),
        new("FrameRounding", OverlayStyleVar.FrameRounding, 0f, 12f, 0f),
    ];

    static readonly (OverlayStyleColor Id, float[] Rgba)[] Colors =
    [
        (OverlayStyleColor.Text, [.90f, .90f, .90f, 1f]), (OverlayStyleColor.TextDisabled, [.60f, .60f, .60f, 1f]),
        (OverlayStyleColor.WindowBg, [.16f, .16f, .16f, 1f]), (OverlayStyleColor.ChildBg, [.12f, .12f, .12f, 1f]),
        (OverlayStyleColor.PopupBg, [.11f, .11f, .14f, .92f]), (OverlayStyleColor.Border, [.44f, .44f, .44f, 1f]),
        (OverlayStyleColor.BorderShadow, [0f, 0f, 0f, 0f]), (OverlayStyleColor.FrameBg, [.20f, .20f, .20f, 1f]),
        (OverlayStyleColor.FrameBgHovered, [.98f, .61f, .26f, 1f]), (OverlayStyleColor.FrameBgActive, [.74f, .36f, .02f, 1f]),
        (OverlayStyleColor.TitleBg, [.40f, .19f, 0f, 1f]), (OverlayStyleColor.TitleBgActive, [.74f, .36f, 0f, 1f]),
        (OverlayStyleColor.TitleBgCollapsed, [.75f, .37f, 0f, 1f]), (OverlayStyleColor.MenuBarBg, [.29f, .29f, .30f, 1f]),
        (OverlayStyleColor.ScrollbarBg, [.28f, .28f, .28f, 1f]), (OverlayStyleColor.ScrollbarGrab, [.71f, .37f, 0f, 1f]),
        (OverlayStyleColor.ScrollbarGrabHovered, [.86f, .41f, .06f, 1f]), (OverlayStyleColor.ScrollbarGrabActive, [.64f, .29f, 0f, 1f]),
        (OverlayStyleColor.CheckMark, [.96f, .45f, .01f, 1f]), (OverlayStyleColor.SliderGrab, [.86f, .48f, 0f, 1f]),
        (OverlayStyleColor.SliderGrabActive, [.52f, .31f, 0f, 1f]), (OverlayStyleColor.Button, [.73f, .37f, 0f, 1f]),
        (OverlayStyleColor.ButtonHovered, [.97f, .57f, 0f, 1f]), (OverlayStyleColor.ButtonActive, [.62f, .29f, .01f, 1f]),
        (OverlayStyleColor.Header, [.59f, .28f, 0f, 1f]), (OverlayStyleColor.HeaderHovered, [.74f, .35f, .02f, 1f]),
        (OverlayStyleColor.HeaderActive, [.88f, .45f, 0f, 1f]), (OverlayStyleColor.Separator, [.50f, .50f, .50f, 1f]),
        (OverlayStyleColor.SeparatorHovered, [.60f, .60f, .70f, 1f]), (OverlayStyleColor.SeparatorActive, [.70f, .70f, .90f, 1f]),
        (OverlayStyleColor.ResizeGrip, [1f, 1f, 1f, .16f]), (OverlayStyleColor.ResizeGripHovered, [.78f, .82f, 1f, .60f]),
        (OverlayStyleColor.ResizeGripActive, [.78f, .82f, 1f, .90f]), (OverlayStyleColor.PlotLines, [1f, 1f, 1f, 1f]),
        (OverlayStyleColor.PlotLinesHovered, [.90f, .70f, 0f, 1f]), (OverlayStyleColor.PlotHistogram, [.90f, .70f, 0f, 1f]),
        (OverlayStyleColor.PlotHistogramHovered, [1f, .60f, 0f, 1f]), (OverlayStyleColor.TextSelectedBg, [1f, .03f, .03f, .35f]),
        (OverlayStyleColor.ModalWindowDimBg, [.20f, .20f, .20f, .35f]), (OverlayStyleColor.DragDropTarget, [1f, 1f, 0f, .90f]),
        // Newer than the original's ImGui: its tabs and table heads took the colors of headers and titles.
        (OverlayStyleColor.Tab, [.40f, .19f, 0f, 1f]), (OverlayStyleColor.TabHovered, [.97f, .57f, 0f, 1f]),
        (OverlayStyleColor.TabSelected, [.74f, .36f, 0f, 1f]), (OverlayStyleColor.TableHeaderBg, [.40f, .19f, 0f, 1f]),
    ];

    readonly string _directory;
    readonly CoreSettings _settings;
    readonly float[][] _vars = [.. Vars.Select(v => new[] { v.X, v.Y ?? 0f })];
    readonly float[][] _colors = [.. Colors.Select(c => c.Rgba.ToArray())];
    string _newName = "MyNewTheme";
    string? _loaded;

    public ThemeEditor(string configDirectory, CoreSettings settings)
    {
        _directory = Path.Combine(configDirectory, SettingsContainer.ThemesFolder);
        _settings = settings;
        if (!File.Exists(FileOf(Default))) Save(Default);
        ReadList();
        Load(_settings.Theme);
        _settings.Theme.OnValueChanged += () => Load(_settings.Theme);
    }

    string FileOf(string name) => Path.Combine(_directory, name + Extension);

    /// <summary>Newest first; also finds files put there by hand.</summary>
    public void ReadList()
    {
        if (!Directory.Exists(_directory)) return;
        _settings.Theme.Values.Clear();
        _settings.Theme.Values.AddRange(new DirectoryInfo(_directory).EnumerateFiles("*" + Extension)
            .OrderByDescending(f => f.LastWriteTimeUtc).Select(f => Path.GetFileNameWithoutExtension(f.Name)));
    }

    void Load(string name)
    {
        if (_loaded == name) return;
        _loaded = name;
        for (int i = 0; i < Vars.Length; i++) _vars[i] = [Vars[i].X, Vars[i].Y ?? 0f];
        for (int i = 0; i < Colors.Length; i++) _colors[i] = [.. Colors[i].Rgba];
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(FileOf(name)));
            for (int i = 0; i < Vars.Length; i++) Read(Vars[i].Name, _vars[i], Vars[i].Min, Vars[i].Max);
            for (int i = 0; i < Colors.Length; i++) Read(Colors[i].Id.ToString(), _colors[i], 0f, 1f);

            void Read(string key, float[] into, float min, float max)
            {
                if (!json.RootElement.TryGetProperty(key, out JsonElement values) || values.ValueKind != JsonValueKind.Array) return;
                int i = 0;
                foreach (JsonElement v in values.EnumerateArray().Take(into.Length))
                {
                    if (v.ValueKind == JsonValueKind.Number) into[i] = Math.Clamp(v.GetSingle(), min, max);
                    i++;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            DebugWindow.LogError($"Theme {name}: {e.Message} Using the default look.");
        }
    }

    void Save(string name)
    {
        var json = new JsonObject();
        for (int i = 0; i < Vars.Length; i++) json[Vars[i].Name] = Numbers(Vars[i].Y is null ? _vars[i][..1] : _vars[i]);
        for (int i = 0; i < Colors.Length; i++) json[Colors[i].Id.ToString()] = Numbers(_colors[i]);
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(FileOf(name), json.ToJsonString(Indented));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { DebugWindow.LogError($"Theme {name} not saved: {e.Message}"); }

        static JsonArray Numbers(float[] values) => new([.. values.Select(v => (JsonNode?)JsonValue.Create(MathF.Round(v, 3)))]);
    }

    /// <summary>Until <see cref="Pop"/> everything drawn has the theme's look.</summary>
    public void Push(IOverlayDraw ui)
    {
        for (int i = 0; i < Vars.Length; i++)
        {
            // Never fully see-through: the menu that could undo it would be gone.
            if (Vars[i].Id == OverlayStyleVar.Alpha) ui.PushStyleVar(Vars[i].Id, MathF.Max(0.1f, _vars[i][0] / 100f));
            else if (Vars[i].Y is null) ui.PushStyleVar(Vars[i].Id, _vars[i][0]);
            else ui.PushStyleVar(Vars[i].Id, _vars[i][0], _vars[i][1]);
        }
        for (int i = 0; i < Colors.Length; i++) ui.PushStyleColor(Colors[i].Id, ColorNode.Pack(_colors[i]));
    }

    public void Pop(IOverlayDraw ui)
    {
        ui.PopStyleColor(Colors.Length);
        ui.PopStyleVar(Vars.Length);
    }

    public void DrawPage(IOverlayDraw ui)
    {
        _settings.Theme.Draw(ui, "Select Theme");
        if (ui.Button("Save current theme settings to selected")) Save(_settings.Theme);
        ui.Text("");
        ui.SetNextItemWidth(200f);
        ui.InputText("New theme name", ref _newName, maxLength: 200);
        if (ui.Button("Create new theme from current"))
        {
            string name = string.Concat(_newName.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
            if (name.Length == 0 || File.Exists(FileOf(name))) DebugWindow.LogError(name.Length == 0 ? "The theme needs a name." : $"Theme {name} exists already.");
            else
            {
                Save(name);
                ReadList();
                _loaded = name; // what is on screen is what was saved
                _settings.Theme.Value = name;
            }
        }
        ui.Text("");
        ui.BeginTreeNode("Theme settings");
        for (int i = 0; i < Vars.Length; i++)
        {
            Var v = Vars[i];
            string format = v.Max <= 1f ? "%.2f" : "%.0f";
            ui.SetNextItemWidth(300f);
            if (v.Y is null) ui.SliderFloat(v.Name, ref _vars[i][0], v.Min, v.Max, format);
            else ui.SliderFloat2(v.Name, ref _vars[i][0], ref _vars[i][1], v.Min, v.Max, format);
        }
        ui.EndTreeNode();
        ui.Text("");
        ui.Text("Colors:");
        ui.BeginTable("colors", 2, OverlayTableFlags.SizingStretchSame);
        for (int i = 0; i < Colors.Length; i++)
        {
            float[] c = _colors[i];
            ui.TableNextColumn();
            ui.ColorEdit4(SettingsParser.Words(Colors[i].Id.ToString()), ref c[0], ref c[1], ref c[2], ref c[3],
                OverlayColorEditFlags.AlphaBar | OverlayColorEditFlags.NoInputs | OverlayColorEditFlags.AlphaPreviewHalf);
        }
        ui.EndTable();
    }
}
