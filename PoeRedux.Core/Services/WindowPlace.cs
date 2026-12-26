using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>The part of a screen without the taskbar, in pixels, and how many pixels one unit of the window has there.</summary>
public sealed record ScreenArea(int X, int Y, int Width, int Height, double Scaling, bool IsPrimary)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    /// <summary>The same screen, also when its taskbar changed.</summary>
    public bool IsSameScreen(ScreenArea other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

/// <summary>
/// The top left corner of the window when it is not maximized, in pixels over all screens. The WP rules are in
/// docs/product/window-additions.md.
/// </summary>
public sealed record WindowPlace(int X, int Y)
{
    /// <summary>The height of the title bar, which must stay in reach.</summary>
    public const double TitleBar = 48;

    /// <summary>The screen that shows most of the title bar, or null when none shows any of it.</summary>
    public ScreenArea? ScreenIn(IEnumerable<ScreenArea> screens, double width) =>
        screens.Select(s => (Screen: s, Seen: Seen(s, width))).Where(s => s.Seen > 0).OrderByDescending(s => s.Seen).FirstOrDefault().Screen;

    private long Seen(ScreenArea screen, double width)
    {
        var (right, bottom) = (X + width * screen.Scaling, Y + TitleBar * screen.Scaling);
        var across = Math.Min(right, screen.Right) - Math.Max(X, screen.X);
        var down = Math.Min(bottom, screen.Bottom) - Math.Max(Y, screen.Y);
        return across > 0 && down > 0 ? (long)Math.Ceiling(across * down) : 0;
    }

    /// <summary>
    /// The place with the whole title bar on <paramref name="screen"/>. The bottom of the window may stay below the screen, as
    /// the player left it.
    /// </summary>
    public WindowPlace Within(ScreenArea screen, double width) => new(
        Math.Max(screen.X, Math.Min(X, (int)(screen.Right - width * screen.Scaling))),
        Math.Max(screen.Y, Math.Min(Y, (int)(screen.Bottom - TitleBar * screen.Scaling))));

    /// <summary>The window is in the middle of <paramref name="screen"/>, give or take its frame.</summary>
    internal bool IsMiddleOf(ScreenArea screen, double width, double height)
    {
        var near = 16 * screen.Scaling;
        return Math.Abs(X + width * screen.Scaling / 2 - (screen.X + screen.Width / 2.0)) <= near
            && Math.Abs(Y + height * screen.Scaling / 2 - (screen.Y + screen.Height / 2.0)) <= near;
    }

    internal JsonObject ToJson() => new() { ["x"] = X, ["y"] = Y };

    internal static WindowPlace? FromJson(JsonObject? json) =>
        json?["x"] is JsonValue a && a.TryGetValue<int>(out var x) && x is > -100_000 and < 100_000
        && json["y"] is JsonValue b && b.TryGetValue<int>(out var y) && y is > -100_000 and < 100_000
            ? new(x, y)
            : null;
}

/// <summary>
/// Follows the window while it is open, to tell where the player put it from where Windows did (WP-1). It is told of the
/// window once that has come to rest, so that the screens are up to date too.
/// </summary>
/// <param name="saved">What was saved before. It stays while the player moves nothing: its screen may only be off today.</param>
/// <param name="opened">The place that the window opened with, or null when it had none.</param>
public sealed class WindowTrail(WindowPlace? saved, WindowPlace? opened)
{
    private WindowPlace? _normal = opened;
    private ScreenArea? _on;
    private List<ScreenArea>? _screens;

    /// <summary>What to save when the window closes now.</summary>
    public WindowPlace? Saved { get; private set; } = saved;

    /// <param name="normal">Where the window is, or was last, while not maximized or minimized. Null when it never was.</param>
    /// <param name="maximizedOn">The screen it is maximized on, or null when it is not.</param>
    /// <param name="width">The width while not maximized, in units.</param>
    /// <param name="height">The height, likewise.</param>
    public void Look(WindowPlace? normal, ScreenArea? maximizedOn, IEnumerable<ScreenArea> screens, double width, double height)
    {
        List<ScreenArea> now = [.. screens.OrderBy(s => s.X).ThenBy(s => s.Y)];
        normal ??= _normal;
        var on = maximizedOn ?? normal?.ScreenIn(now, width);
        // The first look is where the window opened. Later, when a monitor comes, goes or changes, Windows moves the windows.
        if (_screens is not null && _screens.SequenceEqual(now))
        {
            // Windows can move a maximized window to another screen, and then the place before does not say which.
            if (maximizedOn is not null && maximizedOn != _on)
                Saved = normal?.ScreenIn(now, width) == maximizedOn ? normal : new(maximizedOn.X, maximizedOn.Y);
            // Opened maximized without a place, the first one after that is a move too, unless it is the middle.
            else if (normal != _normal && !(_normal is null && on is not null && normal!.IsMiddleOf(on, width, height)))
                Saved = normal;
        }
        (_normal, _on, _screens) = (normal, on, now);
    }
}
