using System.Diagnostics;
using System.Numerics;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Client;

internal sealed class PassiveSkillTreePlanterSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<int> PickedBorderWidth { get; set; } = new(1, 1, 5);
    public RangeNode<int> UnpickedBorderWidth { get; set; } = new(3, 1, 5);
    public RangeNode<int> WrongPickedBorderWidth { get; set; } = new(3, 1, 5);
    public RangeNode<int> LineWidth { get; set; } = new(3, 0, 5);
    public ColorNode PickedBorderColor { get; set; } = new(128, 128, 128);
    public ColorNode UnpickedBorderColor { get; set; } = new(0, 255, 0);
    public ColorNode WrongPickedBorderColor { get; set; } = new(255, 0, 0);
    public ColorNode LineColor { get; set; } = new(0, 255, 0, 50);
    [IgnoreMenu]
    public TextNode SelectedURLFile { get; set; } = new();
}

/// <summary>Shows a planned build on the passive tree: what is missing, what does not belong to it.</summary>
internal sealed class PassiveSkillTreePlanter : BaseSettingsPlugin<PassiveSkillTreePlanterSettings>
{
    const int LongestInput = 16384; // LECE takes no more
    const string GraphFile = "metadata/passiveskillgraph.psg", Folder = "Builds";
    static readonly string[] Pages = ["Build Selection", "Build Edit", "Add Build", "Colors", "Sliders"];
    static readonly uint White = OverlayColors.Rgba(255, 255, 255), Green = OverlayColors.Rgba(0, 200, 0), Red = OverlayColors.Rgba(255, 0, 0);

    readonly record struct Skill(string Name, float Size, bool OnMainTree);

    Dictionary<uint, PassiveTree.Node> _tree = [];
    Dictionary<uint, Skill> _skills = [];
    HashSet<uint> _build = [];
    string[] _files = [];
    string _name = "", _url = "", _thread = "", _newName = "", _newUrl = "", _newThread = "";
    int _page;
    (string Text, Task<IReadOnlyList<PobImport.Tree>> Trees, Action<IReadOnlyList<PobImport.Tree>> Then)? _import;
    readonly TimeCache<HashSet<uint>> _picked;

    public PassiveSkillTreePlanter()
    {
        Description = "Shows a build on the passive tree. Takes what Path of Building takes: addresses of trees (pathofexile.com, poeplanner.com, poeskilltree.com, poeurl.com), links of builds (pobb.in, pastebin.com, poe.ninja, maxroll.gg, pob.codes, rentry.co, poedb.tw) and build codes. Nodes of cluster jewels are not shown.";
        _picked = new(() => [.. GameController.Game.PassiveTree.GetAllocatedPassives(false, false).AllocatedNodeIds.Select(id => (uint)id)], 250);
    }

    string BuildFolder => Path.Combine(DirectoryFullName, Folder);

    string FileOf(string build) => Path.Combine(BuildFolder, build + ".txt");

    public override void OnLoad()
    {
        Directory.CreateDirectory(BuildFolder);
        LoadBuildFiles();
        if (Settings.SelectedURLFile.Value.Length > 0) Select(Settings.SelectedURLFile);
    }

    void LoadBuildFiles() => _files = [.. Directory.EnumerateFiles(BuildFolder, "*.txt").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)];

    void Select(string build)
    {
        _build = [];
        (_name, _url, _thread) = ("", "", "");
        if (!File.Exists(FileOf(build)))
        {
            Settings.SelectedURLFile.Value = "";
            LogMessage("Select a build in the settings");
            return;
        }
        string[] lines = File.ReadAllLines(FileOf(build));
        Settings.SelectedURLFile.Value = build;
        (_name, _url, _thread) = (build, lines.ElementAtOrDefault(0) ?? "", lines.ElementAtOrDefault(1) ?? "");
        if (PassiveTree.NodesOf(_url) is { } nodes) _build = nodes;
        else LogError($"no passive tree address in {build}.txt");
    }

    /// <summary>Writes a build's file if its name and address are good.</summary>
    bool Save(string build, string url, string thread, bool overwrite)
    {
        if (build.Length == 0 || build.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) LogError($"\"{build}\" can't be a file name");
        else if (!overwrite && File.Exists(FileOf(build))) LogError($"there is a build {build} already");
        else if (PassiveTree.NodesOf(url) is null) LogError("that is not a link or code Path of Building would take");
        else
        {
            File.WriteAllLines(FileOf(build), thread.Length > 0 ? [url, thread] : [url]);
            LoadBuildFiles();
            return true;
        }
        return false;
    }

    /// <summary>Saves the build at once, or when Path of Building's link is loaded: a tree's address is kept in the file, so it is only asked once.</summary>
    void Import(string build, string url, string thread, bool overwrite)
    {
        if (!PobImport.Takes(url))
        {
            if (Save(build, url, thread, overwrite)) Done(build);
            return;
        }
        if (thread.Length == 0 && url.Contains("://", StringComparison.Ordinal)) thread = url;
        _import = (url, Task.Run(() => PobImport.Load(url)), trees =>
        {
            PobImport.Tree active = trees.FirstOrDefault(t => t.Active) ?? trees[0];
            if (overwrite || trees.Count == 1)
            {
                if (Save(build, active.Url, thread, overwrite)) Done(build);
                return;
            }
            // Every tree of the build is a build of its own here.
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < trees.Count; i++)
            {
                string title = string.Join("", trees[i].Title.Split(Path.GetInvalidFileNameChars())).Trim(), name = $"{build} - {(title.Length > 0 ? title : "Default")}";
                if (!names.Add(name)) names.Add(name = $"{name} ({i + 1})");
                if (Save(name, trees[i].Url, thread, overwrite: false) && trees[i] == active) Done(name);
            }
        });

        void Done(string name)
        {
            Select(name);
            if (!overwrite) _newName = _newUrl = _newThread = "";
        }
    }

    void FinishImport()
    {
        if (_import is not { Trees.IsCompleted: true } import) return;
        _import = null;
        if (import.Trees.IsCompletedSuccessfully) import.Then(import.Trees.Result);
        else LogError($"can't load the build: {(import.Trees.Exception?.InnerException is { } e and not OperationCanceledException ? e.Message : "no answer")}");
    }

    void Rename(string to)
    {
        string from = Settings.SelectedURLFile;
        if (to == from || !Save(to, _url, _thread, overwrite: false)) return;
        File.Delete(FileOf(from));
        LoadBuildFiles();
        Select(to);
    }

    public override void DrawSettings()
    {
        FinishImport();
        IOverlayDraw ui = Graphics.LowLevel;
        ui.BeginChild("LeftSettings", 150f);
        for (int i = 0; i < Pages.Length; i++) if (ui.Selectable(Pages[i], _page == i)) _page = i;
        ui.EndChild();
        ui.SameLine();
        ui.BeginChild("RightSettings", 0f, 0f, OverlayChildFlags.Borders);
        string selected = Settings.SelectedURLFile;
        if (_import is not null) ui.Text("Loading the build...");
        switch (_page)
        {
            case 0:
                if (ui.Button("Open Build Folder")) Open(BuildFolder);
                ui.SameLine();
                if (ui.Button("Reload List")) LoadBuildFiles();
                ui.SameLine();
                if (ui.Button("Open Forum Thread"))
                {
                    // The address comes from a text file: only ever a web page, never a program.
                    if (Uri.TryCreate(_thread, UriKind.Absolute, out Uri? thread) && thread.Scheme is "https" or "http") Open(thread.AbsoluteUri);
                    else LogMessage("This build has no forum link");
                }
                int index = Array.IndexOf(_files, selected);
                ui.SetNextItemWidth(250f);
                if (ui.Combo("Build Files", ref index, _files) && index >= 0) Select(_files[index]);
                break;
            case 1 when selected.Length > 0:
                ui.InputText("##RenameLabel", ref _name, null, 128);
                ui.SameLine();
                if (ui.Button("Rename Build")) Rename(_name.Trim());
                ui.InputText("##ChangeURL", ref _url, null, LongestInput);
                ui.SameLine();
                if (ui.Button("Change URL") && _import is null) Import(selected, _url.Trim(), _thread, overwrite: true);
                ui.InputText("##ChangeThreadURL", ref _thread, null, 1024);
                ui.SameLine();
                if (ui.Button("Change Thread URL") && Save(selected, _url, _thread.Trim(), overwrite: true)) Select(selected);
                break;
            case 1:
                ui.Text("No Build Selected");
                break;
            case 2:
                ui.InputText("Build Name", ref _newName, null, 128);
                ui.InputText("Build URL", ref _newUrl, null, LongestInput);
                ui.InputText("Build Thread URL", ref _newThread, null, 1024);
                if (ui.Button("Create Build") && _import is null) Import(_newName.Trim(), _newUrl.Trim(), _newThread.Trim(), overwrite: false);
                break;
            case 3:
                Settings.PickedBorderColor.Draw(ui, "Border Color");
                Settings.UnpickedBorderColor.Draw(ui, "Unpicked Border Color");
                Settings.WrongPickedBorderColor.Draw(ui, "Wrong picked Border Color");
                Settings.LineColor.Draw(ui, "Line Color");
                break;
            default:
                Settings.PickedBorderWidth.Draw(ui, "Picked Border Width");
                Settings.UnpickedBorderWidth.Draw(ui, "Unpicked Border Width");
                Settings.WrongPickedBorderWidth.Draw(ui, "WrongPicked Border Width");
                Settings.LineWidth.Draw(ui, "Line Width");
                break;
        }
        ui.EndChild();
    }

    void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException) { LogError($"can't open {target}: {e.Message}"); }
    }

    public override void Render()
    {
        if (!GameController.Game.Screens.IsPanelOpen(GamePanel.PassiveTree)) return;
        if (_build.Count == 0 || !ReadTree()) return;
        HashSet<uint> picked = _picked.Value;
        List<uint> wrong = [.. picked.Where(id => !_build.Contains(id) && _skills.TryGetValue(id, out Skill s) && s.OnMainTree)];
        PassiveTree.Fit? fit = PassiveTree.OnScreen(GameController);
        if (fit is { } f)
        {
            foreach (uint id in _build) DrawLinks(f, id);
            foreach (uint id in _build)
            {
                if (picked.Contains(id)) DrawNode(f, id, Settings.PickedBorderColor, Settings.PickedBorderWidth);
                else DrawNode(f, id, Settings.UnpickedBorderColor, Settings.UnpickedBorderWidth);
            }
            foreach (uint id in wrong) DrawNode(f, id, Settings.WrongPickedBorderColor, Settings.WrongPickedBorderWidth);
        }
        float scale = Graphics.Scale(15);
        var at = new Vector2(50f, 300f);
        Graphics.DrawText($"Total Tree Nodes: {_build.Count}", at, White, scale);
        Graphics.DrawText($"Picked Nodes: {_build.Count(picked.Contains)}", at + new Vector2(0f, 20f), Green, scale);
        Graphics.DrawText($"Wrong Picked Nodes: {wrong.Count}", at + new Vector2(0f, 40f), Red, scale);
        if (fit is null) DrawList(picked, wrong);
    }

    bool ReadTree()
    {
        if (_tree.Count > 0) return true;
        if (GameController.Game.DatTables.GetTable("PassiveSkills")?.Rows is not { Count: > 0 } rows || GameController.Game.Files.ReadAllBytes(GraphFile) is not { Length: > 0 } file)
        {
            LogError("can't read the passive tree from the game's files");
            _build = [];
            return false;
        }
        foreach (IDatRow row in rows)
        {
            float size = row.GetBool("IsKeystone") ? 250f : row.GetBool("IsNotable") ? 170f : row.GetBool("IsJewelSocket") ? 160f : 100f;
            bool main = row.GetForeignRow("AscendancyKey") is null && row.GetForeignRow("DescendancyKey") is null && !row.GetBool("IsProxyPassive") && !row.GetBool("IsExpansion");
            _skills[(uint)row.GetInt32("PassiveSkillGraphId")] = new Skill(row.GetString("Name") ?? "", size, main);
        }
        _tree = PassiveTree.Read(file);
        return true;
    }

    bool OnScreen(Vector2 at) => at.X > 0f && at.Y > 0f && at.X < Graphics.ScreenSize.X && at.Y < Graphics.ScreenSize.Y;

    void DrawNode(PassiveTree.Fit fit, uint id, uint color, int width)
    {
        if (!_tree.TryGetValue(id, out PassiveTree.Node? node) || !_skills.TryGetValue(id, out Skill skill) || !skill.OnMainTree) return;
        Vector2 at = fit.Of(node.Position);
        if (OnScreen(at)) Graphics.DrawCircle(at, skill.Size * fit.Scale / 2f, color, thickness: width);
    }

    void DrawLinks(PassiveTree.Fit fit, uint id)
    {
        if (Settings.LineWidth == 0 || !_tree.TryGetValue(id, out PassiveTree.Node? node) || !_skills.TryGetValue(id, out Skill skill) || !skill.OnMainTree) return;
        foreach (uint to in node.Links)
        {
            if (!_build.Contains(to) || !_tree.TryGetValue(to, out PassiveTree.Node? other) || !_skills.TryGetValue(to, out Skill end) || !end.OnMainTree) continue;
            Vector2 a = fit.Of(node.Position), b = fit.Of(other.Position);
            if (OnScreen(a) || OnScreen(b)) Graphics.DrawLine(a, b, Settings.LineWidth, Settings.LineColor);
        }
    }

    /// <summary>Where the nodes could not be found on the screen: the same as a list, and the game's own search marks them.</summary>
    void DrawList(HashSet<uint> picked, List<uint> wrong)
    {
        IOverlayDraw ui = Graphics.LowLevel;
        bool open = true;
        if (Graphics.BeginWindow("Passive tree###PassiveSkillTreePlanter", ref open, 320f, 420f))
        {
            ui.TextWrapped("Could not find the nodes on the screen. Click a name: the tree's search marks it.");
            Names("Missing", _build.Where(id => !picked.Contains(id)));
            Names("Wrong", wrong);
        }
        Graphics.EndWindow();
        if (!open) _build = [];

        void Names(string title, IEnumerable<uint> ids)
        {
            var names = ids.Where(_skills.ContainsKey).Select(id => _skills[id]).Where(s => s.Name.Length > 0).GroupBy(s => s.Name).OrderByDescending(g => g.First().Size).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            ui.SeparatorText(title);
            foreach (var name in names) if (ui.Selectable($"{name.Key} ({name.Count()})##{title}{name.Key}")) GameController.Game.PassiveTree.SetSearchText(name.Key);
        }
    }
}
