using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PoeRedux.Views;

/// <summary>
/// What a zoom does, drawn: the frame is the screen and stays, and the ground and the character in it get smaller
/// (ZP-1 in docs/product/redesign-additions.md). It is no measure, so nothing in it stands for a distance in the game.
/// </summary>
public sealed class ZoomSketch : Control
{
    /// <summary>Above this the lines would run together.</summary>
    private const double SmallestZoom = 1, LargestZoom = 4;

    public static readonly StyledProperty<double> ZoomProperty = AvaloniaProperty.Register<ZoomSketch, double>(nameof(Zoom), 1);
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<ZoomSketch, IBrush?>(nameof(Line));
    public static readonly StyledProperty<IBrush?> CharacterProperty = AvaloniaProperty.Register<ZoomSketch, IBrush?>(nameof(Character));

    static ZoomSketch() => AffectsRender<ZoomSketch>(ZoomProperty, LineProperty, CharacterProperty);

    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public IBrush? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public IBrush? Character { get => GetValue(CharacterProperty); set => SetValue(CharacterProperty, value); }

    // Rooms on the ground, around the character.
    private static readonly Rect[] Rooms = [new(-60, -34, 22, 16), new(36, 14, 28, 18), new(-20, 34, 16, 12), new(22, -48, 18, 14)];

    /// <summary>How large the ground is drawn at a zoom: a higher one draws it smaller, so more of it shows (ZP-1).</summary>
    public static double ScaleAt(double zoom) => 1.8 / Math.Clamp(zoom, SmallestZoom, LargestZoom);

    public override void Render(DrawingContext context)
    {
        var frame = new Rect(Bounds.Size);
        var scale = ScaleAt(Zoom);
        var pen = new Pen(Line, 1);
        var step = 14 * scale;
        using var clip = context.PushClip(new RoundedRect(frame, 6));
        for (var x = frame.Center.X % step; x < frame.Width; x += step)
            context.DrawLine(pen, new Point(x, 0), new Point(x, frame.Height));
        for (var y = frame.Center.Y % step; y < frame.Height; y += step)
            context.DrawLine(pen, new Point(0, y), new Point(frame.Width, y));
        foreach (var room in Rooms)
            context.FillRectangle(Line ?? Brushes.Gray, new Rect(frame.Center + room.TopLeft * scale, room.Size * scale));
        context.DrawEllipse(Character, null, frame.Center, 6 * scale, 6 * scale);
    }
}
