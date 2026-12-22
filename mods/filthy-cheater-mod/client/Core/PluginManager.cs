using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security;
using LocalExile.Client.Sdk;

namespace FilthyCheater.Core;

/// <summary>
/// Finds, loads and reloads plugins: the built-in ones of this assembly, and those of players in the data folder:
/// <c>Plugins\Compiled\&lt;Name&gt;\*.dll</c>, and <c>Plugins\Source\&lt;Name&gt;\&lt;Name&gt;.csproj</c>, which is built into
/// Compiled with the .NET SDK. The data folder survives updates of the mod.
/// </summary>
public sealed class PluginManager
{
    readonly GameController _game;
    readonly string _source, _compiled;
    readonly Dictionary<string, External> _external = new(StringComparer.OrdinalIgnoreCase);
    List<PluginWrapper> _plugins = [];
    int _compiling;

    sealed record External(DateTime Written, PluginLoadContext? Context, List<PluginWrapper> Plugins);

    internal PluginManager(GameController game, GraphicsStyle style)
    {
        _game = game;
        Style = style;
        RootDirectory = game.Context.ModDataDirectory;
        _source = Path.Combine(RootDirectory, "Plugins", "Source");
        _compiled = Path.Combine(RootDirectory, "Plugins", "Compiled");
    }

    public string RootDirectory { get; }

    internal GraphicsStyle Style { get; }

    /// <summary>In the order they tick and draw.</summary>
    public IReadOnlyList<PluginWrapper> Plugins => _plugins;

    internal void LoadAll()
    {
        Directory.CreateDirectory(_compiled);
        Directory.CreateDirectory(_source);
        WriteBuildProps();
        foreach (PluginWrapper plugin in Create(typeof(PluginManager).Assembly, RootDirectory, null)) Add(plugin);
        CheckExternal();
    }

    internal void UnloadAll()
    {
        foreach (PluginWrapper plugin in _plugins.ToArray()) Remove(plugin);
        foreach (External e in _external.Values) e.Context?.Unload();
        _external.Clear();
    }

    /// <summary>Sends an event to every other running plugin.</summary>
    public void ReceivePluginEvent(string eventId, object? args, IPlugin owner)
    {
        foreach (PluginWrapper plugin in _plugins)
        {
            if (plugin.IsEnable && plugin.Plugin != owner) plugin.Call("ReceiveEvent", () => plugin.Plugin.ReceiveEvent(eventId, args));
        }
    }

    List<PluginWrapper> Create(Assembly assembly, string directory, string? folder)
    {
        var found = new List<PluginWrapper>();
        foreach (Type type in assembly.GetTypes().Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(IPlugin))))
        {
            var plugin = (IPlugin)Activator.CreateInstance(type)!;
            plugin.DirectoryFullName = directory;
            // The folder in the name: two players' plugins may both be called "Radar".
            string name = folder is null || folder == type.Name ? type.Name : $"{folder}.{type.Name}";
            found.Add(new PluginWrapper(plugin, name, _game, this));
        }
        return found;
    }

    // Copies, never changes the list: a plugin may be added or removed while the list is walked.
    void Add(PluginWrapper plugin)
    {
        plugin.Load();
        _plugins = [.. _plugins.Append(plugin).OrderBy(p => p.Plugin.Order)];
        if (_game.Area is { } area) plugin.Call("AreaChange", () => plugin.Plugin.AreaChange(area));
    }

    void Remove(PluginWrapper plugin)
    {
        _plugins = [.. _plugins.Where(p => p != plugin)];
        plugin.Unload();
    }

    /// <summary>Loads new DLLs in Compiled, reloads changed ones, unloads removed ones.</summary>
    internal void CheckExternal()
    {
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in Directory.EnumerateDirectories(_compiled))
        {
            string folder = Path.GetFileName(directory);
            string dll = Path.Combine(directory, folder + ".dll");
            if (!File.Exists(dll)) continue;
            present.Add(folder);
            DateTime written = File.GetLastWriteTimeUtc(dll);
            if (_external.TryGetValue(folder, out External? loaded) && loaded.Written == written) continue;
            PluginLoadContext? context = null;
            try
            {
                context = new PluginLoadContext(directory);
                List<PluginWrapper> plugins = Create(context.LoadFile(dll), directory, folder);
                Unload(folder);
                _external[folder] = new External(written, context, plugins);
                foreach (PluginWrapper plugin in plugins) Add(plugin);
                DebugWindow.LogMsg(plugins.Count == 0 ? $"{folder}: no plugin in the DLL" : $"{folder} loaded");
            }
            catch (IOException) when (DateTime.UtcNow - written < TimeSpan.FromSeconds(10))
            {
                context?.Unload(); // still being written: the next check takes it
            }
            catch (Exception e)
            {
                // The version before keeps running; this file is not tried again until it changes.
                context?.Unload();
                _external[folder] = loaded is null ? new External(written, null, []) : loaded with { Written = written };
                Exception cause = e is ReflectionTypeLoadException { LoaderExceptions: [{ } first, ..] } ? first : e.InnerException ?? e;
                DebugWindow.LogError($"{folder} not loaded: {cause.Message}", 12f);
            }
        }
        foreach (string gone in _external.Keys.Where(f => !present.Contains(f)).ToArray()) Unload(gone);
    }

    void Unload(string folder)
    {
        if (!_external.Remove(folder, out External? loaded)) return;
        foreach (PluginWrapper plugin in loaded.Plugins) Remove(plugin);
        loaded.Context?.Unload();
    }

    /// <summary>Builds the plugins in Source whose files are newer than their DLL, in the background.</summary>
    internal void CompileSources()
    {
        if (Interlocked.Exchange(ref _compiling, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                foreach (string project in Directory.EnumerateDirectories(_source).SelectMany(d => Directory.EnumerateFiles(d, "*.csproj")))
                {
                    if (NeedsBuild(project)) Compile(project);
                }
            }
            catch (Win32Exception)
            {
                DebugWindow.LogError("Plugins in Source need the .NET 10 SDK (dotnet.microsoft.com); finished DLLs in Compiled do not.", 12f);
            }
            catch (Exception e) { DebugWindow.LogError($"Compile plugins: {e.Message}", 12f); }
            finally { Volatile.Write(ref _compiling, 0); }
        });
    }

    bool NeedsBuild(string project)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        DateTime built = File.GetLastWriteTimeUtc(Path.Combine(_compiled, name, name + ".dll")); // year 1601 when missing
        string folder = Path.GetDirectoryName(project)!;
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar)[0] is not ("obj" or "bin"))
            .Any(f => File.GetLastWriteTimeUtc(f) > built);
    }

    static void Compile(string project)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        DebugWindow.LogMsg($"Compiling {name} ...");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(project)!,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        };
        foreach (string arg in (string[])["build", project, "-c", "Release", "-nologo", "-v", "q", "-nodeReuse:false", "-p:UseSharedCompilation=false"])
        {
            start.ArgumentList.Add(arg);
        }
        using Process build = Process.Start(start)!;
        string output = build.StandardOutput.ReadToEnd();
        build.WaitForExit();
        if (build.ExitCode == 0) return; // CheckExternal finds the new DLL
        string[] errors = [.. output.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains("error", StringComparison.Ordinal)).Distinct()];
        DebugWindow.LogError($"{name} does not compile:\n{string.Join('\n', errors.DefaultIfEmpty(output.Trim()).Take(5))}", 20f);
    }

    /// <summary>What every plugin project needs (target, references, output folder), so that its own csproj stays one line.</summary>
    void WriteBuildProps()
    {
        string props = Path.Combine(_source, "Directory.Build.props");
        string core = typeof(PluginManager).Assembly.GetName().Name!;
        string text = $"""
            <Project>
              <!-- Written by the Filthy Cheater Mod at every start: change your own csproj instead. -->
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <OutputPath>{Xml(_compiled)}\$(MSBuildProjectName)\</OutputPath>
                <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
                <GenerateDependencyFile>false</GenerateDependencyFile>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="{core}" HintPath="{Xml(Path.Combine(_game.Context.ModDirectory, core + ".dll"))}" Private="false" />
                <Reference Include="LocalExile.Client.Sdk" HintPath="{Xml(typeof(IClientMod).Assembly.Location)}" Private="false" />
                <Using Include="FilthyCheater.Core" />
                <Using Include="LocalExile.Client.Sdk" />
                <Using Include="LocalExile.Client.Sdk.Engine" />
              </ItemGroup>
            </Project>
            """;
        if (!File.Exists(props) || File.ReadAllText(props) != text) File.WriteAllText(props, text);

        static string Xml(string s) => SecurityElement.Escape(s);
    }
}

/// <summary>One player plugin's DLLs, loaded from memory (the files stay free to be replaced) and unloadable.</summary>
internal sealed class PluginLoadContext(string directory) : AssemblyLoadContext(Path.GetFileName(directory), isCollectible: true)
{
    static readonly Assembly[] Shared = [typeof(IPlugin).Assembly, typeof(IClientMod).Assembly];

    public Assembly LoadFile(string dll)
    {
        using var code = new MemoryStream(File.ReadAllBytes(dll));
        string pdb = Path.ChangeExtension(dll, ".pdb");
        using var symbols = File.Exists(pdb) ? new MemoryStream(File.ReadAllBytes(pdb)) : null;
        return LoadFromStream(code, symbols);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        // The framework and the SDK are the running ones, whatever copy lies beside the plugin.
        if (Shared.FirstOrDefault(a => a.GetName().Name == name.Name) is { } shared) return shared;
        string dll = Path.Combine(directory, name.Name + ".dll");
        return File.Exists(dll) ? LoadFile(dll) : null;
    }
}
