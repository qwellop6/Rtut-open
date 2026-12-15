using System.Text.Json.Nodes;

namespace Rtut.Core;

/// <summary>
/// 让模型给会话起标题。走的是同一个 chat-completions 端点，但用独立的小请求
/// （温度 0.2、max_tokens 小、不带工具），不复用主对话，避免污染 _history。
/// </summary>
public static class ChatTitle
{
    /// <summary>标题最长字数（中文按字算，超了截断）。</summary>
    public const int MaxLen = 14;

    /// <summary>
    /// 生成标题。失败一律返回 null，调用方回退到首句截断。
    /// </summary>
    /// <param name="cfg">配置（端点/key）。</param>
    /// <param name="userText">用户第一条消息。</param>
    /// <param name="assistantText">助手的第一段回复（可为空）。</param>
    public static async Task<string> GenerateAsync(AppConfig cfg, string userText, string assistantText = "")
    {
        if (cfg == null || string.IsNullOrWhiteSpace(cfg.ApiKey)) return null;
        if (string.IsNullOrWhiteSpace(userText)) return null;
        try
        {
            var body = new JsonObject
            {
                ["model"] = cfg.Model,
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = "你负责给对话起标题。只输出标题，6 到 12 个字的中文短语，不要引号、不要句号、不要解释。" },
                    new JsonObject { ["role"] = "user", ["content"] = Clip(userText, 300) + (string.IsNullOrWhiteSpace(assistantText) ? "" : "\n\n助手开头：" + Clip(assistantText, 300)) }
                },
                ["temperature"] = 0.2,
                ["max_tokens"] = 24,
                ["stream"] = false
            };
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, cfg.BaseUrl)
            {
                Content = new System.Net.Http.StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json")
            };
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + cfg.ApiKey);
            using var resp = await http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            var txt = await resp.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(txt);
            var raw = node?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
            return Clean(raw);
        }
        catch { return null; }
    }

    /// <summary>去掉引号/换行并截断，保证能直接塞进列表。</summary>
    public static string Clean(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        s = s.Replace("\r", "").Replace("\n", "");
        s = s.Trim('"', '\'', '“', '”', '‘', '’', '。', '，', ',', '.', ' ');
        if (s.Length == 0) return null;
        // 有些模型会带「标题：」前缀，剥掉
        foreach (var prefix in new[] { "标题：", "标题:", "Title:", "title:" })
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { s = s[prefix.Length..].Trim(); break; }
        if (s.Length > MaxLen) s = s[..MaxLen];
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    static string Clip(string s, int n) => s.Length > n ? s[..n] : s;
}
