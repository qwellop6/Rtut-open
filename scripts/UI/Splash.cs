using Godot;

namespace Rtut.UI;

/// <summary>
/// Boot screen: a small transparent window shaped as a pill, with a floating "Loading..." caption.
/// Lives only until the main window takes over (see Main.BootAsync).
/// </summary>
public partial class Splash : Control
{
    public static readonly Vector2I WindowSize = new(360, 140);

    const float PillW = 316f;
    const float PillH = 92f;

    float _t;
    bool _fading;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta)
    {
        if (_fading) return;
        _t += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var s = Size;
        if (s.X < 10f || s.Y < 10f) s = WindowSize;

        var pill = new Rect2((s.X - PillW) * 0.5f, (s.Y - PillH) * 0.5f, PillW, PillH);

        var sb = new StyleBoxFlat { BgColor = NeuTheme.Base };
        sb.SetCornerRadiusAll((int)(PillH * 0.5f));
        sb.SetBorderWidthAll(2);
        sb.BorderColor = NeuTheme.Light;
        sb.ShadowColor = new Color(0.09f, 0.11f, 0.15f, 0.22f);
        sb.ShadowSize = 10;
        sb.ShadowOffset = new Vector2(0, 4);
        DrawStyleBox(sb, pill);

        var font = GetThemeDefaultFont() ?? ThemeDB.FallbackFont;
        if (font == null) return;

        int dots = 1 + ((int)(_t / 0.34f) % 3);
        var text = "Loading" + new string('.', dots);
        const int fs = 22;
        var ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, fs);
        float bob = Mathf.Sin(_t * 2.4f) * 2.0f;
        var pos = new Vector2(pill.Position.X + (PillW - ts.X) * 0.5f, pill.Position.Y + PillH * 0.5f + fs * 0.36f + bob);
        DrawString(font, pos, text, HorizontalAlignment.Left, -1, fs, NeuTheme.Ink);

        // small accent bar sliding under the caption so it reads as "working", not "stuck"
        float k = 0.5f + 0.5f * Mathf.Sin(_t * 2.0f);
        const float bw = 56f;
        float bx = pill.Position.X + (PillW - bw) * 0.5f + Mathf.Lerp(-16f, 16f, k);
        var bar = new StyleBoxFlat { BgColor = new Color(NeuTheme.Accent, 0.85f) };
        bar.SetCornerRadiusAll(2);
        DrawStyleBox(bar, new Rect2(bx, pill.Position.Y + PillH - 24f, bw, 4f));
    }

    public async System.Threading.Tasks.Task FadeOutAsync()
    {
        _fading = true;
        var t = CreateTween();
        t.TweenProperty(this, "modulate:a", 0.0f, 0.18f).SetTrans(Tween.TransitionType.Sine);
        await ToSignal(t, Tween.SignalName.Finished);
    }
}