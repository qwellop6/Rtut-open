using System.Text.Json.Nodes;

namespace Rtut.Core;

public class ToolCall
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Arguments { get; set; } = "{}";
}

public class ChatMessage
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = "";
    public string ToolCallId { get; set; }
    public List<ToolCall> ToolCalls { get; set; }
    public string Reasoning { get; set; }

    public JsonObject ToStoreJson()
    {
        var o = new JsonObject { ["role"] = Role, ["content"] = Content ?? "" };
        if (!string.IsNullOrEmpty(ToolCallId)) o["tool_call_id"] = ToolCallId;
        if (!string.IsNullOrEmpty(Reasoning)) o["reasoning"] = Reasoning;
        if (ToolCalls is { Count: > 0 })
        {
            var arr = new JsonArray();
            foreach (var tc in ToolCalls)
                arr.Add(new JsonObject { ["id"] = tc.Id, ["name"] = tc.Name, ["arguments"] = tc.Arguments });
            o["tool_calls"] = arr;
        }
        return o;
    }

    public static ChatMessage FromStoreJson(JsonNode n)
    {
        var m = new ChatMessage(n?["role"]?.GetValue<string>() ?? "user", n?["content"]?.GetValue<string>() ?? "");
        m.ToolCallId = n?["tool_call_id"]?.GetValue<string>();
        m.Reasoning = n?["reasoning"]?.GetValue<string>();
        var arr = n?["tool_calls"]?.AsArray();
        if (arr != null)
        {
            m.ToolCalls = new List<ToolCall>();
            foreach (var tc in arr)
                m.ToolCalls.Add(new ToolCall
                {
                    Id = tc?["id"]?.GetValue<string>() ?? "",
                    Name = tc?["name"]?.GetValue<string>() ?? "",
                    Arguments = tc?["arguments"]?.GetValue<string>() ?? "{}"
                });
        }
        return m;
    }

    public ChatMessage() { }
    public ChatMessage(string role, string content) { Role = role; Content = content; }

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["role"] = Role };
        if (Role == "assistant" && ToolCalls != null && ToolCalls.Count > 0)
        {
            var arr = new JsonArray();
            foreach (var tc in ToolCalls)
            {
                arr.Add(new JsonObject
                {
                    ["id"] = tc.Id,
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = tc.Name, ["arguments"] = tc.Arguments }
                });
            }
            o["content"] = string.IsNullOrEmpty(Content) ? null : Content;
            o["tool_calls"] = arr;
        }
        else if (Role == "tool")
        {
            o["content"] = Content;
            o["tool_call_id"] = ToolCallId ?? "";
        }
        else
        {
            o["content"] = Content;
        }
        return o;
    }
}