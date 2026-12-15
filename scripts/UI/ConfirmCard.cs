using Godot;

namespace Rtut.UI;

/// <summary>
/// 授权卡片：贴在输入框上方的圆角小卡，问「允许调用 xxx 吗」。
/// 代替系统那个灰扑扑的 ConfirmationDialog —— 那样会抢焦点、样式也跟主界面格格不入。
/// 用法：var ok = await new ConfirmCard().AskAsync(host, 名字, 参数原文);
/// host 是卡片要插进去的父节点（Main 传输入框上面那个容器）。
/// </summary>
public partial class ConfirmCard : PanelContainer
{
    TaskCompletionSource<bool> _tcs;

    /// <summary>弹出卡片并等用户点。返回 true=允许 false=拒绝。</summary>
    public async Task<bool> AskAsync(Control host, string toolName, string args)
    {
        _tcs = new TaskCompletionSource<bool>();

        MouseFilter = MouseFilterEnum.Stop;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeStyleboxOverride("panel", NeuTheme.Soft(14, 10));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);

        var title = new Label { Text = $"允许调用 {toolName} 吗？", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        title.AddThemeColorOverride("font_color", NeuTheme.Ink);
        title.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(title);

        // 详情默认收起：原始命令可能很长，别一上来就糊一屏
        var detail = new Label
        {
            Text = args ?? "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false
        };
        detail.AddThemeColorOverride("font_color", NeuTheme.Muted);
        detail.AddThemeFontSizeOverride("font_size", 12);
        col.AddChild(detail);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        col.AddChild(row);

        var toggle = new Button { Text = "▸ 查看详情", Flat = true, MouseDefaultCursorShape = CursorShape.PointingHand };
        toggle.AddThemeColorOverride("font_color", NeuTheme.Muted);
        toggle.AddThemeFontSizeOverride("font_size", 12);
        var opened = false;
        toggle.Pressed += () =>
        {
            opened = !opened;
            detail.Visible = opened;
            toggle.Text = (opened ? "▾ " : "▸ ") + "查看详情";
        };
        row.AddChild(toggle);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(spacer);

        var deny = new Button { Text = "拒绝", CustomMinimumSize = new Vector2(72, 30) };
        deny.Pressed += () => Close(false);
        row.AddChild(deny);

        var allow = new Button { Text = "允许", CustomMinimumSize = new Vector2(72, 30) };
        allow.Pressed += () => Close(true);
        row.AddChild(allow);

        host.AddChild(this);
        host.MoveChild(this, host.GetChildCount() - 1);   // 贴在最下面（输入框正上方）

        var ok = await _tcs.Task;
        // Cancel() 里可能已经把自己收掉了，别对着野节点再 QueueFree 一次
        if (IsInstanceValid(this) && !IsQueuedForDeletion()) QueueFree();
        return ok;
    }

    /// <summary>外部打断（切会话/关窗）时调用，当作拒绝处理。</summary>
    public void Cancel()
    {
        _tcs?.TrySetResult(false);
        // 外部打断时不会走到 AskAsync 的 QueueFree，卡片会挂在输入框上方不走，这里自己收掉
        if (IsInstanceValid(this) && !IsQueuedForDeletion()) QueueFree();
    }

    void Close(bool allow) => _tcs?.TrySetResult(allow);
}


