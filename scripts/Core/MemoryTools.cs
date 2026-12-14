using System.Text.Json.Nodes;
using Rtut.PluginApi;

namespace Rtut.Core;

/// <summary>Built-in memory tools so the model can write/read its own long-term memory.</summary>
public class RememberTool : ITool
{
    readonly MemoryStore _mem;
    public RememberTool(MemoryStore mem) { _mem = mem; }

    public string Name => "remember";
    public string Description => "Save a long-term fact into memory.json. core=user identity/key agreements (auto-injected); long=other facts (use recall). Same key overwrites.";
    public string ParametersJson => """
    {
      "type": "object",
      "properties": {
        "key": { "type": "string", "description": "Memory key, short and unique, max 40 chars" },
        "value": { "type": "string", "description": "Content to remember" },
        "scope": { "type": "string", "enum": ["core", "long"], "description": "core=key identity/agreements (auto-injected); long=other facts (default)" }
      },
      "required": ["key", "value"]
    }
    """;
    public bool Dangerous => false;

    public string Invoke(string argumentsJson)
    {
        try
        {
            var n = JsonNode.Parse(argumentsJson);
            var key = (n?["key"]?.GetValue<string>() ?? "").Trim();
            var val = n?["value"]?.GetValue<string>() ?? "";
            var scope = (n?["scope"]?.GetValue<string>() ?? "long").Trim().ToLowerInvariant();
            if (key.Length == 0 || val.Length == 0) return "key/value required";
            if (key.Length > 40) key = key[..40];
            _mem.Remember(key, val, scope == "core");
            return $"saved [{scope}] {key}";
        }
        catch (Exception e) { return "error: " + e.Message; }
    }
}

public class RecallTool : ITool
{
    readonly MemoryStore _mem;
    public RecallTool(MemoryStore mem) { _mem = mem; }

    public string Name => "recall";
    public string Description => "Search memory.json by substring on key or value, newest first, up to limit. Empty query returns recent ones.";
    public string ParametersJson => """
    {
      "type": "object",
      "properties": {
        "query": { "type": "string", "description": "Keyword, may be empty" },
        "limit": { "type": "integer", "description": "Max entries, default 5, max 20" }
      }
    }
    """;
    public bool Dangerous => false;

    public string Invoke(string argumentsJson)
    {
        try
        {
            var n = JsonNode.Parse(argumentsJson);
            var q = n?["query"]?.GetValue<string>() ?? "";
            int limit = 5;
            try { limit = n?["limit"]?.GetValue<int>() ?? 5; } catch { }
            limit = Math.Clamp(limit, 1, 20);
            var hits = _mem.Recall(q, limit);
            if (hits.Count == 0) return "(no memory hits)";
            var lines = hits.Select(h => $"- {h.Key}: {h.Value}");
            return string.Join("\n", lines);
        }
        catch (Exception e) { return "error: " + e.Message; }
    }
}