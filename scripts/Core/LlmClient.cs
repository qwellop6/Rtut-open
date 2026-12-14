using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace Rtut.Core;

public class LlmClient
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public class StreamResult
    {
        public string Content = "";
        public string Reasoning = "";
        public List<ToolCall> ToolCalls = new();
    }

    static JsonArray ToApi(List<ChatMessage> msgs, List<JsonObject> tools)
    {
        var arr = new JsonArray();
        foreach (var m in msgs) arr.Add(m.ToJson());
        return arr;
    }

    public static async Task<StreamResult> StreamAsync(AppConfig cfg, List<ChatMessage> messages,
        List<JsonObject> tools, Action<StreamResult> onDelta, string modelOverride = null)
    {
        var body = new JsonObject
        {
            ["model"] = modelOverride ?? cfg.Model,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)m.ToJson()).ToArray()),
            ["stream"] = true,
            ["temperature"] = cfg.Temperature,
            ["max_tokens"] = cfg.MaxTokens
        };
        if (tools != null && tools.Count > 0)
        {
            body["tools"] = new JsonArray(tools.Select(t => (JsonNode)JsonNode.Parse(t.ToJsonString())).ToArray());
            body["tool_choice"] = "auto";
        }

        var req = new HttpRequestMessage(HttpMethod.Post, cfg.BaseUrl)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + cfg.ApiKey);
        req.Headers.TryAddWithoutValidation("Accept", "text/event-stream");

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync();
            throw new Exception($"HTTP {(int)resp.StatusCode}: {err}");
        }

        using var stream = await resp.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var acc = new StreamResult();
        var partialTools = new Dictionary<int, ToolCall>();

        while (!reader.EndOfStream)
        {
            var line = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!line.StartsWith("data:")) continue;
            var payload = line.Substring(5).Trim();
            if (payload == "[DONE]") break;

            JsonNode node;
            try { node = JsonNode.Parse(payload); } catch { continue; }
            var delta = node?["choices"]?[0]?["delta"];
            if (delta == null) continue;

            var rc = delta["reasoning_content"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(rc)) { acc.Reasoning += rc; onDelta?.Invoke(acc); }

            var c = delta["content"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(c)) { acc.Content += c; onDelta?.Invoke(acc); }

            var tcs = delta["tool_calls"]?.AsArray();
            if (tcs != null)
            {
                foreach (var tcNode in tcs)
                {
                    if (tcNode == null) continue;
                    var idx = tcNode["index"]?.GetValue<int>() ?? 0;
                    if (!partialTools.TryGetValue(idx, out var tc))
                    {
                        tc = new ToolCall { Arguments = "" };
                        partialTools[idx] = tc;
                        acc.ToolCalls.Add(tc);
                    }
                    var id = tcNode["id"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(id)) tc.Id = id;
                    var fn = tcNode["function"];
                    var name = fn?["name"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(name)) tc.Name += name;
                    // 先按字符串取值；若模型把 arguments 直接发成对象，就序列化成 JSON 文本
                    string args = null;
                    var an = fn?["arguments"];
                    if (an != null) { args = an is JsonValue ? an.GetValue<string>() : an.ToJsonString(); }
                    if (!string.IsNullOrEmpty(args)) tc.Arguments += args;
                    onDelta?.Invoke(acc);
                }
            }
        }

        // 清理：部分网关会在首帧塞一个空的 {} 前缀，或把 arguments 再包一层 {"arguments": "..."}
        foreach (var tc in acc.ToolCalls)
        {
            var a = (tc.Arguments ?? "").Trim();
            for (int guard = 0; guard < 8; guard++)
            {
                if (a.StartsWith("{}{")) { a = a.Substring(2); continue; }
                if (a == "{}") { break; }
                JsonNode pn;
                try { pn = JsonNode.Parse(a); } catch { break; }
                var inner = pn?["arguments"];
                if (inner == null) break;
                a = inner is JsonValue ? (inner.GetValue<string>() ?? "") : inner.ToJsonString();
            }
            tc.Arguments = a;
        }

        // tool_calls arrive in index order; make sure ids exist
        foreach (var tc in acc.ToolCalls)
        {
            if (string.IsNullOrEmpty(tc.Id)) tc.Id = "call_" + Guid.NewGuid().ToString("N")[..8];
            if (string.IsNullOrWhiteSpace(tc.Arguments)) tc.Arguments = "{}";
        }
        onDelta?.Invoke(acc);
        return acc;
    }
}




