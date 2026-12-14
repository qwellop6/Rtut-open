using Godot;
using System.Text.Json.Nodes;
using Rtut.PluginApi;

namespace Rtut.Core;

public class ToolRegistry
{
    readonly Dictionary<string, ITool> _tools = new();
    public IEnumerable<ITool> All => _tools.Values;

    public void Register(ITool t)
    {
        if (t == null || string.IsNullOrWhiteSpace(t.Name)) return;
        _tools[t.Name] = t;
    }

    public bool Unregister(string name) => _tools.Remove(name);

    public bool Has(string name) => _tools.ContainsKey(name);
    public ITool Get(string name) => _tools.TryGetValue(name, out var t) ? t : null;

    public List<JsonObject> ToApiSchema()
    {
        var list = new List<JsonObject>();
        foreach (var t in _tools.Values)
        {
            JsonNode props;
            try { props = JsonNode.Parse(string.IsNullOrWhiteSpace(t.ParametersJson) ? "{}" : t.ParametersJson); }
            catch { props = new JsonObject(); }
            list.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = t.Name,
                    ["description"] = t.Description ?? "",
                    ["parameters"] = props
                }
            });
        }
        return list;
    }
}

/// <summary>Built-in PowerShell tool. Permission-gated by PermissionGate.</summary>
public class PsTool : ITool
{
    public string Name => "run_powershell";
    public string Description => "Run any command in local Windows PowerShell to get real work done.";
    public string ParametersJson => """
    {
      "type": "object",
      "properties": {
        "command": { "type": "string", "description": "PowerShell command to run, e.g. Get-Process, Get-Date, Get-ChildItem" }
      },
      "required": ["command"]
    }
    """;
    public bool Dangerous => true;

    public Func<string, string> Runner;

    public string Invoke(string argumentsJson)
    {
        string cmd = "";
        try
        {
            var n = JsonNode.Parse(argumentsJson);
            cmd = n?["command"]?.GetValue<string>() ?? "";
        }
        catch { return "bad arguments json"; }
        if (string.IsNullOrWhiteSpace(cmd)) return "empty command";
        return Runner != null ? Runner(cmd) : Run(cmd);
    }

    public static string Run(string cmd)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command " + "-",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            using var p = System.Diagnostics.Process.Start(psi);
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            p.StandardInput.WriteLine("[Console]::OutputEncoding=[System.Text.Encoding]::UTF8");
            p.StandardInput.WriteLine(cmd);
            p.StandardInput.Close();
            if (!p.WaitForExit(60000)) { try { p.Kill(true); } catch { } return "timeout 60s"; }
            var output = o.Result + (e.Result.Length > 0 ? "\n" + e.Result : "");
            if (output.Length > 8000) output = output[..8000] + "\n...(truncated)";
            return string.IsNullOrWhiteSpace(output) ? "(no output)" : output.Trim();
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }
}

/// <summary>Permission gate: safe = never ask, ask = confirm each dangerous call, allow = always.</summary>
public class PermissionGate
{
    public string Mode = "safe"; // safe | ask | allow

    public bool NeedsConfirm(ITool tool) => tool != null && tool.Dangerous && Mode == "ask";
    public bool IsBlocked(ITool tool) => tool != null && tool.Dangerous && Mode == "safe";
}