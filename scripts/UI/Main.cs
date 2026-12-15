using System.Collections.Concurrent;
using System.Text;
using Godot;
using Rtut.Core;

namespace Rtut.UI;

public partial class Main : Control
{
    AppConfig _cfg;
    MemoryStore _mem;
    PersonaStore _persona;
    ToolRegistry _tools = new();
    PermissionGate _gate = new();
    PluginLoader _loader;
    SessionStore _session;

    string _root;
    VBoxContainer _log;
    MarginContainer _margin;
    PanelContainer _side;
    bool _refitting;
    ScrollContainer _scroll;
    TextEdit _input;
    Button _send;
    OptionButton _modelPick;
    OptionButton _permPick;
    Label _status;
    Label _sessTitle;
    VBoxContainer _sessList;
    bool _busy;
    Splash _splash;

    readonly List<ChatMessage> _history = new();
    readonly ConcurrentQueue<string> _deltas = new();
    readonly ConcurrentQueue<string> _reasonDeltas = new();
    Label _streamLabel;
    Label _reasonLabel;
    HBoxContainer _turnBar;
    TaskCompletionSource<int> _turnChoice;   // 0=结束 1=继续
    int _toolCallsThisTurn;
    int _roundsThisTurn;
    bool _toolLimitHit;

    /// <summary>
    /// Icon image: prefer the imported res:// resource (after export res:// lives inside the .pck,
    /// there is no file on disk to read), fall back to a loose icon.png next to the game.
    /// </summary>
    Image LoadIconImage()
    {
        try
        {
            var tex = GD.Load<Texture2D>("res://icon.png");
            if (tex != null) return tex.GetImage();
        }
        catch { }
        try
        {
            var p = System.IO.Path.Combine(_root, "icon.png");
            if (!System.IO.File.Exists(p)) return null;
            var img = new Image();
            return img.LoadPngFromBuffer(System.IO.File.ReadAllBytes(p)) == Error.Ok ? img : null;
        }
        catch { return null; }
    }

    /// <summary>Win 任务栏/窗口图标：启动时立刻换成 Rtut 图标，避免先闪 Godot 图标。</summary>
    void ApplyIconEarly()
    {
        var img = LoadIconImage();
        if (img != null) DisplayServer.SetIcon(img);
    }
    public override void _Ready()
    {
        _root = ProjectSettings.GlobalizePath("res://");
        ApplyIconEarly();
        Theme = NeuTheme.Build();
        ShowSplash();
        _ = BootAsync();
    }

    /// <summary>Boot window: a small transparent pill, no chrome, only the Loading caption.</summary>
    void ShowSplash()
    {
        var win = GetWindow();
        win.Borderless = true;
        win.Transparent = true;
        win.Unresizable = true;
        win.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        win.ContentScaleFactor = 1f;
        GetViewport().TransparentBg = true;
        win.MinSize = Splash.WindowSize;
        win.Size = Splash.WindowSize;
        var usable = DisplayServer.ScreenGetUsableRect((int)DisplayServer.ScreenOfMainWindow);
        win.Position = usable.Position + (usable.Size - win.Size) / 2;
        _splash = new Splash();
        AddChild(_splash);
        _splash.SetAnchorsPreset(LayoutPreset.FullRect);
        GD.Print($"[Rtut] splash {win.Size} transparent={win.Transparent}"); GD.Print($"[Rtut] flag={DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.Transparent)} vpbg={GetViewport().TransparentBg} proj={ProjectSettings.GetSetting("display/window/per_pixel_transparency/allowed")}");
    }

    async System.Threading.Tasks.Task BootAsync()
    {
        ulong t0 = Time.GetTicksMsec();

        // let the pill actually paint a couple frames before the blocking init
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        _cfg = AppConfig.Load(_root);
        _mem = new MemoryStore(_root);
        _persona = new PersonaStore(_root);
        _session = new SessionStore(_root);
        _gate.Mode = _cfg.Permission;

        _tools.Register(new PsTool());
        _tools.Register(new RememberTool(_mem));
        _tools.Register(new RecallTool(_mem));
        _loader = new PluginLoader(System.IO.Path.Combine(_root, "plugins"), _tools);
        _loader.LoadAll();

        long hold = 700;
        // keep the pill up long enough to read, without dragging boot out
        long left = hold - (long)(Time.GetTicksMsec() - t0);
        if (left > 0) await ToSignal(GetTree().CreateTimer(left / 1000.0), SceneTreeTimer.SignalName.Timeout);

        await EnterMainAsync();
    }

    async System.Threading.Tasks.Task EnterMainAsync()
    {
        var win = GetWindow();
        if (_splash != null)
        {
            await _splash.FadeOutAsync();
            _splash.QueueFree();
            _splash = null;
        }

        win.Unresizable = false;
        win.Transparent = false;
        GetViewport().TransparentBg = false;
        win.Title = "Rtut harness";

        AdaptiveLayout.Apply(win);
        var ico = LoadIconImage();
        if (ico != null) DisplayServer.SetIcon(ico);
        BuildUi();
        WindowChrome.Install(this, win);
        _history.Add(new ChatMessage("system", _persona.Text + "\n\n" + _mem.CoreFragment()));
        RestoreSession();
        FillSessionList();
        _status.Text = ServiceLine();
        GD.Print("[Rtut] booted: " + _status.Text);
        GetWindow().SizeChanged += Refit;
        GetWindow().DpiChanged += () => AdaptiveLayout.Apply(GetWindow());
    }

    /// <summary>
    /// Live window resize: the UI keeps its proportions instead of pixel-stretching.
    /// Widgets only get the damped scale, the extra room goes to the chat column, and the
    /// column stops widening past MaxContentWidth so lines stay readable.
    /// </summary>
    void Refit()
    {
        if (_refitting) return;
        _refitting = true;
        var win = GetWindow();
        var size = win.Size;

        float s = AdaptiveLayout.Damp(Mathf.Min(size.X / (float)AdaptiveLayout.Base.X, size.Y / (float)AdaptiveLayout.Base.Y));
        s = Mathf.Clamp(s, 0.86f, 1.22f);
        win.ContentScaleFactor = s;
        win.ContentScaleSize = new Vector2I((int)(size.X / s), (int)(size.Y / s));

        float canvasW = size.X / s;
        float sideW = Mathf.Clamp(canvasW * 0.26f, 232f, 320f);
        float pad = Mathf.Clamp(canvasW * 0.012f, 12f, 26f);
        float free = canvasW - pad * 2f - sideW - 14f;
        // 可读宽度上限只在大屏上轻微收一点，别把内容整个挤到中间
        float cap = Mathf.Max(AdaptiveLayout.MaxContentWidth, canvasW * 0.88f);
        float sidePad = Mathf.Max(pad, (free - cap) * 0.5f);
        _margin.AddThemeConstantOverride("margin_left", (int)sidePad);
        _margin.AddThemeConstantOverride("margin_right", (int)sidePad);
        _margin.AddThemeConstantOverride("margin_top", (int)(pad + WindowChrome.TitleHeight));
        _margin.AddThemeConstantOverride("margin_bottom", (int)pad);
        _side.CustomMinimumSize = new Vector2(sideW, 0);

        WindowChrome.SyncCornerToSize(win);
        _refitting = false;
    }

    string ServiceLine() => $"就绪 · {_tools.All.Count()} 个工具 · {_loader.Loaded.Count} 个插件";

    // ---------------- UI ----------------
    void BuildUi()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);


        _margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        _margin.SetAnchorsPreset(LayoutPreset.FullRect);
        _margin.AddThemeConstantOverride("margin_left", 16);
        _margin.AddThemeConstantOverride("margin_right", 16);
        _margin.AddThemeConstantOverride("margin_top", 16 + WindowChrome.TitleHeight);
        _margin.AddThemeConstantOverride("margin_bottom", 16);
        AddChild(_margin);
        var margin = _margin;

        var shell = new HBoxContainer();
        shell.AddThemeConstantOverride("separation", 14);
        margin.AddChild(shell);

        // ---------------- 左侧边栏 ----------------
        _side = new PanelContainer { CustomMinimumSize = new Vector2(250, 0) };
        var side = _side;
        side.AddThemeStyleboxOverride("panel", NeuTheme.Soft(18, 14));
        shell.AddChild(side);
        var sideBox = new VBoxContainer();
        sideBox.AddThemeConstantOverride("separation", 8);
        side.AddChild(sideBox);

        var brandRow = new HBoxContainer();
        brandRow.AddThemeConstantOverride("separation", 8);
        sideBox.AddChild(brandRow);
        brandRow.AddChild(new BrandMark());

        var newBtn = new Button { Text = "＋  新会话", Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        newBtn.Pressed += () => { StartNewSession(false); ShowPage("chat"); };
        sideBox.AddChild(newBtn);

        var secLabel = new Label { Text = "会话" };
        secLabel.AddThemeColorOverride("font_color", NeuTheme.Muted);
        secLabel.AddThemeFontSizeOverride("font_size", 12);
        sideBox.AddChild(secLabel);

        var sessScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        sideBox.AddChild(sessScroll);
        // 阴影留白：会话卡是 Soft 阴影，ScrollContainer 会把它裁成方角
        var sessPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        sessPad.AddThemeConstantOverride("margin_left", 2);
        sessPad.AddThemeConstantOverride("margin_top", 4);
        sessPad.AddThemeConstantOverride("margin_right", 12);
        sessPad.AddThemeConstantOverride("margin_bottom", 12);
        sessScroll.AddChild(sessPad);
        _sessList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _sessList.AddThemeConstantOverride("separation", 10);
        sessPad.AddChild(_sessList);

        void Nav(string key, string text, string icon)
        {
            var b = new Button
            {
                Text = text,
                Icon = NavIcons.Get(icon),
                ExpandIcon = true,
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            b.AddThemeConstantOverride("h_separation", 9);
            b.AddThemeConstantOverride("icon_max_width", 18);
            b.AddThemeColorOverride("icon_normal_color", NeuTheme.Ink);
            b.AddThemeColorOverride("icon_hover_color", NeuTheme.Accent);
            b.AddThemeColorOverride("icon_pressed_color", NeuTheme.Accent);
            b.Pressed += () => ShowPage(key);
            sideBox.AddChild(b);
            _navBtns[key] = b;
        }

        // ---------------- 右侧：聊天页 + 内嵌功能页 ----------------
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 12);
        shell.AddChild(right);

        _chatPage = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _chatPage.AddThemeConstantOverride("separation", 12);
        right.AddChild(_chatPage);

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 10);
        _chatPage.AddChild(bar);

        _sessTitle = new Label { Text = "新会话", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _sessTitle.AddThemeColorOverride("font_color", NeuTheme.Ink);
        _sessTitle.AddThemeFontSizeOverride("font_size", 18);
        bar.AddChild(_sessTitle);

        _scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddChild(_scroll);
        _chatPage.AddChild(panel);

        var logPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        logPad.AddThemeConstantOverride("margin_left", 4);
        logPad.AddThemeConstantOverride("margin_right", 20);
        logPad.AddThemeConstantOverride("margin_top", 4);
        logPad.AddThemeConstantOverride("margin_bottom", 20);
        // 留出气泡阴影的位置，否则右侧会被 ScrollContainer 裁掉
        _scroll.AddChild(logPad);

        _log = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _log.AddThemeConstantOverride("separation", 10);
        logPad.AddChild(_log);

        // ---------------- 输入区：输入框 + 内嵌 模型/权限 选择 ----------------
        var composer = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        composer.AddThemeStyleboxOverride("panel", NeuTheme.Soft(18, 10));
        _chatPage.AddChild(composer);

        var composerCol = _composerCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        composerCol.AddThemeConstantOverride("separation", 6);
        composer.AddChild(composerCol);

        _input = new TextEdit
        {
            PlaceholderText = "和我说点什么…",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 64),
            ScrollFitContentHeight = false,
            WrapMode = TextEdit.LineWrappingMode.Boundary
        };
        _input.AddThemeStyleboxOverride("normal", NeuTheme.Flat(10, 6));
        _input.AddThemeStyleboxOverride("focus", NeuTheme.Flat(10, 6));
        _input.AddThemeStyleboxOverride("read_only", NeuTheme.Flat(10, 6));
        _input.AddThemeColorOverride("font_color", NeuTheme.Ink);
        _input.AddThemeColorOverride("font_placeholder_color", NeuTheme.Muted);
        _input.AddThemeColorOverride("caret_color", NeuTheme.Accent);
        _input.AddThemeFontSizeOverride("font_size", 16);
        _input.GuiInput += ev =>
        {
            if (ev is InputEventKey k && k.Pressed && k.Keycode == Key.Enter && !k.ShiftPressed)
            {
                _input.AcceptEvent();
                OnSend();
            }
        };
        _turnBar = new HBoxContainer();
        _turnBar.AddThemeConstantOverride("separation", 8);
        _turnBar.Visible = false;
        composerCol.AddChild(_turnBar);
        composerCol.AddChild(_input);

        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 6);
        composerCol.AddChild(foot);

        _modelPick = new OptionButton
        {
            Flat = true,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 32),
            TooltipText = "模型"
        };
        _modelPick.AddItem("flash", 0);
        _modelPick.AddItem("pro", 1);
        _modelPick.SetItemTooltip(0, "闲聊 · 快速模型");
        _modelPick.SetItemTooltip(1, "思考 · 推理模型");
        _modelPick.Selected = 0;
        StyleBarePick(_modelPick);
        foot.AddChild(_modelPick);

        _permPick = new OptionButton
        {
            Flat = true,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 32),
            TooltipText = "权限"
        };
        _permPick.AddItem("安全", 0);
        _permPick.AddItem("询问", 1);
        _permPick.AddItem("允许", 2);
        _permPick.Selected = _gate.Mode == "ask" ? 1 : _gate.Mode == "allow" ? 2 : 0;
        _permPick.ItemSelected += OnPermSelected;
        StyleBarePick(_permPick);
        foot.AddChild(_permPick);

        foot.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _send = new Button { Text = "发送", CustomMinimumSize = new Vector2(90, 36) };
        _send.Pressed += OnSend;
        foot.AddChild(_send);
        _status = new Label { Text = "启动中…" };
        _status.AddThemeColorOverride("font_color", NeuTheme.Muted);
        _status.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _chatPage.AddChild(_status);

        // ---- 功能页面板（内嵌，和聊天页同层切换）----
        _pageHost = new PanelContainer
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _pageHost.AddThemeStyleboxOverride("panel", NeuTheme.Box(NeuTheme.Base, 20, 18));
        right.AddChild(_pageHost);

        var pcol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        pcol.AddThemeConstantOverride("separation", 12);
        _pageHost.AddChild(pcol);

        var phead = new HBoxContainer();
        phead.AddThemeConstantOverride("separation", 8);
        pcol.AddChild(phead);

        _pageTitle = new Label { Text = "", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _pageTitle.AddThemeColorOverride("font_color", NeuTheme.Ink);
        _pageTitle.AddThemeFontSizeOverride("font_size", 20);
        phead.AddChild(_pageTitle);

        _pageActions = new HBoxContainer();
        _pageActions.AddThemeConstantOverride("separation", 8);
        phead.AddChild(_pageActions);

        var pscroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        pcol.AddChild(pscroll);

        _pageBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _pageBody.AddThemeConstantOverride("separation", 10);
        pscroll.AddChild(_pageBody);

        Nav("chat", "聊天", "message-circle");
        Nav("persona", "人格", "user-round");
        Nav("memory", "记忆", "brain");
        Nav("plugins", "插件管理", "plug");
        Nav("settings", "设置", "settings");
        HighlightNav("chat");

    }
    void RestoreSession(bool keepCurrentFile = false)
    {
        if (!keepCurrentFile)
        {
            var all = _session.List();
            if (all.Count == 0) { _session.NewSession(); return; }
            _session.UseFile(all[0].File);
        }
        var saved = _session.Load();
        if (saved == null || saved.Count == 0) return;
        if (saved[0].Role == "system") saved.RemoveAt(0);
        if (saved.Count == 0) return;
        _history.AddRange(saved);
        foreach (var m in saved)
        {
            if (m.Role == "user") AppendBubble("user", m.Content ?? "");
            else if (m.Role == "assistant")
            {
                if (!string.IsNullOrWhiteSpace(m.Content)) AppendBubble("assistant", m.Content);
                if (m.ToolCalls is { Count: > 0 })
                    foreach (var tc in m.ToolCalls) AppendBubble("tool", $"[{tc.Name}] {tc.Arguments}");
            }
            else if (m.Role == "tool")
            {
                var text = m.Content ?? "";
                AppendBubble("tool", text.Length > 200 ? text[..200] + "…" : text);
            }
        }
        GD.Print($"[Rtut] session restored: {saved.Count} msgs");
    }
    void RefreshSystemPrompt()
    {
        if (_history.Count > 0 && _history[0].Role == "system")
            _history[0].Content = _persona.Text + "\n\n" + _mem.CoreFragment();
    }

    bool _extracting;

    /// <summary>
    /// 新会话第一轮聊完，让模型起个短标题塞进侧栏。已有标题就不动。
    /// 标题请求走的是独立小请求，不碰 _history。
    /// </summary>
    async Task MaybeAutoTitle(string file, string reply)
    {
        if (string.IsNullOrWhiteSpace(file)) return;
        try
        {
            if (!string.IsNullOrWhiteSpace(_session.GetTitle(file))) return;
            var first = _history.FirstOrDefault(m => m.Role == "user" && !(m.Content ?? "").StartsWith("["))?.Content ?? "";
            if (string.IsNullOrWhiteSpace(first)) return;
            var title = await ChatTitle.GenerateAsync(_cfg, first, reply ?? "");
            if (string.IsNullOrWhiteSpace(title)) return;
            _session.SetTitle(file, title);
            if (file == _session.CurrentFile)
            {
                if (_sessTitle != null) _sessTitle.Text = title;
                CallDeferred(nameof(FillSessionList));
            }
        }
        catch { /* 起标题失败无所谓，侧栏回退到首句截断 */ }
    }

    async Task ExtractMemory(string userText, string replyText)
    {
        if (_extracting) return;
        if (string.IsNullOrWhiteSpace(userText) || string.IsNullOrWhiteSpace(replyText)) return;
        if (userText.StartsWith("[")) return;   // "[系统提示] 继续任务" 这种不是用户说的，别拿去提炼
        _extracting = true;
        try
        {
            var mc = new AppConfig
            {
                ApiKey = _cfg.ApiKey,
                BaseUrl = _cfg.BaseUrl,
                Model = _cfg.Model,
                Temperature = 0.2,
                MaxTokens = 500
            };
            var msgs = new List<ChatMessage>
            {
                new("system", "You extract durable facts about the user from a chat turn. Output ONLY a JSON array, no prose. " +
                              "Each item: {\"key\":\"short unique key<=40\",\"value\":\"fact\",\"scope\":\"core\"|\"long\"}. " +
                              "core = user identity, name, preferences, agreements; long = other details. " +
                              "If nothing worth remembering, output []. Never store trivia or the assistant's own words."),
                new("user", "USER: " + userText + "\nASSISTANT: " + replyText)
            };
            var res = await LlmClient.StreamAsync(mc, msgs, null, null);
            var text = (res.Content ?? "").Trim();
            int a = text.IndexOf('['), b = text.LastIndexOf(']');
            if (a < 0 || b <= a) return;
            var arr = System.Text.Json.Nodes.JsonNode.Parse(text[a..(b + 1)])?.AsArray();
            if (arr == null) return;
            int saved = 0;
            foreach (var it in arr)
            {
                var key = (it?["key"]?.GetValue<string>() ?? "").Trim();
                var val = (it?["value"]?.GetValue<string>() ?? "").Trim();
                var scope = (it?["scope"]?.GetValue<string>() ?? "long").Trim().ToLowerInvariant();
                if (key.Length == 0 || val.Length == 0) continue;
                if (key.Length > 40) key = key[..40];
                _mem.Remember(key, val, scope == "core");
                saved++;
            }
            if (saved > 0)
            {
                RefreshSystemPrompt();
                GD.Print($"[Rtut] memory auto-saved x{saved}");
            }
        }
        catch (Exception e) { GD.Print("[Rtut] memory extract skipped: " + e.Message); }
        finally { _extracting = false; }
    }
    // ================= 页面切换 =================
    VBoxContainer _chatPage;
    PanelContainer _pageHost;
    Label _pageTitle;
    HBoxContainer _pageActions;
    VBoxContainer _pageBody;
    string _page = "chat";
    readonly Dictionary<string, Button> _navBtns = new();

    void HighlightNav(string key)
    {
        foreach (var (k, b) in _navBtns)
        {
            if (!IsInstanceValid(b)) continue;
            var on = k == key;
            var sb = NeuTheme.Soft(14, 12, pressed: on);
            if (on) { sb.BorderColor = NeuTheme.Accent; }
            b.AddThemeStyleboxOverride("normal", sb);
            b.AddThemeColorOverride("font_color", on ? NeuTheme.Accent : NeuTheme.Ink);
            b.AddThemeColorOverride("icon_normal_color", on ? NeuTheme.Accent : NeuTheme.Ink);
            b.AddThemeColorOverride("icon_hover_color", NeuTheme.Accent);
            b.AddThemeColorOverride("icon_pressed_color", NeuTheme.Accent);
        }
    }

    void ShowPage(string key)
    {
        _page = key;
        foreach (var c in _pageActions.GetChildren()) c.QueueFree();
        foreach (var c in _pageBody.GetChildren()) { c.QueueFree(); c.GetParent().RemoveChild(c); }
        _perEditors.Clear();
        _memEditingKey = null;

        var chat = key == "chat";
        _chatPage.Visible = chat;
        _pageHost.Visible = !chat;
        HighlightNav(key);
        if (chat) return;

        switch (key)
        {
            case "persona": BuildPersonaPage(); break;
            case "memory": BuildMemoryPage(); break;
            case "plugins": BuildPluginsPage(); break;
            case "settings": BuildSettingsPage(); break;
        }
    }

    /// <summary>无边框、无阴影的 OptionButton + 圆角悬浮下拉列表。</summary>
    void StyleBarePick(OptionButton pick)
    {
        var empty = NeuTheme.Flat(8, 4);
        foreach (var name in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            pick.AddThemeStyleboxOverride(name, empty);
        pick.AddThemeColorOverride("font_color", NeuTheme.Muted);
        pick.AddThemeColorOverride("font_hover_color", NeuTheme.Accent);
        pick.AddThemeColorOverride("font_pressed_color", NeuTheme.Accent);
        pick.AddThemeColorOverride("font_focus_color", NeuTheme.Muted);
        pick.AddThemeFontSizeOverride("font_size", 13);

        WindowChrome.StylePopup(pick.GetPopup());

    }
    PanelContainer SoftCard(int pad = 14)
    {
        var c = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        c.AddThemeStyleboxOverride("panel", NeuTheme.Soft(16, pad));
        return c;
    }

    Label Hint(string text)
    {
        var l = new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeColorOverride("font_color", NeuTheme.Muted);
        l.AddThemeFontSizeOverride("font_size", 13);
        return l;
    }

    Button ActionBtn(string text, Action onPress)
    {
        var b = new Button { Text = text };
        b.Pressed += onPress;
        _pageActions.AddChild(b);
        return b;
    }

    // ================= 人格 =================
    readonly List<(LineEdit title, TextEdit body)> _perEditors = new();

    void BuildPersonaPage()
    {
        _pageTitle.Text = "人格";

        ActionBtn("＋ 段落", () =>
        {
            CollectPersona();
            _persona.Sections.Add(new PersonaSection { Title = "新段落", Body = "" });
            RebuildPersonaList();
        });
        ActionBtn("保存", () =>
        {
            CollectPersona();
            _persona.SetSections(_persona.Sections);
            RefreshSystemPrompt();
            _status.Text = "人格已保存";
        });

        _pageBody.AddChild(Hint("分段编辑 persona.txt，保存后写入文件并立刻生效。"));
        RebuildPersonaList();
    }

    void CollectPersona()
    {
        int n = Math.Min(_perEditors.Count, _persona.Sections.Count);
        for (int i = 0; i < n; i++)
        {
            _persona.Sections[i].Title = _perEditors[i].title.Text.Trim();
            _persona.Sections[i].Body = _perEditors[i].body.Text.Trim('\n');
        }
    }

    void RebuildPersonaList()
    {
        if (_pageBody == null || !IsInstanceValid(_pageBody)) return;
        _perEditors.Clear();
        for (int i = _pageBody.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _pageBody.GetChild(i);
            if (c is PanelContainer) { _pageBody.RemoveChild(c); c.QueueFree(); }
        }

        for (int i = 0; i < _persona.Sections.Count; i++)
        {
            int idx = i;
            var sec = _persona.Sections[i];

            var card = SoftCard(12);
            _pageBody.AddChild(card);
            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 6);
            card.AddChild(col);

            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            col.AddChild(head);

            var title = new LineEdit { Text = sec.Title, SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "段落标题" };
            head.AddChild(title);

            var up = new Button { Text = "↑", TooltipText = "上移", CustomMinimumSize = new Vector2(34, 28), Disabled = idx == 0 };
            up.Pressed += () =>
            {
                CollectPersona();
                (_persona.Sections[idx - 1], _persona.Sections[idx]) = (_persona.Sections[idx], _persona.Sections[idx - 1]);
                RebuildPersonaList();
            };
            head.AddChild(up);

            var down = new Button { Text = "↓", TooltipText = "下移", CustomMinimumSize = new Vector2(34, 28), Disabled = idx >= _persona.Sections.Count - 1 };
            down.Pressed += () =>
            {
                CollectPersona();
                (_persona.Sections[idx + 1], _persona.Sections[idx]) = (_persona.Sections[idx], _persona.Sections[idx + 1]);
                RebuildPersonaList();
            };
            head.AddChild(down);

            var del = new Button { Text = "删除" };
            del.Pressed += () =>
            {
                CollectPersona();
                _persona.Sections.RemoveAt(idx);
                RebuildPersonaList();
            };
            head.AddChild(del);

            int lines = sec.Body.Split('\n').Length;
            var body = new TextEdit
            {
                Text = sec.Body,
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, Math.Clamp(lines * 18 + 12, 80, 300))
            };
            col.AddChild(body);
            _perEditors.Add((title, body));
        }
    }

    // ================= 记忆 =================
    VBoxContainer _memList;
    LineEdit _memSearch;
    string _memEditingKey;
    bool _memEditingCore;

    void BuildMemoryPage()
    {
        _pageTitle.Text = "长期记忆";

        ActionBtn("清空 long", () =>
        {
            var n = _mem.Clear(true);
            RefreshSystemPrompt();
            _status.Text = $"清掉 {n} 条 long";
            FillMemoryList();
        });

        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        _pageBody.AddChild(tools);

        _memSearch = new LineEdit { PlaceholderText = "搜索 key / 内容…", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true };
        _memSearch.TextChanged += _ => FillMemoryList();
        tools.AddChild(_memSearch);

        _memList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _memList.AddThemeConstantOverride("separation", 8);
        _pageBody.AddChild(_memList);
        FillMemoryList();
    }

    void FillMemoryList()
    {
        if (_memList == null || !IsInstanceValid(_memList)) return;
        for (int i = _memList.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _memList.GetChild(i);
            _memList.RemoveChild(c);
            c.QueueFree();
        }

        var all = _mem.All();
        var q = (_memSearch?.Text ?? "").Trim();
        if (q.Length > 0)
            all = all.Where(e => e.Key.Contains(q, StringComparison.OrdinalIgnoreCase)
                              || e.Value.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        if (all.Count == 0)
        {
            _memList.AddChild(Hint(q.Length > 0 ? "没搜到…" : "还没有记住的东西…"));
            return;
        }

        foreach (var e in all)
        {
            var entry = e;
            var card = SoftCard(12);
            _memList.AddChild(card);

            if (_memEditingKey == entry.Key && _memEditingCore == entry.Core)
            {
                BuildMemoryEditor(card, entry);
                continue;
            }

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            card.AddChild(row);

            var tag = new Label { Text = entry.Core ? "core" : "long" };
            tag.AddThemeColorOverride("font_color", entry.Core ? NeuTheme.Accent : NeuTheme.Muted);
            tag.AddThemeFontSizeOverride("font_size", 12);
            tag.CustomMinimumSize = new Vector2(46, 0);
            row.AddChild(tag);

            var lbl = new Label
            {
                Text = $"{entry.Key}: {entry.Value}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(300, 0)
            };
            lbl.AddThemeColorOverride("font_color", NeuTheme.Ink);
            row.AddChild(lbl);

            var edit = new Button { Text = "改" };
            edit.Pressed += () =>
            {
                _memEditingKey = entry.Key;
                _memEditingCore = entry.Core;
                FillMemoryList();
            };
            row.AddChild(edit);

            var flip = new Button { Text = entry.Core ? "降为 long" : "升为 core" };
            flip.Pressed += () =>
            {
                _mem.Update(entry.Key, entry.Core, entry.Key, entry.Value, !entry.Core);
                RefreshSystemPrompt();
                _status.Text = entry.Core ? "已降为 long" : "已升为 core";
                FillMemoryList();
            };
            row.AddChild(flip);

            var del = new Button { Text = "忘掉" };
            del.Pressed += () =>
            {
                _mem.Forget(entry.Key, entry.Core);
                RefreshSystemPrompt();
                _status.Text = "已忘掉: " + entry.Key;
                FillMemoryList();
            };
            row.AddChild(del);
        }
    }

    void BuildMemoryEditor(PanelContainer card, MemoryStore.Entry entry)
    {
        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 6);
        card.AddChild(col);

        col.AddChild(Hint("key"));
        var keyEdit = new LineEdit { Text = entry.Key, MaxLength = 40, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddChild(keyEdit);

        col.AddChild(Hint("内容"));
        var valEdit = new TextEdit { Text = entry.Value, CustomMinimumSize = new Vector2(0, 90), WrapMode = TextEdit.LineWrappingMode.Boundary, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddChild(valEdit);

        var scope = new OptionButton { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        scope.AddItem("long");
        scope.AddItem("core");
        scope.Selected = entry.Core ? 1 : 0;
        col.AddChild(scope);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        col.AddChild(row);

        var ok = new Button { Text = "保存" };
        ok.Pressed += () =>
        {
            var nk = keyEdit.Text.Trim();
            var nv = valEdit.Text.Trim();
            if (nk.Length == 0 || nv.Length == 0) { _status.Text = "key 和内容都不能空"; return; }
            _mem.Update(entry.Key, entry.Core, nk, nv, scope.Selected == 1);
            RefreshSystemPrompt();
            _status.Text = "已更新: " + nk;
            _memEditingKey = null;
            FillMemoryList();
        };
        row.AddChild(ok);

        var cancel = new Button { Text = "取消" };
        cancel.Pressed += () =>
        {
            _memEditingKey = null;
            FillMemoryList();
        };
        row.AddChild(cancel);
    }

    // ================= 插件管理 =================
    VBoxContainer _plgList;

    void BuildPluginsPage()
    {
        _pageTitle.Text = "插件管理";

        ActionBtn("导入插件…", () =>
        {
            var fd = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.dll ; 插件 dll" },
                Title = "选择插件 dll",
                UseNativeDialog = true
            };
            fd.FileSelected += path =>
            {
                var lp = _loader.ImportDll(path);
                if (!string.IsNullOrEmpty(lp.Error)) _status.Text = "插件导入失败";
                else _status.Text = "已导入插件: " + lp.Name;
                FillPluginList();
            };
            AddChild(fd);
            fd.PopupCentered(new Vector2I(700, 500));
        });

        _plgList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _plgList.AddThemeConstantOverride("separation", 10);
        _pageBody.AddChild(_plgList);
        FillPluginList();
    }

    void FillPluginList()
    {
        if (_plgList == null || !IsInstanceValid(_plgList)) return;
        for (int i = _plgList.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _plgList.GetChild(i);
            _plgList.RemoveChild(c);
            c.QueueFree();
        }

        if (_loader.Loaded.Count == 0)
        {
            _plgList.AddChild(Hint("还没有插件"));
            return;
        }

        foreach (var lp in _loader.Loaded.ToList())
        {
            var info = lp;
            var card = SoftCard(12);
            _plgList.AddChild(card);

            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 4);
            card.AddChild(col);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            col.AddChild(row);

            var name = new Label
            {
                Text = string.IsNullOrEmpty(info.Error) ? info.Name : info.Name + "（加载失败）",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            name.AddThemeColorOverride("font_color", string.IsNullOrEmpty(info.Error) ? NeuTheme.Ink : NeuTheme.Warn);
            name.AddThemeFontSizeOverride("font_size", 16);
            row.AddChild(name);

            var del = new Button { Text = "删除" };
            del.Pressed += () =>
            {
                var dir = info.Dir;
                _loader.UnloadOne(info);
                try { if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception e) { GD.PrintErr("[plugin] delete failed: " + e.Message); }
                _status.Text = $"已删除插件: {info.Name} · 剩 {_loader.Loaded.Count} 个";
                FillPluginList();
            };
            row.AddChild(del);

            var metaText = string.IsNullOrEmpty(info.Error)
                ? $"目录: {System.IO.Path.GetFileName(info.Dir)} · {info.Tools.Count} 个工具" + (info.Tools.Count > 0 ? "（" + string.Join("、", info.Tools.Select(t => t.Name)) + "）" : "")
                : "错误: " + info.Error;
            col.AddChild(Hint(metaText));
        }
    }

    // ================= 设置 =================
    void BuildSettingsPage()
    {
        _pageTitle.Text = "设置";

        LineEdit Field(string label, string value, bool secret = false)
        {
            var card = SoftCard(12);
            _pageBody.AddChild(card);
            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 6);
            card.AddChild(col);
            col.AddChild(Hint(label));
            var le = new LineEdit { Text = value, Secret = secret, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddChild(le);
            return le;
        }

        var key = Field("API Key", _cfg.ApiKey, secret: true);
        var url = Field("Base URL", _cfg.BaseUrl);
        var model = Field("模型 (chat)", _cfg.Model);
        var rmodel = Field("推理模型 (reasoner)", _cfg.ReasonerModel);
        var temp = Field("Temperature", _cfg.Temperature.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var maxTok = Field("Max Tokens", _cfg.MaxTokens.ToString());
        var trim = Field("历史保留条数", _cfg.HistoryTrim.ToString());
        var ws = Field("工作目录", _cfg.Workspace);

        var limitCard = SoftCard(12);
        _pageBody.AddChild(limitCard);
        var limitCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        limitCol.AddThemeConstantOverride("separation", 6);
        limitCard.AddChild(limitCol);
        limitCol.AddChild(Hint("单次对话工具调用上限"));
        var limitRow = new HBoxContainer();
        limitRow.AddThemeConstantOverride("separation", 8);
        limitCol.AddChild(limitRow);
        var limitOn = new CheckBox { Text = "启用上限", ButtonPressed = _cfg.ToolCallLimitEnabled };
        limitRow.AddChild(limitOn);
        var limitNum = new SpinBox { MinValue = 1, MaxValue = 999, Value = _cfg.MaxToolCalls, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        limitRow.AddChild(limitNum);

        var tip = Hint("改完点保存。");
        _pageBody.AddChild(tip);

        ActionBtn("保存", () =>
        {
            _cfg.ApiKey = key.Text.Trim();
            _cfg.BaseUrl = url.Text.Trim();
            _cfg.Model = model.Text.Trim();
            _cfg.ReasonerModel = rmodel.Text.Trim();
            _cfg.Temperature = double.TryParse(temp.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tv) ? tv : _cfg.Temperature;
            _cfg.MaxTokens = int.TryParse(maxTok.Text, out var mt) && mt > 0 ? mt : _cfg.MaxTokens;
            _cfg.HistoryTrim = int.TryParse(trim.Text, out var ht) && ht > 0 ? ht : _cfg.HistoryTrim;
            _cfg.Workspace = ws.Text.Trim();
            _cfg.ToolCallLimitEnabled = limitOn.ButtonPressed;
            _cfg.MaxToolCalls = (int)limitNum.Value;
            _cfg.Save(_root);
            tip.Text = "已保存";
            _status.Text = "设置已保存";
            GD.Print("[Rtut] settings saved");
        });
    }
    void OnPermSelected(long index)
    {
        _gate.Mode = index == 1 ? "ask" : index == 2 ? "allow" : "safe";
        _cfg.Permission = _gate.Mode;
        _cfg.Save(_root);
        _status.Text = "权限: " + _gate.Mode;
    }

    /// <summary>
    /// 一条消息的壳子。
    /// assistant 的气泡不画底板、不限宽，直接当正文排在页面上（免得一坨气泡套气泡）；
    /// user 的保留右下角的小软框，颜色压深一点，一眼能分清谁说的。
    /// </summary>
    PanelContainer Bubble(string role, string text)
    {
        var isUser = role == "user";
        var holder = new PanelContainer
        {
            SizeFlagsHorizontal = isUser ? SizeFlags.ShrinkEnd : SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass
        };

        if (isUser)
        {
            holder.AddThemeStyleboxOverride("panel", NeuTheme.Soft(16, 12));
        }
        else
        {
            // 透明底 + 零内边距：只占位置，不显形
            var bare = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0) };
            bare.SetCornerRadiusAll(0);
            bare.ContentMarginLeft = 2; bare.ContentMarginRight = 2;
            bare.ContentMarginTop = 4; bare.ContentMarginBottom = 4;
            holder.AddThemeStyleboxOverride("panel", bare);
        }

        var lbl = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220, 0)
        };
        lbl.AddThemeColorOverride("font_color", isUser ? NeuTheme.Ink : NeuTheme.Ink);
        lbl.AddThemeFontSizeOverride("font_size", isUser ? 15 : 16);
        holder.AddChild(lbl);
        _log.AddChild(holder);
        ScrollToBottom();
        return holder;
    }

    void AppendBubble(string role, string text)
    {
        if (role == "tool") { ToolBubble(text); return; }
        Bubble(role, text);
    }

    /// <summary>Tool output bubble: collapsed one-line preview, click to expand the full text.</summary>
    Control ToolBubble(string text)
    {
        var full = text ?? "";
        var oneLine = full.Replace("\n", " ").Replace("\r", " ").Trim();
        var preview = oneLine.Length > 60 ? oneLine[..60] + "…" : oneLine;

        var holder = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        holder.AddThemeStyleboxOverride("panel", NeuTheme.Soft(12, 8));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        holder.AddChild(box);

        var head = new Button { Text = "▸ " + preview, Flat = true, Alignment = HorizontalAlignment.Left, MouseDefaultCursorShape = CursorShape.PointingHand };
        head.AddThemeColorOverride("font_color", NeuTheme.Muted);
        head.AddThemeFontSizeOverride("font_size", 12);
        box.AddChild(head);

        var body = new Label
        {
            Text = full,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(320, 0),
            Visible = false
        };
        body.AddThemeColorOverride("font_color", NeuTheme.Muted);
        body.AddThemeFontSizeOverride("font_size", 12);
        box.AddChild(body);

        var expanded = false;
        head.Pressed += () =>
        {
            expanded = !expanded;
            body.Visible = expanded;
            head.Text = (expanded ? "▾ " : "▸ ") + preview;
            CallDeferred(nameof(ScrollToBottom));
        };

        _log.AddChild(holder);
        ScrollToBottom();
        return holder;
    }

    void StartNewSession(bool reopen)
    {
        CancelTurn();
        _session.NewSession();
        foreach (var c in _log.GetChildren()) c.QueueFree();
        _history.Clear();
        _history.Add(new ChatMessage("system", _persona.Text + "\n\n" + _mem.CoreFragment()));
        _session.Save(_history);
        _status.Text = "新会话";
        if (_sessTitle != null) _sessTitle.Text = "新会话";
        FillSessionList();
    }


    static string ShortTime(string s) => s.Length >= 16 ? s.Substring(5, 11) : s;

    void FillSessionList()
    {
        if (_sessList == null || !IsInstanceValid(_sessList)) return;
        foreach (var c in _sessList.GetChildren()) c.QueueFree();
        var all = _session.List();
        if (all.Count == 0)
        {
            var empty = new Label { Text = "还没有会话…" };
            empty.AddThemeColorOverride("font_color", NeuTheme.Muted);
            empty.AddThemeFontSizeOverride("font_size", 12);
            _sessList.AddChild(empty);
            return;
        }
        foreach (var s in all)
        {
            var cur = s.File == _session.CurrentFile;
            var info = s;
            if (cur && _sessTitle != null) _sessTitle.Text = s.Title;

            var item = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
            var sb = NeuTheme.Soft(12, 8);
            if (cur) { sb.BgColor = NeuTheme.Base.Darkened(0.05f); sb.BorderColor = NeuTheme.Accent; }
            item.AddThemeStyleboxOverride("panel", sb);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            row.MouseFilter = MouseFilterEnum.Pass;
            item.AddChild(row);

            var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            col.AddThemeConstantOverride("separation", 0);
            col.MouseFilter = MouseFilterEnum.Pass;
            row.AddChild(col);

            var lbl = new Label
            {
                Text = s.Title,
                ClipText = true,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = MouseFilterEnum.Pass
            };
            lbl.AddThemeColorOverride("font_color", cur ? NeuTheme.Accent : NeuTheme.Ink);
            lbl.AddThemeFontSizeOverride("font_size", 14);
            col.AddChild(lbl);

            var meta = new Label { Text = $"{ShortTime(s.Updated)} · {s.Count} 条", MouseFilter = MouseFilterEnum.Pass };
            meta.AddThemeColorOverride("font_color", NeuTheme.Muted);
            meta.AddThemeFontSizeOverride("font_size", 11);
            col.AddChild(meta);

            var del = new Button { Text = "×", Flat = true, TooltipText = "删除会话", CustomMinimumSize = new Vector2(26, 26) };
            del.AddThemeColorOverride("font_color", NeuTheme.Muted);
            del.AddThemeColorOverride("font_hover_color", NeuTheme.Warn);
            del.Pressed += () =>
            {
                _session.Delete(info.File);
                if (cur)
                {
                    var rest = _session.List();
                    if (rest.Count > 0) { _session.UseFile(rest[0].File); ReloadCurrentSessionUi(); }
                    else StartNewSession(false);
                }
                FillSessionList();
            };
            row.AddChild(del);

            item.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                {
                    if (cur) return;
                    CancelTurn();
                    _session.UseFile(info.File);
                    ReloadCurrentSessionUi();
                    _status.Text = "已切换: " + info.Title;
                    FillSessionList();
                    if (_page != "chat") ShowPage("chat");
                }
            };

            _sessList.AddChild(item);
        }
    }
    void ReloadCurrentSessionUi()
    {
        CancelTurn();
        foreach (var c in _log.GetChildren()) c.QueueFree();
        _history.Clear();
        _history.Add(new ChatMessage("system", _persona.Text + "\n\n" + _mem.CoreFragment()));
        _pend.Clear(); _pendReason.Clear();
        _streamLabel = null; _reasonLabel = null; _turnView = null;
        RestoreSession(true);
    }

    void ScrollToBottom() => _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;

    // ---------------- streaming ----------------
    public override void _ExitTree()
    {
        CancelTurn();
    }

    public override void _Process(double delta)
    {
        if (_pend.Length == 0 && _pendReason.Length == 0 && _deltas.IsEmpty && _reasonDeltas.IsEmpty) return;
        DrainQueues();
    }

    readonly StringBuilder _pend = new();
    readonly StringBuilder _pendReason = new();
    bool _flushAll;
    const int CharsPerFrame = 4;

    void DrainQueues(bool flush = false)
    {
        while (_deltas.TryDequeue(out var s)) _pend.Append(s);
        while (_reasonDeltas.TryDequeue(out var s)) _pendReason.Append(s);
        bool moved = false;

        if (_pend.Length > 0 && _streamLabel != null && IsInstanceValid(_streamLabel))
        {
            if (flush) { _streamLabel.Text += _pend.ToString(); _pend.Clear(); moved = true; }
            else
            {
                int n = Math.Min(CharsPerFrame, _pend.Length);
                _streamLabel.Text += _pend.ToString(0, n);
                _pend.Remove(0, n);
                moved = true;
            }
        }
        if (_pendReason.Length > 0 && _reasonLabel != null && IsInstanceValid(_reasonLabel))
        {
            if (flush) { _reasonLabel.Text += _pendReason.ToString(); _pendReason.Clear(); }
            else
            {
                int n = Math.Min(CharsPerFrame * 3, _pendReason.Length);
                _reasonLabel.Text += _pendReason.ToString(0, n);
                _pendReason.Remove(0, n);
            }
            moved = true;
        }
        if (moved) ScrollToBottom();
    }

    // ---------------- turn ----------------
    void OnSend()
    {
        if (_busy) return;
        var text = _input.Text.Trim();
        if (text.Length == 0) return;
        _input.Text = "";
        AppendBubble("user", text);
        _history.Add(new ChatMessage("user", text));
        _turnFile = _session.CurrentFile;
        _session.Save(_history, null, _turnFile);   // 先把用户这半截落盘，后面炸了也不丢
        _ = RunTurn();
    }

    VBoxContainer _composerCol;
    TurnView _turnView;
    CancellationTokenSource _turnCts;
    ConfirmCard _card;
    string _turnFile;
    string _lastReplyContent = "";

    async Task RunTurn()
    {
        _busy = true;
        _send.Disabled = true;
        _status.Text = "思考中…";
        RefreshSystemPrompt();
        var model = _modelPick.Selected == 1 ? _cfg.ReasonerModel : null;
        var ct = (_turnCts = new CancellationTokenSource()).Token;   // 切会话/关窗时 Cancel
        _turnFile = _session.CurrentFile;                            // 写盘写回自己这场，别串档
        _lastReplyContent = "";
        try
        {
            _toolCallsThisTurn = 0;
            _roundsThisTurn = 0;
            for (int round = 0; ; round++)
            {
                ct.ThrowIfCancellationRequested();
                // 整轮只有一个思考/工具折叠块，不随轮次重建
                if (_turnView == null)
                {
                    _turnView = new TurnView();
                    _log.AddChild(_turnView);
                    _reasonLabel = _turnView.Body;
                }

                _streamLabel = (Label)Bubble("assistant", "").GetChild(0);
                var holder = (PanelContainer)_streamLabel.GetParent();

                var acc = new LlmClient.StreamResult();
                int contentLen = 0, reasonLen = 0;

                acc = await Task.Run(() => LlmClient.StreamAsync(_cfg, _history, _tools.ToApiSchema(), res =>
                {
                    var c = res.Content ?? "";
                    if (c.Length > contentLen) { _deltas.Enqueue(c[contentLen..]); contentLen = c.Length; }
                    var r = res.Reasoning ?? "";
                    if (r.Length > reasonLen) { _reasonDeltas.Enqueue(r[reasonLen..]); reasonLen = r.Length; }
                }, model));

                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                DrainQueues(flush: true);

                if (string.IsNullOrEmpty(acc.Content) && holder != null) holder.QueueFree();
                _streamLabel = null;

                var assistant = new ChatMessage("assistant", acc.Content)
                {
                    ToolCalls = acc.ToolCalls.Count > 0 ? acc.ToolCalls : null
                };
                _history.Add(assistant);

                if (acc.ToolCalls.Count == 0) { _lastReplyContent = acc.Content ?? ""; break; }

                foreach (var tc in acc.ToolCalls)
                {
                    var tool = _tools.Get(tc.Name);
                    string output;
                    if (tool == null) output = "unknown tool: " + tc.Name;
                    else if (_gate.IsBlocked(tool)) output = "blocked by permission mode (safe): " + tc.Name;
                    else if (_gate.NeedsConfirm(tool))
                    {
                        var ok = await ConfirmTool(tc.Name, tc.Arguments);
                        output = ok
                            ? await ToolRunner.RunAsync(tool, tc.Arguments, ToolRunner.DefaultTimeoutMs, ct)
                            : "user denied: " + tc.Name;
                    }
                    else output = await ToolRunner.RunAsync(tool, tc.Arguments, ToolRunner.DefaultTimeoutMs, ct);

                    ct.ThrowIfCancellationRequested();   // 工具跑完之前被切走了：别再往 list 里塞东西
                    _toolCallsThisTurn++;
                    _history.Add(new ChatMessage("tool", output) { ToolCallId = tc.Id });
                    _turnView?.AddStep(tc.Name, output);
                    ScrollToBottom();
                    SaveTurn();   // 每步工具都落盘，跑一半断电也有据可查
                }

                // 达到工具调用上限 -> 打断，并让模型先给个阶段总结
                if (_cfg.ToolCallLimitEnabled && _toolCallsThisTurn >= _cfg.MaxToolCalls)
                {
                    _history.Add(new ChatMessage("user", $"[系统提示] 本轮工具调用已达上限（{_cfg.MaxToolCalls} 次）。请先停下，用几句话总结目前的进展和还剩什么没做。"));
                    var sum = new LlmClient.StreamResult();
                    var sumHolder = Bubble("assistant", "");
                    var sumLabel = (Label)sumHolder.GetChild(0);
                    _streamLabel = sumLabel;
                    int sumLen = 0;
                    sum = await Task.Run(() => LlmClient.StreamAsync(_cfg, _history, null, res =>
                    {
                        var c = res.Content ?? "";
                        if (c.Length > sumLen) { _deltas.Enqueue(c[sumLen..]); sumLen = c.Length; }
                    }, model));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    DrainQueues(flush: true);
                    _streamLabel = null;
                    _history.Add(new ChatMessage("assistant", sum.Content ?? ""));
                    _lastReplyContent = sum.Content ?? "";
                    await WaitTurnChoice();
                    continue;
                }
                _roundsThisTurn++;
                if (acc.ToolCalls.Count == 0) break;

                // 未启用次数上限时的兜底：跑满硬上限就强制让它汇报一次，然后继续
                if (!_cfg.ToolCallLimitEnabled && _roundsThisTurn >= _cfg.HardRoundLimit)
                {
                    _roundsThisTurn = 0;
                    _history.Add(new ChatMessage("user", $"[系统提示] 本轮已连续执行 {_cfg.HardRoundLimit} 轮工具调用。请先停下来汇报一下目前的进展，然后继续往下做。"));
                    var hard = new LlmClient.StreamResult();
                    var hardHolder = Bubble("assistant", "");
                    var hardLabel = (Label)hardHolder.GetChild(0);
                    _streamLabel = hardLabel;
                    int hardLen = 0;
                    hard = await Task.Run(() => LlmClient.StreamAsync(_cfg, _history, null, res =>
                    {
                        var c = res.Content ?? "";
                        if (c.Length > hardLen) { _deltas.Enqueue(c[hardLen..]); hardLen = c.Length; }
                    }, model));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    DrainQueues(flush: true);
                    _streamLabel = null;
                    _history.Add(new ChatMessage("assistant", hard.Content ?? ""));
                    _lastReplyContent = hard.Content ?? "";
                    _history.Add(new ChatMessage("user", "[系统提示] 继续任务。"));
                }
            }
            ct.ThrowIfCancellationRequested();
            TrimHistory();
            _turnView?.Finish();
            SaveTurn();
            var lastUser = _history.LastOrDefault(m => m.Role == "user")?.Content ?? "";
            var lastReply = _lastReplyContent;
            if (lastReply.Length > 0) _ = ExtractMemory(lastUser, lastReply);
            _ = MaybeAutoTitle(_turnFile, lastReply);
        }
        catch (OperationCanceledException)
        {
            // 被切会话/关窗打断：算这一轮作废，把没回完的半截从历史里摘掉。
            // 注意 _history 是同一个 list 实例，切会话时已经清过并装进新会话了；
            // 只有还停在自己那场（_turnFile == 当前文件）才有资格动它，否则会把新会话的第一句删掉。
            _turnView?.Finish();
            var stillMine = !string.IsNullOrWhiteSpace(_turnFile) && _turnFile == _session.CurrentFile;
            if (stillMine)
            {
                while (_history.Count > 0 && _history[^1].Role != "user") _history.RemoveAt(_history.Count - 1);
                if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
                _session.Save(_history, null, _turnFile);
            }
        }
        catch (TurnEndedException)
        {
            // 用户主动结束，正常收尾
        }
        catch (Exception e)
        {
            AppendBubble("tool", "出错了: " + e.Message);
        }
        finally
        {
            _turnView?.Finish();
            _reasonLabel = null;
            _streamLabel = null;
            _pend.Clear(); _pendReason.Clear();
            _deltas.Clear(); _reasonDeltas.Clear();
            _turnCts?.Dispose();
            _turnCts = null;
            _turnView = null;
            _turnFile = null;
            _busy = false;
            _send.Disabled = false;
            _status.Text = ServiceLine();
        }
    }

    /// <summary>达到工具调用上限后，显示"继续 / 结束"选项并等待用户点击。</summary>
    async Task WaitTurnChoice()
    {
        foreach (var ch in _turnBar.GetChildren()) ch.QueueFree();
        _turnBar.Visible = true;
        var tcs = new TaskCompletionSource<int>();
        _turnChoice = tcs;

        var tipLabel = new Label { Text = "工具调用到上限了" };
        tipLabel.AddThemeColorOverride("font_color", NeuTheme.Muted);
        _turnBar.AddChild(tipLabel);

        var go = new Button { Text = "继续", CustomMinimumSize = new Vector2(70, 30) };
        var stop = new Button { Text = "结束", CustomMinimumSize = new Vector2(70, 30) };
        go.Pressed += () => tcs.TrySetResult(1);      // 认准自己那条 tcs，别去摸可能已经换人的字段
        stop.Pressed += () => tcs.TrySetResult(0);
        _turnBar.AddChild(go);
        _turnBar.AddChild(stop);

        var choice = await tcs.Task;
        if (_turnChoice == tcs)   // 已经开了新的一轮的话，那条栏归新的一轮管
        {
            _turnBar.Visible = false;
            foreach (var ch in _turnBar.GetChildren()) ch.QueueFree();
            _turnChoice = null;
        }

        if (choice == 1)
        {
            _toolCallsThisTurn = 0;
            _roundsThisTurn = 0;
            _history.Add(new ChatMessage("user", "[系统提示] 用户选择了继续。请接着往下做。"));
            return;
        }
        _history.Add(new ChatMessage("user", "[系统提示] 用户结束了本次任务。"));
        throw new TurnEndedException();
    }

    class TurnEndedException : Exception { }

    /// <summary>把 _history 写回这一轮自己的会话文件；已经切走就不写，免得串档。</summary>
    void SaveTurn()
    {
        if (string.IsNullOrWhiteSpace(_turnFile) || _turnFile != _session.CurrentFile) return;
        _session.Save(_history, null, _turnFile);
    }

    /// <summary>打断当前这一轮（切会话/新建/关窗）：取消流式请求、收起授权卡。</summary>
    void CancelTurn()
    {
        try { _turnCts?.Cancel(); } catch { }
        try { _card?.Cancel(); } catch { }
        _card = null;
        // 授权卡片在等用户点击时取消，ConfirmTool 会返回「拒绝」，轮次随之结束
        _turnChoice?.TrySetResult(0);
    }

    /// <summary>问用户要不要跑这个工具。现在是贴输入框上方的卡片，不是系统弹窗。</summary>
    async Task<bool> ConfirmTool(string name, string args)
    {
        if (_composerCol == null) return false;
        var card = new ConfirmCard();
        _card = card;
        var ok = await card.AskAsync(_composerCol, name, args);
        if (_card == card) _card = null;
        return ok;
    }
    void TrimHistory()
    {
        if (_history.Count <= _cfg.HistoryTrim + 1) return;
        var keep = _history.Skip(_history.Count - _cfg.HistoryTrim).ToList();
        while (keep.Count > 0 && (keep[0].Role == "tool" || (keep[0].Role == "assistant" && keep[0].ToolCalls != null)))
            keep.RemoveAt(0);
        var sys = _history[0];
        _history.Clear();
        _history.Add(sys);
        _history.AddRange(keep);
    }
}














