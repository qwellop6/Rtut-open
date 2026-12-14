using Godot;
using System.Reflection;
using System.Runtime.Loader;
using Rtut.PluginApi;

namespace Rtut.Core;

/// <summary>One collectible ALC per plugin directory, so a plugin can be swapped and actually unloaded.</summary>
public class PluginLoadContext : AssemblyLoadContext
{
    readonly string _dir;
    readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginPath) : base(isCollectible: true)
    {
        _dir = System.IO.Path.GetDirectoryName(pluginPath);
        _resolver = new AssemblyDependencyResolver(pluginPath);
    }

    protected override Assembly Load(AssemblyName name)
    {
        // contract assembly MUST be the exact same instance the host already loaded
        var contract = typeof(IPlugin).Assembly;
        if (name.Name == contract.GetName().Name)
        {
            var loc = contract.Location;
            if (!string.IsNullOrEmpty(loc) && File.Exists(loc)) return LoadFromAssemblyPath(loc);
            return contract;
        }
        var p = _resolver.ResolveAssemblyToPath(name);
        if (p != null) return LoadFromAssemblyPath(p);
        return null;
    }
}

public class LoadedPlugin
{
    public string Dir = "";
    public string Name = "";
    public PluginLoadContext Context;
    public IPlugin Instance;
    public List<ITool> Tools = new();
    public string Error = "";
}

public class PluginLoader
{
    readonly string _pluginsRoot;
    readonly ToolRegistry _registry;
    public readonly List<LoadedPlugin> Loaded = new();

    public PluginLoader(string pluginsRoot, ToolRegistry registry)
    {
        _pluginsRoot = pluginsRoot;
        _registry = registry;
    }

    public class Context : IPluginContext
    {
        readonly string _dataDir;
        readonly ToolRegistry _registry;
        public Context(string dir, ToolRegistry reg) { _dataDir = dir; _registry = reg; }
        public string DataDir => _dataDir;
        public void Log(string message) => GD.Print("[plugin] " + message);
        public void RegisterTool(ITool tool)
        {
            if (tool == null) return;
            _registry.Register(tool);
            ToolsAdded?.Invoke(tool);
        }
        public event Action<ITool> ToolsAdded;
    }

    public List<LoadedPlugin> LoadAll()
    {
        if (!Directory.Exists(_pluginsRoot)) { Directory.CreateDirectory(_pluginsRoot); return Loaded; }
        foreach (var dir in Directory.GetDirectories(_pluginsRoot).Where(d => !Path.GetFileName(d).Equals("src", StringComparison.OrdinalIgnoreCase)))
        {
            var dlls = Directory.GetFiles(dir, "*.dll", SearchOption.TopDirectoryOnly)
                .Where(f => !Path.GetFileName(f).StartsWith("Rtut.PluginApi") && !Path.GetFileName(f).StartsWith("Rtut."))
                .ToArray();
            // pick the dll that references the contract
            string main = dlls.FirstOrDefault(f => ReferencesContract(f));
            if (main == null) continue;
            LoadOne(main);
        }
        return Loaded;
    }

    static bool ReferencesContract(string dllPath)
    {
        try
        {
            // cheap and reliable enough: assembly metadata contains the referenced assembly name
            var bytes = File.ReadAllBytes(dllPath);
            var text = System.Text.Encoding.ASCII.GetString(bytes);
            return text.Contains("Rtut.PluginApi");
        }
        catch { return false; }
    }
    public LoadedPlugin LoadOne(string dllPath)
    {
        var lp = new LoadedPlugin { Dir = Path.GetDirectoryName(dllPath) };
        try
        {
            lp.Context = new PluginLoadContext(dllPath);
            var asm = lp.Context.LoadFromAssemblyPath(dllPath);
            var type = asm.GetTypes().FirstOrDefault(t => t.IsClass && !t.IsAbstract && typeof(IPlugin).IsAssignableFrom(t));
            if (type == null) { lp.Error = "no IPlugin impl"; return lp; }
            lp.Instance = (IPlugin)Activator.CreateInstance(type);
            lp.Name = lp.Instance.Name;

            var ctx = new Context(lp.Dir, _registry);
            ctx.ToolsAdded += tool => lp.Tools.Add(tool);
            lp.Instance.Initialize(ctx);
            Loaded.Add(lp);
        }
        catch (Exception e)
        {
            lp.Error = e.ToString();
            GD.PrintErr("[plugin] load failed: " + lp.Error);
        }
        return lp;
    }

    /// <summary>Unload every plugin: drop its tools from the registry first, then the ALC.</summary>
    public void UnloadAll()
    {
        foreach (var lp in Loaded)
        {
            foreach (var tool in lp.Tools) _registry.Unregister(tool.Name);
            lp.Tools.Clear();
            lp.Instance = null;
            try { lp.Context?.Unload(); } catch { }
        }
        Loaded.Clear();
        for (int i = 0; i < 10; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
    }

    /// <summary>Hot reload: unload everything and scan the plugins folder again.</summary>
    public (int ok, int fail) ReloadAll()
    {
        UnloadAll();
        LoadAll();
        int ok = Loaded.Count(p => string.IsNullOrEmpty(p.Error));
        return (ok, Loaded.Count(p => !string.IsNullOrEmpty(p.Error)));
    }

    /// <summary>Unload a single plugin: drop its tools, unload its ALC, remove from the list.</summary>
    public void UnloadOne(LoadedPlugin lp)
    {
        if (lp == null) return;
        foreach (var tool in lp.Tools) _registry.Unregister(tool.Name);
        lp.Tools.Clear();
        lp.Instance = null;
        try { lp.Context?.Unload(); } catch { }
        Loaded.Remove(lp);
        for (int i = 0; i < 6; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
    }

    public string PluginsRoot => _pluginsRoot;

    /// <summary>Copy a plugin dll into plugins/&lt;name&gt;/ and load it.</summary>
    public LoadedPlugin ImportDll(string dllPath)
    {
        var name = Path.GetFileNameWithoutExtension(dllPath);
        var dir = Path.Combine(_pluginsRoot, name);
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, Path.GetFileName(dllPath));
        if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(dllPath), StringComparison.OrdinalIgnoreCase))
            File.Copy(dllPath, target, true);
        return LoadOne(target);
    }
}