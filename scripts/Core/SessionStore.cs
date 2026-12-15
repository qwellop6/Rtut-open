using System.Text;
using System.Text.Json.Nodes;

namespace Rtut.Core;

public record SessionInfo(string File, string Title, string Updated, int Count);

/// <summary>Multi-session store: one json file per chat under sessions/, plus an index of titles.</summary>
public class SessionStore
{
    public string Dir { get; }
    public string CurrentFile { get; private set; }

    public SessionStore(string root) => Dir = System.IO.Path.Combine(root, "sessions");

    string NewFile() => System.IO.Path.Combine(Dir, $"chat_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json");

    public void NewSession()
    {
        Directory.CreateDirectory(Dir);
        CurrentFile = NewFile();
    }

    public void UseFile(string file)
    {
        CurrentFile = string.IsNullOrWhiteSpace(file) ? NewFile() : file;
    }

    /// <summary>
    /// 落盘。title 传 null 就保留原来的标题；file 传 null 就写当前会话。
    /// （一轮跑着的时候用户可能已经切走，所以要用 file 显式指定目标，别写串档。）
    /// </summary>
    public void Save(IEnumerable<ChatMessage> history, string title = null, string file = null)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var target = file ?? CurrentFile ?? (CurrentFile = NewFile());
            var arr = new JsonArray();
            foreach (var m in history) arr.Add(m.ToStoreJson());
            var o = new JsonObject
            {
                ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["title"] = title ?? TitleCache(target) ?? "",
                ["messages"] = arr
            };
            File.WriteAllText(target, o.ToJsonString(), new UTF8Encoding(false));
            if (!string.IsNullOrWhiteSpace(title)) _titles[target] = title;
        }
        catch { /* session save is best effort */ }
    }

    /// <summary>内存里的标题缓存：写盘时不想丢已有标题，又不想每次读文件。</summary>
    readonly Dictionary<string, string> _titles = new();
    string TitleCache(string file) => _titles.TryGetValue(file, out var t) ? t : null;
    /// <summary>读某场会话的标题（内存缓存优先）。没有就返回空串。</summary>
    public string GetTitle(string file = null)
    {
        var f = file ?? CurrentFile;
        if (string.IsNullOrWhiteSpace(f)) return "";
        if (_titles.TryGetValue(f, out var t) && !string.IsNullOrWhiteSpace(t)) return t;
        try
        {
            if (!File.Exists(f)) return "";
            var node = JsonNode.Parse(File.ReadAllText(f));
            var s = node?["title"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrWhiteSpace(s)) _titles[f] = s;
            return s;
        }
        catch { return ""; }
    }

    /// <summary>只改标题字段，不动消息体（AI 起完标题回来时用）。</summary>
    public void SetTitle(string file, string title)
    {
        if (string.IsNullOrWhiteSpace(file) || string.IsNullOrWhiteSpace(title)) return;
        _titles[file] = title;
        try
        {
            if (!File.Exists(file)) return;
            var node = JsonNode.Parse(File.ReadAllText(file))?.AsObject();
            if (node == null) return;
            node["title"] = title;
            File.WriteAllText(file, node.ToJsonString(), new UTF8Encoding(false));
        }
        catch { }
    }

    public List<ChatMessage> Load(string file = null)
    {
        var path = file ?? CurrentFile ?? System.IO.Path.Combine(Dir, "last.json");
        if (!File.Exists(path)) return null;
        return Parse(File.ReadAllText(path));
    }

    static List<ChatMessage> Parse(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            var arr = node?["messages"]?.AsArray();
            if (arr == null) return null;
            var list = new List<ChatMessage>();
            foreach (var n in arr) list.Add(ChatMessage.FromStoreJson(n));
            return list;
        }
        catch { return null; }
    }

    public string TitleOf(IReadOnlyList<ChatMessage> msgs)
    {
        var first = msgs?.FirstOrDefault(m => m.Role == "user" && !(m.Content ?? "").StartsWith("["))?.Content?.Trim() ?? "";
        if (first.Length == 0) return "空对话";
        first = first.Replace("\n", " ").Replace("\r", " ");
        return first.Length > 22 ? first[..22] + "…" : first;
    }

    public List<SessionInfo> List()
    {
        var list = new List<SessionInfo>();
        if (!Directory.Exists(Dir)) return list;
        foreach (var f in Directory.GetFiles(Dir, "*.json"))
        {
            List<ChatMessage> msgs = null;
            string updated = "";
            string title = "";
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(f));
                updated = node?["updated"]?.GetValue<string>() ?? File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss");
                title = node?["title"]?.GetValue<string>() ?? "";   // 有 AI 标题就用它，没有才退回首句截断
                msgs = Parse(File.ReadAllText(f));
            }
            catch { }
            if (string.IsNullOrWhiteSpace(title)) title = TitleOf(msgs);
            list.Add(new SessionInfo(f, title, updated, msgs?.Count(m => m.Role != "system") ?? 0));
        }
        return list.OrderByDescending(s => s.Updated).ToList();
    }
    public bool Delete(string file)
    {
        try
        {
            if (!File.Exists(file)) return false;
            File.Delete(file);
            if (file == CurrentFile) CurrentFile = null;
            return true;
        }
        catch { return false; }
    }
}

