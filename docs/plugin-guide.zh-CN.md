[English](plugin-guide.md) | 简体中文

# 插件指南

助手除了聊天之外的所有能力都来自 `ITool`。工具由插件注册，插件就是普通的 `.NET 8` 类库。

## 1. 契约

`PluginApi/Splice.cs`（命名空间 `Rtut.PluginApi`）：

```csharp
public interface IPlugin
{
    string Name { get; }
    void Initialize(IPluginContext ctx);
}

public interface IPluginContext
{
    string DataDir { get; }              // 每个插件可写的目录
    void Log(string message);            // 写进宿主日志
    void RegisterTool(ITool tool);
}

public interface ITool
{
    string Name { get; }                 // 模型调用时用的名字
    string Description { get; }          // 模型靠它决定要不要用
    string ParametersJson { get; }       // 参数的 JSON Schema
    bool Dangerous { get; }              // 受权限模式管控
    string Invoke(string argumentsJson); // 永远返回字符串
}
```

## 2. 最小插件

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

## 3. 工程文件

三处是关键：

```xml
<AssemblyName>MyPlugin</AssemblyName>
<EnableDynamicLoading>true</EnableDynamicLoading>

<ProjectReference Include="..\..\..\PluginApi\Rtut.PluginApi.csproj">
  <Private>false</Private>
  <ExcludeAssets>runtime</ExcludeAssets>
</ProjectReference>
```

`<Private>false</Private>` 保证契约 DLL 不会被复制到你的输出目录 —— 宿主会把它解析到自己那一份，永远不会有第二个。

## 4. 编译与安装

```powershell
dotnet build plugins\src\MyPlugin\MyPlugin.csproj -c Release
# 把 MyPlugin.dll 拷到 plugins\MyPlugin\
```

加载器期望的布局：

```text
plugins/
├─ SampleClock/SampleClock.dll
└─ MyPlugin/MyPlugin.dll
```

编译出来的 `.dll` 已被 git 忽略（`plugins/*/*.dll`）。

## 5. 加载模型

每个插件目录一个可回收的 `AssemblyLoadContext`。也就是说 `A/MyPlugin.Native.dll` 和 `B/MyPlugin.Native.dll` 不会互相冲突，而且插件移除后是真的能卸载掉，不会永久泄漏。

`Initialize` 里抛异常只会让那一个插件失败，宿主照常运行。

## 6. 参数

`Invoke` 收到的是模型产出的原始 JSON，要防御性地解析：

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

出错时返回 `error: ...` 而不是抛异常 —— 让异常逃出去只会变成一句模型看不懂的失败信息。

## 7. 危险工具

`Dangerous => true` 意味着：

| `permission` | 行为 |
| --- | --- |
| `safe` | 直接拦下，并告诉模型被拒了 |
| `ask` | 宿主先弹确认 |
| `allow` | 立即执行 |

凡是会读写 `DataDir` 之外的路径、起进程、或者联网的工具，都标成危险。
