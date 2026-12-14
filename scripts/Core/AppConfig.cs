using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rtut.Core;

public class AppConfig
{
    public string ApiKey = "";
    public string BaseUrl = "https://api.deepseek.com/chat/completions";
    public string Model = "deepseek-chat";
    public string ReasonerModel = "deepseek-reasoner";
    public double Temperature = 1.1;
    public int MaxTokens = 2048;
    public int HistoryTrim = 40;
    public string Permission = "safe";   // safe | ask | allow
    public string Workspace = "";
    public bool ToolCallLimitEnabled = false;   // 是否限制单次对话工具调用次数
    public int MaxToolCalls = 8;                // 上限次数
    public int HardRoundLimit = 100;            // 不设上限时的硬上限，到点强制汇报

    static string PathOf(string root) => System.IO.Path.Combine(root, "config", "app.json");

    public static AppConfig Load(string root)
    {
        var c = new AppConfig();
        var p = PathOf(root);
        if (!File.Exists(p))
        {
            c.Workspace = root;
            c.Save(root);
            return c;
        }
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(p));
            c.ApiKey = node["apiKey"]?.GetValue<string>() ?? "";
            c.BaseUrl = node["baseUrl"]?.GetValue<string>() ?? c.BaseUrl;
            c.Model = node["model"]?.GetValue<string>() ?? c.Model;
            c.ReasonerModel = node["reasonerModel"]?.GetValue<string>() ?? c.ReasonerModel;
            c.Temperature = node["temperature"]?.GetValue<double>() ?? c.Temperature;
            c.MaxTokens = node["maxTokens"]?.GetValue<int>() ?? c.MaxTokens;
            c.HistoryTrim = node["historyTrim"]?.GetValue<int>() ?? c.HistoryTrim;
            c.Permission = node["permission"]?.GetValue<string>() ?? c.Permission;
            c.Workspace = node["workspace"]?.GetValue<string>() ?? root;
            c.ToolCallLimitEnabled = node["toolCallLimitEnabled"]?.GetValue<bool>() ?? false;
            c.MaxToolCalls = node["maxToolCalls"]?.GetValue<int>() ?? 8;
        c.HardRoundLimit = node["hardRoundLimit"]?.GetValue<int>() ?? 100;
        }
        catch { /* keep defaults */ }
        if (string.IsNullOrWhiteSpace(c.ApiKey))
            c.ApiKey = System.Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY") ?? "";
        return c;
    }

    public void Save(string root)
    {
        var dir = System.IO.Path.Combine(root, "config");
        Directory.CreateDirectory(dir);
        var o = new JsonObject
        {
            ["apiKey"] = ApiKey,
            ["baseUrl"] = BaseUrl,
            ["model"] = Model,
            ["reasonerModel"] = ReasonerModel,
            ["temperature"] = Temperature,
            ["maxTokens"] = MaxTokens,
            ["historyTrim"] = HistoryTrim,
            ["permission"] = Permission,
            ["workspace"] = Workspace,
            ["toolCallLimitEnabled"] = ToolCallLimitEnabled,
            ["maxToolCalls"] = MaxToolCalls,
        ["hardRoundLimit"] = HardRoundLimit
        };
        File.WriteAllText(PathOf(root), o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}