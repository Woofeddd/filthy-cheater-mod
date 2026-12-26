using System.Text.Json;
using System.Text.Json.Nodes;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>The look of the mod's windows: files <c>config/themes/*.hudtheme</c>, and the menu page that changes them.</summary>
internal sealed class ThemeEditor
{
    const string Default = "Default", Extension = ".hudtheme";
    public const float MinFontSize = 10f, MaxFontSize = 32f;
    // The settings panel is deliberately denser than overlays; only PanelFontSize changes its default to 14.
    public const float DefaultPanelFontSize = 14f, DefaultOverlayFontSize = 18f;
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

    static string VarLabel(string name) => name switch
    {
        "Alpha" => "不透明度",
        "WindowPadding" => "窗口内边距",
        "FramePadding" => "控件内边距",
        "ItemInnerSpacing" => "控件内部间距",
        "ItemSpacing" => "控件间距",
        "GrabMinSize" => "滑块最小尺寸",
        "GrabRounding" => "滑块圆角",
        "IndentSpacing" => "缩进间距",
        "ScrollbarRounding" => "滚动条圆角",
        "ScrollbarSize" => "滚动条尺寸",
        "WindowTitleAlign" => "窗口标题对齐",
        "WindowRounding" => "窗口圆角",
        "ChildWindowRounding" => "子窗口圆角",
        "FrameRounding" => "控件圆角",
        _ => name,
    };

    static string ColorLabel(OverlayStyleColor id) => id switch
    {
        OverlayStyleColor.Text => "文本",
        OverlayStyleColor.TextDisabled => "禁用文本",
        OverlayStyleColor.WindowBg => "窗口背景",
        OverlayStyleColor.ChildBg => "子窗口背景",
        OverlayStyleColor.PopupBg => "弹出窗口背景",
        OverlayStyleColor.Border => "边框",
        OverlayStyleColor.BorderShadow => "边框阴影",
        OverlayStyleColor.FrameBg => "控件背景",
        OverlayStyleColor.FrameBgHovered => "控件背景（悬停）",
        OverlayStyleColor.FrameBgActive => "控件背景（激活）",
        OverlayStyleColor.TitleBg => "标题栏背景",
        OverlayStyleColor.TitleBgActive => "标题栏背景（激活）",
        OverlayStyleColor.TitleBgCollapsed => "标题栏背景（折叠）",
        OverlayStyleColor.MenuBarBg => "菜单栏背景",
        OverlayStyleColor.ScrollbarBg => "滚动条背景",
        OverlayStyleColor.ScrollbarGrab => "滚动条滑块",
        OverlayStyleColor.ScrollbarGrabHovered => "滚动条滑块（悬停）",
        OverlayStyleColor.ScrollbarGrabActive => "滚动条滑块（激活）",
        OverlayStyleColor.CheckMark => "勾选标记",
        OverlayStyleColor.SliderGrab => "滑块",
        OverlayStyleColor.SliderGrabActive => "滑块（激活）",
        OverlayStyleColor.Button => "按钮",
        OverlayStyleColor.ButtonHovered => "按钮（悬停）",
        OverlayStyleColor.ButtonActive => "按钮（激活）",
        OverlayStyleColor.Header => "标题栏",
        OverlayStyleColor.HeaderHovered => "标题栏（悬停）",
        OverlayStyleColor.HeaderActive => "标题栏（激活）",
        OverlayStyleColor.Separator => "分隔线",
        OverlayStyleColor.SeparatorHovered => "分隔线（悬停）",
        OverlayStyleColor.SeparatorActive => "分隔线（激活）",
        OverlayStyleColor.ResizeGrip => "缩放柄",
        OverlayStyleColor.ResizeGripHovered => "缩放柄（悬停）",
        OverlayStyleColor.ResizeGripActive => "缩放柄（激活）",
        OverlayStyleColor.PlotLines => "图表折线",
        OverlayStyleColor.PlotLinesHovered => "图表折线（悬停）",
        OverlayStyleColor.PlotHistogram => "图表柱状图",
        OverlayStyleColor.PlotHistogramHovered => "图表柱状图（悬停）",
        OverlayStyleColor.TextSelectedBg => "选中文本背景",
        OverlayStyleColor.ModalWindowDimBg => "模态窗口遮罩",
        OverlayStyleColor.DragDropTarget => "拖放目标",
        OverlayStyleColor.Tab => "标签页",
        OverlayStyleColor.TabHovered => "标签页（悬停）",
        OverlayStyleColor.TabSelected => "标签页（选中）",
        OverlayStyleColor.TableHeaderBg => "表头背景",
        _ => id.ToString(),
    };

    readonly string _directory;
    readonly CoreSettings _settings;
    readonly float[][] _vars = [.. Vars.Select(v => new[] { v.X, v.Y ?? 0f })];
    readonly float[][] _colors = [.. Colors.Select(c => c.Rgba.ToArray())];
    float _panelFontSize = DefaultPanelFontSize;
    float _overlayFontSize = DefaultOverlayFontSize;
    string _newName = "我的新主题";
    string? _loaded;

    /// <summary>Font size in pixels for the settings panel (window, pages, plugin settings).</summary>
    public float PanelFontSize => _panelFontSize;

    /// <summary>Font size in pixels for everything that is not the settings panel: overlays, labels, status lines.</summary>
    public float OverlayFontSize => _overlayFontSize;

    static float ReadFontSize(JsonElement value, float fallback)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float one))
            return Math.Clamp(one, MinFontSize, MaxFontSize);
        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            && value[0].ValueKind == JsonValueKind.Number && value[0].TryGetSingle(out float arrayValue))
            return Math.Clamp(arrayValue, MinFontSize, MaxFontSize);
        return fallback;
    }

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
        _panelFontSize = DefaultPanelFontSize;
        _overlayFontSize = DefaultOverlayFontSize;
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(FileOf(name)));
            for (int i = 0; i < Vars.Length; i++) Read(Vars[i].Name, _vars[i], Vars[i].Min, Vars[i].Max);
            for (int i = 0; i < Colors.Length; i++) Read(Colors[i].Id.ToString(), _colors[i], 0f, 1f);
            // "FontSize" was the single slider of the previous build; it seeds both new sizes.
            if (json.RootElement.TryGetProperty("FontSize", out JsonElement legacySize))
            {
                // A valid old single slider seeds both sizes (an explicit user choice). Invalid data falls back
                // to each control's own new default instead of leaking the old 18 px into the panel.
                _panelFontSize = ReadFontSize(legacySize, DefaultPanelFontSize);
                _overlayFontSize = ReadFontSize(legacySize, DefaultOverlayFontSize);
            }
            if (json.RootElement.TryGetProperty("PanelFontSize", out JsonElement panelSize))
                _panelFontSize = ReadFontSize(panelSize, _panelFontSize);
            if (json.RootElement.TryGetProperty("OverlayFontSize", out JsonElement overlaySize))
                _overlayFontSize = ReadFontSize(overlaySize, _overlayFontSize);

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
            DebugWindow.LogError($"主题 {name}：{e.Message} 将使用默认外观。");
        }
    }

    void Save(string name)
    {
        var json = new JsonObject();
        for (int i = 0; i < Vars.Length; i++) json[Vars[i].Name] = Numbers(Vars[i].Y is null ? _vars[i][..1] : _vars[i]);
        json["PanelFontSize"] = Numbers([_panelFontSize]);
        json["OverlayFontSize"] = Numbers([_overlayFontSize]);
        for (int i = 0; i < Colors.Length; i++) json[Colors[i].Id.ToString()] = Numbers(_colors[i]);
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(FileOf(name), json.ToJsonString(Indented));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { DebugWindow.LogError($"主题 {name} 未保存：{e.Message}"); }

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
        _settings.Theme.Draw(ui, "选择主题");
        if (ui.Button("将当前主题设置保存到所选主题")) Save(_settings.Theme);
        ui.Text("");
        ui.SetNextItemWidth(200f);
        ui.InputText("新主题名称", ref _newName, maxLength: 200);
        if (ui.Button("以当前设置创建新主题"))
        {
            string name = string.Concat(_newName.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
            if (name.Length == 0 || File.Exists(FileOf(name))) DebugWindow.LogError(name.Length == 0 ? "主题需要名称。" : $"主题 {name} 已存在。");
            else
            {
                Save(name);
                ReadList();
                _loaded = name; // what is on screen is what was saved
                _settings.Theme.Value = name;
            }
        }
        ui.Text("");
        ui.BeginTreeNode("主题设置");
        for (int i = 0; i < Vars.Length; i++)
        {
            Var v = Vars[i];
            string format = v.Max <= 1f ? "%.2f" : "%.0f";
            ui.SetNextItemWidth(300f);
            if (v.Y is null) ui.SliderFloat(VarLabel(v.Name), ref _vars[i][0], v.Min, v.Max, format);
            else ui.SliderFloat2(VarLabel(v.Name), ref _vars[i][0], ref _vars[i][1], v.Min, v.Max, format);
        }
        ui.SetNextItemWidth(300f);
        ui.SliderFloat("设置面板字体大小", ref _panelFontSize, MinFontSize, MaxFontSize, "%.0f px");
        ui.SetNextItemWidth(300f);
        ui.SliderFloat("非面板字体大小", ref _overlayFontSize, MinFontSize, MaxFontSize, "%.0f px");
        ui.EndTreeNode();
        ui.Text("");
        ui.Text("颜色：");
        ui.BeginTable("colors", 2, OverlayTableFlags.SizingStretchSame);
        for (int i = 0; i < Colors.Length; i++)
        {
            float[] c = _colors[i];
            ui.TableNextColumn();
            ui.ColorEdit4(ColorLabel(Colors[i].Id), ref c[0], ref c[1], ref c[2], ref c[3],
                OverlayColorEditFlags.AlphaBar | OverlayColorEditFlags.NoInputs | OverlayColorEditFlags.AlphaPreviewHalf);
        }
        ui.EndTable();
    }
}
