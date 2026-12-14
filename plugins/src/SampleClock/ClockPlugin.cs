using System.Text.Json.Nodes;
using Rtut.PluginApi;

namespace SampleClock;

public class ClockPlugin : IPlugin
{
    public string Name => "SampleClock";

    public void Initialize(IPluginContext ctx)
    {
        ctx.Log("SampleClock loaded, data dir = " + ctx.DataDir);
        ctx.RegisterTool(new TimeTool());
        ctx.RegisterTool(new NoteTool(ctx.DataDir));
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

public class NoteTool : ITool
{
    readonly string _dir;
    public NoteTool(string dir) { _dir = dir; }
    public string Name => "append_note";
    public string Description => "Append a line of text to the local notes file.";
    public string ParametersJson => """
    {"type":"object","properties":{"text":{"type":"string","description":"text to append"}},"required":["text"]}
    """;
    public bool Dangerous => false;

    public string Invoke(string argumentsJson)
    {
        try
        {
            var text = JsonNode.Parse(argumentsJson)?["text"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(text)) return "empty text";
            var f = Path.Combine(_dir, "notes.txt");
            File.AppendAllText(f, DateTime.Now.ToString("HH:mm:ss") + "  " + text + Environment.NewLine);
            return "ok, appended to " + f;
        }
        catch (Exception e) { return "error: " + e.Message; }
    }
}