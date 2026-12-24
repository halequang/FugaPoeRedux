using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>The part of a screen without the taskbar, in pixels, and how many pixels one unit of the window has there.</summary>
public sealed record ScreenArea(int X, int Y, int Width, int Height, double Scaling, bool IsPrimary)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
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

    /// <summary>What to save when the window closes (WP-1).</summary>
    /// <param name="saved">What is saved now. It stays while the player moved nothing: its screen may only be off today.</param>
    /// <param name="opened">Where the window opened, or null when it opened maximized without a place.</param>
    /// <param name="last">Where it was last while not maximized or minimized, or null when it never was.</param>
    /// <param name="maximizedOn">The screen it is maximized on, or null when it is not.</param>
    public static WindowPlace? ToSave(WindowPlace? saved, WindowPlace? opened, WindowPlace? last, ScreenArea? maximizedOn,
        IReadOnlyList<ScreenArea> screens, double width)
    {
        // Windows can move a maximized window to another screen, and then the place before does not say which.
        if (maximizedOn is not null)
        {
            var home = (last ?? opened) is { } place ? place.ScreenIn(screens, width) : screens.FirstOrDefault(s => s.IsPrimary);
            if (home != maximizedOn)
                return new(maximizedOn.X, maximizedOn.Y);
        }
        return last is null || last == opened ? saved : last;
    }

    internal JsonObject ToJson() => new() { ["x"] = X, ["y"] = Y };

    internal static WindowPlace? FromJson(JsonObject? json) =>
        json?["x"] is JsonValue a && a.TryGetValue<int>(out var x) && x is > -100_000 and < 100_000
        && json["y"] is JsonValue b && b.TryGetValue<int>(out var y) && y is > -100_000 and < 100_000
            ? new(x, y)
            : null;
}
