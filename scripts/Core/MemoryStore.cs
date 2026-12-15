using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rtut.Core;

public class MemoryStore
{
    public string Root;
    public string Path => System.IO.Path.Combine(Root, "memory.json");
    public string BakPath => System.IO.Path.Combine(Root, "memory.json.bak");
    JsonObject _data;

    public MemoryStore(string root) { Root = root; Load(); }

    public void Load()
    {
        // 主文件 → 备份，逐个试；只有能被 IsUsable 认可的才算数
        _data = TryRead(Path) ?? TryRead(BakPath);
        _data ??= new JsonObject
        {
            ["version"] = 1,
            ["core"] = new JsonObject(),
            ["long"] = new JsonObject()
        };
        _data["core"] ??= new JsonObject();
        _data["long"] ??= new JsonObject();
    }

    public void Save()
    {
        try
        {
            // 只在旧文件确实还能解析时才备份，免得被写坏的/空的文件把好备份顶掉
            if (File.Exists(Path) && IsUsable(Path)) File.Copy(Path, BakPath, true);
            // 先写 .tmp 再替换，崩在中途也不会把 memory.json 截成半截
            var json = _data.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            var tmp = Path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(Path)) File.Replace(tmp, Path, null);
            else File.Move(tmp, Path);
        }
        catch (Exception e) { GD.PrintErr("save memory: " + e.Message); }
    }

    static JsonObject TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var txt = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(txt)) return null;
            var o = JsonNode.Parse(txt)?.AsObject();
            if (o == null || o["core"] is not JsonObject || o["long"] is not JsonObject) return null;
            return o;
        }
        catch { return null; }
    }

    static bool IsUsable(string path) => TryRead(path) != null;

    public void Remember(string key, string value, bool core)
    {
        var bucket = (core ? _data["core"] : _data["long"]).AsObject();
        bucket[key] = new JsonObject
        {
            ["value"] = value,
            ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
        Save();
    }

    public List<KeyValuePair<string, string>> Recall(string query, int limit)
    {
        var hits = new List<(DateTime t, string k, string v)>(); 
        foreach (var bucketName in new[] { "core", "long" })
        {
            foreach (var kv in _data[bucketName].AsObject())
            {
                var v = kv.Value?["value"]?.GetValue<string>() ?? "";
                if (string.IsNullOrEmpty(query) || kv.Key.Contains(query) || v.Contains(query))
                {
                    DateTime.TryParse(kv.Value?["updated"]?.GetValue<string>(), out var t);
                    hits.Add((t, kv.Key, v));
                }
            }
        }
        return hits.OrderByDescending(h => h.t).Take(limit).Select(h => new KeyValuePair<string, string>(h.k, h.v)).ToList();
    }

    public string CoreFragment()
    {
        var sb = new System.Text.StringBuilder("Facts remembered from earlier conversations. Use them naturally, never recite them.\n--- long-term memory (core) ---\n");
        foreach (var kv in _data["core"].AsObject())
            sb.AppendLine($"- {kv.Key}: {kv.Value?["value"]}");
        return sb.ToString();
    }
    public record Entry(string Key, string Value, bool Core, string Updated);

    public List<Entry> All()
    {
        var list = new List<Entry>();
        foreach (var bucketName in new[] { "core", "long" })
        {
            foreach (var kv in _data[bucketName].AsObject())
                list.Add(new Entry(kv.Key, kv.Value?["value"]?.GetValue<string>() ?? "",
                    bucketName == "core", kv.Value?["updated"]?.GetValue<string>() ?? ""));
        }
        return list.OrderByDescending(e => e.Updated).ToList();
    }

    public bool Forget(string key, bool core)
    {
        var bucket = _data[core ? "core" : "long"].AsObject();
        if (!bucket.Remove(key)) return false;
        Save();
        return true;
    }

    /// <summary>Edit a fact in place or move it between core / long.</summary>
    public bool Update(string oldKey, bool oldCore, string newKey, string newValue, bool newCore)
    {
        var from = _data[oldCore ? "core" : "long"].AsObject();
        if (!from.ContainsKey(oldKey)) return false;
        var stamp = from[oldKey]?["updated"]?.GetValue<string>() ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        from.Remove(oldKey);
        var to = _data[newCore ? "core" : "long"].AsObject();
        to[newKey] = new JsonObject { ["value"] = newValue, ["updated"] = stamp };
        Save();
        return true;
    }

    public int Clear(bool onlyLong)
    {
        var n = 0;
        foreach (var name in onlyLong ? new[] { "long" } : new[] { "core", "long" })
        {
            var b = _data[name].AsObject();
            n += b.Count;
            b.Clear();
        }
        Save();
        return n;
    }

    public string LongFragment(int limit = 12)
    {
        // 只要 long 桶：Recall("") 会把 core 也混进来，拼出来就重复了
        var hits = _data["long"].AsObject()
            .Select(kv =>
            {
                DateTime.TryParse(kv.Value?["updated"]?.GetValue<string>(), out var t);
                return (t, k: kv.Key, v: kv.Value?["value"]?.GetValue<string>() ?? "");
            })
            .OrderByDescending(h => h.t)
            .Take(limit)
            .Select(h => new KeyValuePair<string, string>(h.k, h.v))
            .ToList();
        if (hits.Count == 0) return "";
        var sb = new System.Text.StringBuilder("--- long-term memory (long) ---\n");
        foreach (var kv in hits) sb.AppendLine($"- {kv.Key}: {kv.Value}");
        return sb.ToString();
    }
}





