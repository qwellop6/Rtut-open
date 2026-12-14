English | [简体中文](plugin-guide.zh-CN.md)

# Plugin guide

Everything the assistant can do beyond talking comes from an `ITool`. Tools are
registered by plugins, and plugins are plain `.NET 8` class libraries.

## 1. The contract

`PluginApi/Splice.cs` (namespace `Rtut.PluginApi`):

```csharp
public interface IPlugin
{
    string Name { get; }
    void Initialize(IPluginContext ctx);
}

public interface IPluginContext
{
    string DataDir { get; }              // per-plugin writable folder
    void Log(string message);            // goes to the host log
    void RegisterTool(ITool tool);
}

public interface ITool
{
    string Name { get; }                 // what the model calls
    string Description { get; }          // what the model reads to decide
    string ParametersJson { get; }       // JSON Schema for the arguments
    bool Dangerous { get; }              // gated by the permission mode
    string Invoke(string argumentsJson); // return a string, always
}
```

## 2. A minimal plugin

```csharp
using Rtut.PluginApi;

namespace MyPlugin;

public class MyPlugin : IPlugin
{
    public string Name => "MyPlugin";

    public void Initialize(IPluginContext ctx)
    {
        ctx.Log("MyPlugin loaded, data dir = " + ctx.DataDir);
        ctx.RegisterTool(new TimeTool());
    }
}

public class TimeTool : ITool
{
    public string Name => "get_time";
    public string Description => "Get current local date and time.";
    public string ParametersJson => "{\"type\":\"object\",\"properties\":{}}";
    public bool Dangerous => false;
    public string Invoke(string argumentsJson) => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
}
```

## 3. Project file

Three things matter:

```xml
<AssemblyName>MyPlugin</AssemblyName>
<EnableDynamicLoading>true</EnableDynamicLoading>

<ProjectReference Include="..\..\..\PluginApi\Rtut.PluginApi.csproj">
  <Private>false</Private>
  <ExcludeAssets>runtime</ExcludeAssets>
</ProjectReference>
```

`<Private>false</Private>` keeps the contract DLL out of your output folder — the host
resolves `Rtut.PluginApi` to its own copy, so there is never a second one.

## 4. Build & install

```powershell
dotnet build plugins\src\MyPlugin\MyPlugin.csproj -c Release
# copy MyPlugin.dll into plugins\MyPlugin\
```

Layout the loader expects:

```text
plugins/
├─ SampleClock/SampleClock.dll
└─ MyPlugin/MyPlugin.dll
```

Built `.dll` files are git-ignored (`plugins/*/*.dll`).

## 5. Loading model

One collectible `AssemblyLoadContext` per plugin directory. That means an assembly named
`MyPlugin.Native` in `A/MyPlugin.Native.dll` never collides with the one in `B/`, and a
plugin actually unloads when removed instead of leaking forever.

Throw from `Initialize` and only that plugin fails — the host keeps running.

## 6. Arguments

`Invoke` receives the raw JSON the model produced. Parse defensively:

```csharp
public string Invoke(string argumentsJson)
{
    try
    {
        var text = JsonNode.Parse(argumentsJson)?["text"]?.GetValue<string>() ?? "";
        if (string.IsNullOrWhiteSpace(text)) return "empty text";
        var f = Path.Combine(_dir, "notes.txt");
        File.AppendAllText(f, text + Environment.NewLine);
        return "ok, appended to " + f;
    }
    catch (Exception e) { return "error: " + e.Message; }
}
```

Return `error: ...` rather than throwing — a thrown exception just turns into an opaque
failure string for the model.

## 7. Dangerous tools

`Dangerous => true` means:

| `permission` | Behaviour |
| --- | --- |
| `safe` | blocked, model is told it was refused |
| `ask` | host shows a confirmation prompt first |
| `allow` | runs immediately |

Mark anything that touches the filesystem outside `DataDir`, spawns processes, or hits
the network as dangerous.
