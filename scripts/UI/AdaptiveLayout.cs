using Godot;

namespace Rtut.UI;

/// <summary>
/// Fits the window to whatever machine it runs on: reads the real usable work area,
/// then picks a window size and a *damped* content scale. The UI grows slower than the
/// window, so a big window gets more room instead of giant widgets.
/// </summary>
public static class AdaptiveLayout
{
    // design canvas the layout was drawn for
    public static readonly Vector2I Base = new(1280, 860);

    // how much of the raw ratio is allowed to reach the UI. 1 = UI grows 1:1 with window
    const float Damping = 0.55f;
    const float MinScale = 0.86f;
    const float MaxScale = 1.22f;

    // widest the chat column is allowed to get (keeps lines readable on huge monitors)
    public const float MaxContentWidth = 1320f;

    public static Vector2I Chosen;
    public static float Scale = 1f;

    public static void Apply(Window win)
    {
        int screen = (int)DisplayServer.ScreenOfMainWindow;
        var usable = DisplayServer.ScreenGetUsableRect(screen);
        var full = DisplayServer.ScreenGetSize(screen);

        float availW = usable.Size.X;
        float availH = usable.Size.Y;
        if (availW < 200 || availH < 200) { availW = Base.X; availH = Base.Y; }

        float margin = Mathf.Clamp(Mathf.Min(availW, availH) * 0.06f, 24f, 72f);
        float w = Mathf.Clamp(availW * 0.80f, 900f, 1760f);
        float h = Mathf.Clamp(availH * 0.84f, 620f, 1120f);
        if (w > availW - margin) w = availW - margin;
        if (h > availH - margin) h = availH - margin;

        Scale = Damp(Mathf.Min(w / Base.X, h / Base.Y));

        win.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        win.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        win.ContentScaleSize = new Vector2I((int)(w / Scale), (int)(h / Scale));
        win.ContentScaleFactor = Scale;

        win.MinSize = new Vector2I((int)(820 * Scale), (int)(560 * Scale));
        win.Size = new Vector2I((int)w, (int)h);
        win.Position = usable.Position + (usable.Size - win.Size) / 2;

        Chosen = win.Size;
        GD.Print($"[layout] screen full={full} usable={usable} -> win={win.Size} scale={Scale:0.###} canvas={win.ContentScaleSize}");
    }

    /// window ratio -> ui scale, compressed so large windows do not balloon the widgets
    public static float Damp(float ratio) =>
        Mathf.Clamp(Mathf.Pow(Mathf.Max(ratio, 0.2f), Damping), MinScale, MaxScale);
}