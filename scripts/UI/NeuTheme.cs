using Godot;

namespace Rtut.UI;

/// <summary>Neumorphism theme, colors lifted from the showcase css: base #e0e5ec, accent #6d5dfc.</summary>
public static class NeuTheme
{
    public static readonly Color Base = new("e0e5ec");
    public static readonly Color Light = new("ffffff");
    public static readonly Color Dark = new("b8bcc2");
    public static readonly Color Accent = new("6d5dfc");
    public static readonly Color Ink = new("3a3f4b");
    public static readonly Color Muted = new("8d95a3");
    public static readonly Color Warn = new("ff6b6b");
    public static readonly Color Mint = new("4ecdc4");
    public static readonly Color Paper = new("5a616e");

    public static StyleBoxFlat Box(Color bg, int radius, int pad)
    {
        var sb = new StyleBoxFlat { BgColor = bg };
        sb.SetCornerRadiusAll(radius);
        sb.SetContentMarginAll(pad);
        return sb;
    }

    public static StyleBoxFlat Soft(int radius, int pad, bool pressed = false)
    {
        var sb = Box(pressed ? Base.Darkened(0.06f) : Base, radius, pad);
        sb.ShadowColor = new Color(0, 0, 0, pressed ? 0.10f : 0.14f);
        sb.ShadowSize = pressed ? 3 : 10;
        sb.ShadowOffset = new Vector2(pressed ? 1 : 5, pressed ? 1 : 5);
        sb.BorderWidthLeft = sb.BorderWidthRight = sb.BorderWidthTop = sb.BorderWidthBottom = 1;
        sb.BorderColor = pressed ? Dark : Light;
        return sb;
    }

    /// <summary>Flat, borderless, shadowless box (for controls embedded in a card).</summary>
    public static StyleBoxFlat Flat(int radius, int pad, Color? bg = null)
        => Box(bg ?? new Color(0, 0, 0, 0), radius, pad);

    /// <summary>Borderless floating panel for dropdown lists.</summary>
    public static StyleBoxFlat Popup(int radius, int pad)
    {
        var sb = Box(Base.Lightened(0.22f), radius, pad);
        sb.ShadowColor = new Color(0, 0, 0, 0.16f);
        sb.ShadowSize = 14;
        sb.ShadowOffset = new Vector2(0, 6);
        return sb;
    }
    public static Theme Build(float scale = 1f)
    {
        var t = new Theme();
        t.DefaultFontSize = (int)(16 * scale);

        // LineEdit / TextEdit
        var input = Soft(14, 12);
        var inputFocus = Soft(14, 12);
        inputFocus.BorderColor = Accent;
        var inputDisabled = Box(Dark.Lerp(Base, 0.4f), 14, 12);

        t.SetStylebox("normal", "LineEdit", input);
        t.SetStylebox("focus", "LineEdit", inputFocus);
        t.SetStylebox("read_only", "LineEdit", inputDisabled);
        t.SetColor("font_color", "LineEdit", Ink);
        t.SetColor("font_placeholder_color", "LineEdit", Muted);
        t.SetColor("caret_color", "LineEdit", Accent);

        t.SetStylebox("normal", "TextEdit", input);
        t.SetStylebox("focus", "TextEdit", inputFocus);
        t.SetColor("font_color", "TextEdit", Ink);
        t.SetColor("caret_color", "TextEdit", Accent);

        // Button
        var btn = Soft(14, 12);
        var btnHover = Soft(14, 12);
        btnHover.BorderColor = Accent.Lerp(Light, 0.3f);
        var btnPress = Soft(14, 12, pressed: true);
        t.SetStylebox("normal", "Button", btn);
        t.SetStylebox("hover", "Button", btnHover);
        t.SetStylebox("pressed", "Button", btnPress);
        t.SetStylebox("focus", "Button", btnHover);
        t.SetColor("font_color", "Button", Ink);
        t.SetColor("font_hover_color", "Button", Accent);
        t.SetColor("font_pressed_color", "Button", Accent);

        // Panel
        t.SetStylebox("panel", "PanelContainer", Box(Base, 20, 14));
        t.SetStylebox("panel", "Panel", Box(Base, 20, 14));

        return t;
    }
}