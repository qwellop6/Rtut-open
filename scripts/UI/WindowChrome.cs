using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rtut.UI;

/// <summary>Frameless window chrome: native drag / resize, DWM rounded corners and caption buttons.</summary>
public static class WindowChrome
{
    public const int TitleHeight = 38;
    const int Radius = 8;   // matches Win11 DWMWCP_ROUND curvature

    static RoundBackdrop _backdrop;
    public static int BackdropRadius => _backdrop?.Radius ?? -1;

    // ---- Win32 / DWM: rounded corners ----
    const int DwmwaWindowCornerPreference = 33;
    const int DwmcpRound = 2;
    const int DwmcpDoNotRound = 1;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    // ---- Win32: 解除原生最大化状态 ----
    const int SW_RESTORE = 9;
    const int SW_MAXIMIZE = 3;

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd, int cmd);

    /// <summary>真窗口矩形（含系统最大化时多出的那圈边框）。</summary>
    static bool TryGetWindowSize(Window win, out Vector2I size)
    {
        size = default;
        try
        {
            var h = NativeHandle(win);
            if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return false;
            size = new Vector2I(r.R - r.L, r.B - r.T);
            return size.X > 0 && size.Y > 0;
        }
        catch { return false; }
    }
    static IntPtr NativeHandle(Window win)
    {
        try
        {
            return unchecked((IntPtr)(long)DisplayServer.WindowGetNativeHandle(
                DisplayServer.HandleType.WindowHandle, win.GetWindowId()));
        }
        catch { return IntPtr.Zero; }
    }

    static void ApplyRoundCorners(Window win)
    {
        if (OS.GetName() != "Windows") return;
        try
        {
            var id = unchecked((IntPtr)(long)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, win.GetWindowId()));
            if (id == IntPtr.Zero) return;
            var pref = IsMaximized ? DwmcpDoNotRound : DwmcpRound;
            DwmSetWindowAttribute(id, DwmwaWindowCornerPreference, ref pref, sizeof(int));
        }
        catch (Exception e)
        {
            GD.PrintErr("[chrome] dwm: " + e.Message);
        }
    }

    public static void Install(Control host, Window win)
    {
        ApplyRoundCorners(win);

        _backdrop = new RoundBackdrop(Radius) { ZIndex = -10 };
        host.AddChild(_backdrop);

        var bar = new TitleBar(win) { ZIndex = 100 };
        bar.SetAnchorsPreset(Control.LayoutPreset.TopWide, true);
        bar.OffsetBottom = TitleHeight;
        host.AddChild(bar);

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 101 };
        row.AnchorLeft = 1;
        row.AnchorRight = 1;
        row.OffsetLeft = -104;
        row.OffsetRight = -14;
        row.OffsetTop = 7;
        row.OffsetBottom = TitleHeight - 5;
        host.AddChild(row);

        row.AddChild(Caption("minus", "最小化", null, w => w.Mode = Window.ModeEnum.Minimized));
        var maxBtn = Caption("square", "最大化", null, w => { });
        maxBtn.Pressed += () => ToggleMaximize(win, maxBtn);
        MaxButton = maxBtn;
        row.AddChild(maxBtn);
        win.SizeChanged += () => SyncMaxIcon(win, maxBtn);
        row.AddChild(Caption("x", "关闭", NeuTheme.Warn, CloseApp));

        Grip(host, win, 0, 1, 0, 0, 5, -5, 0, 5, 5, DisplayServer.WindowResizeEdge.Top);            // top
        Grip(host, win, 0, 1, 1, 1, 5, -5, -5, 0, 5, DisplayServer.WindowResizeEdge.Bottom);         // bottom
        Grip(host, win, 0, 0, 0, 1, 0, 5, 5, -5, 5, DisplayServer.WindowResizeEdge.Left);           // left
        Grip(host, win, 1, 1, 0, 1, -5, 0, 5, -5, 5, DisplayServer.WindowResizeEdge.Right);         // right
        Grip(host, win, 0, 0, 0, 0, 0, 14, 0, 14, 12, DisplayServer.WindowResizeEdge.TopLeft);      // tl
        Grip(host, win, 1, 1, 0, 0, -14, 0, 0, 14, 12, DisplayServer.WindowResizeEdge.TopRight);    // tr
        Grip(host, win, 0, 0, 1, 1, 0, 14, -14, 0, 12, DisplayServer.WindowResizeEdge.BottomLeft);  // bl
        Grip(host, win, 1, 1, 1, 1, -14, 0, -14, 0, 12, DisplayServer.WindowResizeEdge.BottomRight); // br
        win.SizeChanged += () => SyncCornerToSize(win);
    }

    /// <summary>Maximize / restore, remembering the pre-maximized size so restore is exact.</summary>
    /// <summary>最大化的自管状态（边框窗口在 Windows 上靠 Godot 的 Mode 恢复不了尺寸）</summary>
    public static bool IsMaximized { get; private set; }

    /// <summary>Maximize / restore, remembering the pre-maximized size so restore is exact.</summary>
    public static void ToggleMaximize(Window win, Button btn)
    {
        if (IsMaximized)
        {
            IsMaximized = false;
            // 先把原生窗口从 WS_MAXIMIZE 里摘出来，不然外面还留着全屏的框，只填满左上角
            if (OS.GetName() == "Windows") ShowWindow(NativeHandle(win), SW_RESTORE);
            if (_backdrop != null) _backdrop.Radius = Radius;
            ApplyRoundCorners(win);
            if (_hasRestore)
            {
                win.Position = _restorePos;
                win.Size = _restoreSize.Max(win.MinSize);
            }
        }
        else
        {
            _restoreSize = win.Size;
            _restorePos = win.Position;
            _hasRestore = true;
            int screen = (int)DisplayServer.ScreenOfMainWindow;
            var usable = DisplayServer.ScreenGetUsableRect(screen);
            if (usable.Size.X < 200 || usable.Size.Y < 200)
                usable = new Rect2I(DisplayServer.ScreenGetPosition(screen), DisplayServer.ScreenGetSize(screen));
            IsMaximized = true;
            win.Position = usable.Position;
            win.Size = usable.Size;
            if (OS.GetName() == "Windows")
            {
                ShowWindow(NativeHandle(win), SW_MAXIMIZE);
                // 原生最大化时系统会多挂一圈不可见边框(WS_THICKFRAME)，真窗口比 usable 高 2px；
                // Godot 只按 usable 算画布 -> 底部露一条黑缝。跟着真矩形补齐尺寸。
                if (TryGetWindowSize(win, out var native))
                {
                    if (win.Position != usable.Position) win.Position = usable.Position;
                    if (win.Size != native) win.Size = native;
                }
            }
            if (_backdrop != null) _backdrop.Radius = 0;
            ApplyRoundCorners(win);
        }
        btn.Icon = NavIcons.Get(IsMaximized ? "copy" : "square");
    }
    /// <summary>窗口被系统（贴边/拖到顶/Win+↑）改变时同步圆角，只看尺寸是否铺满可用区。</summary>
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
    const int DwmwaExtendedFrameBounds = 9;
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    /// <summary>调试用：真窗口矩形 vs Godot 认为的尺寸。</summary>
    public static string NativeRectInfo(Window win)
    {
        var h = NativeHandle(win);
        if (h == IntPtr.Zero) return "no-handle";
        GetWindowRect(h, out var wr);
        GetClientRect(h, out var cr);
        var dwe = DwmGetWindowAttribute(h, DwmwaExtendedFrameBounds, out var dr, Marshal.SizeOf<RECT>());
        int style = GetWindowLong(h, -16);
        return $"win=[{wr.L},{wr.T},{wr.R},{wr.B}] {wr.R - wr.L}x{wr.B - wr.T} client={cr.R - cr.L}x{cr.B - cr.T} " +
               $"dwm={(dwe == 0 ? $"[{dr.L},{dr.T},{dr.R},{dr.B}]" : "err")} parent={GetParent(h)} style=0x{style:X8}";
    }
    public static void SyncCornerToSize(Window win)
    {
        if (_backdrop == null) return;
        int screen = (int)DisplayServer.ScreenOfMainWindow;
        var usable = DisplayServer.ScreenGetUsableRect(screen);
        bool full = usable.Size.X > 200 && usable.Size.Y > 200 && win.Size.X >= usable.Size.X - 2 && win.Size.Y >= usable.Size.Y - 2;
        _backdrop.Radius = full ? 0 : Radius;
        ApplyRoundCorners(win);
        // 系统改边框后 DWM 会自己把圆角偏好重置一遍，过一帧再压一次
        var tree = win.GetTree();
        if (tree != null)
        {
            var w = win;
            tree.CreateTimer(0.15).Timeout += () => ApplyRoundCorners(w);
        }
    }
    /// <summary>圆角下拉/菜单：透明底 + 给阴影留出 expand margin，不然阴影会被弹窗边缘切掉。</summary>
    public static void StylePopup(PopupMenu pm)
    {
        if (pm == null) return;
        pm.Transparent = true;
        pm.TransparentBg = true;
        // 弹窗本体没地方给阴影留白，阴影只会被裁成方角 —— 直接不要阴影，靠透明窗口露出圆角
        var sb = NeuTheme.Popup(12, 9);
        sb.ShadowSize = 0;
        sb.ShadowOffset = Vector2.Zero;
        pm.AddThemeStyleboxOverride("panel", sb);
        pm.AddThemeStyleboxOverride("hover", NeuTheme.Box(NeuTheme.Accent, 8, 6));
        pm.AddThemeColorOverride("font_hover_color", NeuTheme.Light);
        pm.AddThemeColorOverride("font_color", NeuTheme.Ink);
        pm.AddThemeFontSizeOverride("font_size", 14);
        pm.AddThemeConstantOverride("v_separation", 6);
    }
    public static Button MaxButton;

    static void SyncMaxIcon(Window win, Button btn)
    {
        var want = NavIcons.Get(IsMaximized ? "copy" : "square");
        if (want != null && btn.Icon != want) btn.Icon = want;
    }
    static Vector2I _restoreSize, _restorePos;
    static bool _hasRestore;

    // Custom caption button: broadcast the close request, then really quit.
    // (Godot only auto-quits when the *engine* receives the WM close event.)
    static void CloseApp(Window w)
    {
        w.PropagateNotification((int)Node.NotificationWMCloseRequest);
        w.GetTree().Quit();
    }
    static Button Caption(string icon, string tip, Color? danger, Action<Window> act)
    {
        var b = new Button
        {
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = tip,
            CustomMinimumSize = new Vector2(26, 24),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        var tex = NavIcons.Get(icon);
        if (tex != null) { b.Icon = tex; b.ExpandIcon = true; b.AddThemeConstantOverride("icon_max_width", 13); }
        else { b.Text = tip switch { "关闭" => "✕", "最大化" => "▢", _ => "—" }; }

        b.AddThemeStyleboxOverride("normal", NeuTheme.Flat(8, 4));
        var hover = NeuTheme.Box(danger ?? NeuTheme.Dark.Lightened(0.28f), 8, 4);
        var press = NeuTheme.Box(danger ?? NeuTheme.Dark, 8, 4);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", press);
        b.AddThemeStyleboxOverride("focus", NeuTheme.Flat(8, 4));
        var idle = NavIcons.Get(icon) != null ? NeuTheme.Paper : NeuTheme.Ink;
        b.AddThemeColorOverride("icon_normal_color", idle);
        b.AddThemeColorOverride("icon_hover_color", danger.HasValue ? Colors.White : NeuTheme.Ink);
        b.AddThemeColorOverride("icon_pressed_color", danger.HasValue ? Colors.White : NeuTheme.Ink);
        b.AddThemeColorOverride("font_color", idle);
        b.AddThemeColorOverride("font_hover_color", danger.HasValue ? Colors.White : NeuTheme.Ink);
        b.AddThemeColorOverride("font_pressed_color", danger.HasValue ? Colors.White : NeuTheme.Ink);
        b.Pressed += () => act(b.GetWindow());
        return b;
    }

    static void Grip(Control host, Window win, float al, float ar, float at, float ab,
        float ol, float or2, float ot, float ob, int size, DisplayServer.WindowResizeEdge edge)
    {
        var g = new ResizeGrip(win, edge, al, ar, at, ab) { ZIndex = 200 };
        host.AddChild(g);
        g.AnchorLeft = al;
        g.AnchorRight = ar;
        g.AnchorTop = at;
        g.AnchorBottom = ab;
        g.OffsetLeft = ol;
        g.OffsetRight = or2;
        g.OffsetTop = ot;
        g.OffsetBottom = ob;
        g.CustomMinimumSize = new Vector2(size, size);
    }
}

/// <summary>Rounded app backdrop, so the frameless window has no square corners of its own.</summary>
public partial class RoundBackdrop : Control
{
    int _radius;
    public int Radius
    {
        get => _radius;
        set { if (_radius == value) return; _radius = value; QueueRedraw(); }
    }

    public RoundBackdrop(int radius)
    {
        _radius = radius;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect, true);
    }

    public override void _Draw()
    {
        var sb = new StyleBoxFlat { BgColor = NeuTheme.Base };
        sb.SetCornerRadiusAll(_radius);
        DrawStyleBox(sb, new Rect2(Vector2.Zero, Size));
    }
}

/// <summary>Title bar: drags the frameless window manually, double click toggles maximize.</summary>
public partial class TitleBar : Control
{
    readonly Window _win;
    bool _dragging;
    Vector2I _grab;

    public TitleBar(Window win)
    {
        _win = win;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Drag;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (!mb.Pressed)
            {
                _dragging = false;
                return;
            }
            if (mb.DoubleClick)
            {
                WindowChrome.ToggleMaximize(_win, WindowChrome.MaxButton!);
                AcceptEvent();
                return;
            }
            if (WindowChrome.IsMaximized) return;
            _grab = DisplayServer.MouseGetPosition() - _win.Position;
            GD.Print("[drag] start grab=" + _grab + " winPos=" + _win.Position + " mouse=" + DisplayServer.MouseGetPosition());
            _dragging = true;
            AcceptEvent();
            return;
        }


    }

    public override void _Process(double delta)
    {
        if (!_dragging) return;
        if (!Input.IsMouseButtonPressed(MouseButton.Left)) { _dragging = false; GD.Print("[drag] end at " + _win.Position); return; }
        _win.Position = DisplayServer.MouseGetPosition() - _grab;
    }
}
/// <summary>Invisible corner/edge grabber that asks the OS to start a resize.</summary>
public partial class ResizeGrip : Control
{
    readonly Window _win;
    readonly DisplayServer.WindowResizeEdge _edge;

    public ResizeGrip(Window win, DisplayServer.WindowResizeEdge edge, float al, float ar, float at, float ab)
    {
        _win = win;
        _edge = edge;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Move;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mb || mb.ButtonIndex != MouseButton.Left || !mb.Pressed) return;
        if (WindowChrome.IsMaximized) return;
        DisplayServer.WindowStartResize(_edge, _win.GetWindowId());
        AcceptEvent();
    }
}
