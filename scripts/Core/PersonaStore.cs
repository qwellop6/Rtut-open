using Godot;
namespace Rtut.Core;

public class PersonaSection
{
    public string Title = "";
    public string Body = "";
}

public class PersonaStore
{
    public string Root;
    public string FilePath => System.IO.Path.Combine(Root, "persona.txt");
    string _text = "";
    public List<PersonaSection> Sections = new();

    public PersonaStore(string root) { Root = root; Reload(); }

    public string Text => _text;

    static bool IsHeading(string line)
    {
        var t = line.TrimStart();
        if (t.StartsWith("【")) return true;
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^[一二三四五六七八九十]+、");
        return m.Success;
    }

    void Parse(string text)
    {
        Sections.Clear();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        PersonaSection cur = null;
        var buf = new List<string>();
        foreach (var line in lines)
        {
            if (IsHeading(line))
            {
                if (cur != null) { cur.Body = string.Join("\n", buf).Trim('\n'); Sections.Add(cur); }
                cur = new PersonaSection();
                buf.Clear();
            }
            if (cur == null)
            {
                if (line.Trim().Length == 0) continue;
                cur = new PersonaSection();
            }
            buf.Add(line);
        }
        if (cur != null) { cur.Body = string.Join("\n", buf).Trim('\n'); Sections.Add(cur); }
        foreach (var s in Sections)
        {
            var full = s.Body;
            var idx = full.IndexOf('\n');
            s.Title = (idx < 0 ? full : full[..idx]).Trim();
            s.Body = idx < 0 ? "" : full[(idx + 1)..].Trim('\n');
        }
    }

    public void SetSections(List<PersonaSection> list)
    {
        Sections = list;
        var sb = new System.Text.StringBuilder();
        foreach (var s in list)
        {
            if (!string.IsNullOrWhiteSpace(s.Title)) sb.Append(s.Title.Trim()).Append('\n');
            sb.Append((s.Body ?? "").Trim('\n')).Append("\n\n");
        }
        Save(sb.ToString());
    }

    public void Save(string text)
    {
        _text = text;
        Parse(text);
        try { File.WriteAllText(FilePath, text, new System.Text.UTF8Encoding(false)); }
        catch (Exception e) { GD.PrintErr("persona save: " + e.Message); }
    }

    public void Reload()
    {
        try
        {
            _text = File.Exists(FilePath) ? File.ReadAllText(FilePath) : "";
        }
        catch (Exception e) { GD.PrintErr("persona: " + e.Message); }
        Parse(_text);
    }
}