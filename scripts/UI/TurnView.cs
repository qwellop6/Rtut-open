using Godot;

namespace Rtut.UI;

/// <summary>
/// 一轮回复里的「思考 + 工具调用」折叠块。
/// 结构：折叠头（按钮，显示状态）+ 正文（Label，收 reasoning 流式文本和工具调用记录）。
/// 跑的时候自动展开，跑完自动收起，点一下手动切换。
/// 放在 scripts/UI 里单独一个文件，Main 只管往里追加文本，不再碰里面的排版。
/// </summary>
public partial class TurnView : VBoxContainer
{
    readonly Button _head;
    readonly Label _body;
    readonly ulong _t0 = Time.GetTicksMsec();
    bool _expanded = true;
    bool _running = true;
    bool _hasContent;
    int _steps;
    string _phase = "思考中…";

    /// <summary>正文 Label，流式增量直接往它的 Text 上追加。</summary>
    public Label Body => _body;

    /// <summary>块里有没有东西 —— 空块用完直接 QueueFree 掉，别在聊天区留个空壳。</summary>
    public bool HasContent => _hasContent;

    public TurnView()
    {
        AddThemeConstantOverride("separation", 2);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _head = new Button
        {
            Text = "思考中…",
            Flat = true,
            Alignment = HorizontalAlignment.Left,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        _head.AddThemeColorOverride("font_color", NeuTheme.Muted);
        _head.AddThemeFontSizeOverride("font_size", 12);
        _head.Pressed += Toggle;
        AddChild(_head);

        _body = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = true
        };
        _body.AddThemeColorOverride("font_color", NeuTheme.Muted);
        _body.AddThemeFontSizeOverride("font_size", 12);
        AddChild(_body);
    }

    /// <summary>接一段 reasoning 文本。</summary>
    public void AppendReason(string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        _hasContent = true;
        _body.Text += s;
    }

    /// <summary>记一条工具调用（名字 + 结果预览），和 reasoning 排在同一段里。</summary>
    public void AddStep(string toolName, string resultPreview)
    {
        _hasContent = true;
        _steps++;
        var one = (resultPreview ?? "").Replace("\n", " ").Replace("\r", " ").Trim();
        if (one.Length > 90) one = one[..90] + "…";
        var mark = _body.Text.Length > 0 ? "\n" : "";
        _body.Text += $"{mark}▸ [{toolName}] {one}";
        RefreshHead();
    }

    /// <summary>一轮跑完：停表、收起、刷新头文字。</summary>
    public void Finish()
    {
        _running = false;
        SetExpanded(false);
        RefreshHead();
    }

    void Toggle() => SetExpanded(!_expanded);

    void SetExpanded(bool on)
    {
        _expanded = on;
        if (IsInstanceValid(_body)) _body.Visible = on;
        RefreshHead();
    }

    void RefreshHead()
    {
        if (!IsInstanceValid(_head)) return;
        string text;
        if (_running) text = _steps > 0 ? $"{_phase} 第 {_steps} 步" : _phase;
        else
        {
            var secs = (Time.GetTicksMsec() - _t0) / 1000.0;
            text = $"已思考 {secs:0.#} 秒" + (_steps > 0 ? $" · {_steps} 步" : "");
        }
        _head.Text = (_expanded ? "▾ " : "▸ ") + text;
    }
}
