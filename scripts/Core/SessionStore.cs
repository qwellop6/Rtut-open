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

    public void Save(IEnumerable<ChatMessage> history)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            CurrentFile ??= NewFile();
            var arr = new JsonArray();
            foreach (var m in history) arr.Add(m.ToStoreJson());
            var o = new JsonObject
            {
                ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["messages"] = arr
            };
            File.WriteAllText(CurrentFile, o.ToJsonString(), new UTF8Encoding(false));
        }
        catch { /* session save is best effort */ }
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
        var first = msgs?.FirstOrDefault(m => m.Role == "user")?.Content?.Trim() ?? "";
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
            try
            {
                var node = JsonNode.Parse(File.ReadAllText(f));
                updated = node?["updated"]?.GetValue<string>() ?? File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss");
                msgs = Parse(File.ReadAllText(f));
            }
            catch { }
            list.Add(new SessionInfo(f, TitleOf(msgs), updated, msgs?.Count(m => m.Role != "system") ?? 0));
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