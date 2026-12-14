using Godot;

namespace Rtut.UI;

/// <summary>Drawn brand mark: rounded accent tile with a whale glyph + "Rtut harness" wordmark.</summary>
public partial class BrandMark : Control
{
    const float Tile = 30f;

    public BrandMark()
    {
        CustomMinimumSize = new Vector2(0, Tile + 6);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var y = (Size.Y - Tile) * 0.5f;
        var tile = new Rect2(0, y, Tile, Tile);

        // accent tile with soft glow
        var sb = new StyleBoxFlat { BgColor = NeuTheme.Accent };
        sb.SetCornerRadiusAll(9);
        sb.ShadowColor = new Color(0.427f, 0.365f, 0.988f, 0.35f);
        sb.ShadowSize = 8;
        sb.ShadowOffset = new Vector2(0, 3);
        DrawStyleBox(sb, tile);

        // whale body
        var c = new Vector2(Tile * 0.5f, y + Tile * 0.55f);
        DrawCircle(c + new Vector2(-1.5f, 0.5f), Tile * 0.30f, Colors.White);
        // tail flick
        DrawColoredPolygon(new[]
        {
            c + new Vector2(6.0f, -1.0f),
            c + new Vector2(11.5f, -7.5f),
            c + new Vector2(9.0f, -0.5f),
            c + new Vector2(11.5f, 5.0f),
            c + new Vector2(6.0f, 2.0f),
        }, Colors.White);
        // eye
        DrawCircle(c + new Vector2(-4.5f, -1.5f), 1.4f, NeuTheme.Accent);

        var font = GetThemeDefaultFont();
        if (font == null) return;
        var x = Tile + 10f;
        var mid = Size.Y * 0.5f;
        DrawString(font, new Vector2(x, mid + 8f), "Rtut", HorizontalAlignment.Left, -1, 22, NeuTheme.Ink);
        var w = font.GetStringSize("Rtut", HorizontalAlignment.Left, -1, 22).X;
        DrawString(font, new Vector2(x + w + 7f, mid + 8f), "harness", HorizontalAlignment.Left, -1, 11, NeuTheme.Muted);
    }
}