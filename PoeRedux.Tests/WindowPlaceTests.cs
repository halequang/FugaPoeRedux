using PoeRedux.Models;
using PoeRedux.Services;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Where the window opens. The WP rules are in docs/product/window-additions.md.</summary>
public sealed class WindowPlaceTests : IDisposable
{
    // The taskbar takes 48 units of the main screen. The left one is 150 percent.
    private static readonly ScreenArea Main = new(0, 0, 1920, 1032, 1, true);
    private static readonly ScreenArea Left = new(-2880, 0, 2880, 1620, 1.5, false);
    private static readonly ScreenArea[] Both = [Main, Left];
    private const double Width = 1100;

    private readonly string _folder = Directory.CreateTempSubdirectory("poeredux-place-").FullName;

    public WindowPlaceTests() => AppSettings.FilePath = Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    private static WindowPlace? Open(WindowPlace place, params ScreenArea[] screens) =>
        place.ScreenIn(screens, Width) is { } screen ? place.Within(screen, Width) : null;

    [Fact]
    public void It_opens_on_the_screen_where_it_was() // WP-1, WP-3
    {
        Assert.Equal(Left, new WindowPlace(-2000, 100).ScreenIn(Both, Width));
        Assert.Equal(new WindowPlace(-2000, 100), Open(new(-2000, 100), Both));
        Assert.Equal(new WindowPlace(300, 200), Open(new(300, 200), Both));
        // Over both screens, it is on the one with the larger part.
        Assert.Equal(Main, new WindowPlace(-300, 100).ScreenIn(Both, Width));
        Assert.Equal(Left, new WindowPlace(-1300, 100).ScreenIn(Both, Width));
    }

    [Theory] // WP-2
    [InlineData(-2000, 100)] // the left screen is gone
    [InlineData(1920, 100)] // just beside
    [InlineData(300, -48)] // only the part below the title bar would show
    [InlineData(300, 1032)] // behind the taskbar
    [InlineData(-32000, -32000)] // where Windows puts minimized windows
    public void Off_every_screen_it_opens_in_the_middle(int x, int y) => Assert.Null(Open(new(x, y), Main));

    [Theory] // WP-2: the whole title bar is in reach
    [InlineData(1500, 100, 820, 100)]
    [InlineData(-1000, 100, 0, 100)]
    [InlineData(300, 1020, 300, 984)]
    [InlineData(300, -20, 300, 0)]
    [InlineData(300, 700, 300, 700)] // the bottom may stay below the screen
    public void A_title_bar_that_is_partly_off_moves_in(int x, int y, int newX, int newY) =>
        Assert.Equal(new WindowPlace(newX, newY), Open(new(x, y), Main));

    [Fact]
    public void The_scaling_of_the_screen_counts() // WP-3
    {
        // 1100 units are 1650 pixels there.
        Assert.Equal(new WindowPlace(-1650, 100), Open(new(-1600, 100), Left));
        // A window as wide as the screen starts at its left edge.
        Assert.Equal(new WindowPlace(0, 0), new WindowPlace(500, 0).Within(new(0, 0, 1000, 700, 1, true), 1000));
    }

    [Fact]
    public void Only_a_move_is_saved() // WP-1
    {
        WindowPlace opened = new(410, 156), saved = new(-2000, 100), moved = new(50, 60);
        Assert.Null(WindowPlace.ToSave(null, opened, opened, null, Both, Width));
        Assert.Equal(moved, WindowPlace.ToSave(null, opened, moved, null, Both, Width));
        // The screen of the saved place is only off today, so the place is kept.
        Assert.Equal(saved, WindowPlace.ToSave(saved, opened, opened, null, [Main], Width));
    }

    [Fact]
    public void A_maximized_window_keeps_its_screen() // WP-1
    {
        WindowPlace onMain = new(410, 156), onLeft = new(-2000, 100);
        // On the screen where it was before: its place there is kept.
        Assert.Null(WindowPlace.ToSave(null, onMain, onMain, Main, Both, Width));
        Assert.Equal(onLeft, WindowPlace.ToSave(null, onMain, onLeft, Left, Both, Width));
        // Moved to another screen while maximized, also when it never had another state.
        Assert.Equal(new WindowPlace(-2880, 0), WindowPlace.ToSave(null, onMain, onMain, Left, Both, Width));
        Assert.Equal(new WindowPlace(-2880, 0), WindowPlace.ToSave(null, null, null, Left, Both, Width));
        Assert.Equal(new WindowPlace(0, 0), WindowPlace.ToSave(onLeft, onLeft, null, Main, Both, Width));
        // Opened maximized and left so.
        Assert.Null(WindowPlace.ToSave(null, null, null, Main, Both, Width));
        Assert.Equal(onLeft, WindowPlace.ToSave(onLeft, onLeft, null, Left, Both, Width));
    }

    [Fact]
    public void The_place_is_remembered_beside_the_size() // WP-1, WP-4
    {
        new AppSettings { Window = new(1200, 700, false), Place = new(-2000, 100) }.Save();
        var settings = AppSettings.Load();
        Assert.Equal((new WindowPlace(-2000, 100), new WindowSize(1200, 700, false)), (settings.Place, settings.Window));

        new AppSettings().Save();
        Assert.Null(AppSettings.Load().Place);
        Assert.DoesNotContain("windowPlace", File.ReadAllText(AppSettings.FilePath));
    }

    [Theory] // WP-4
    [InlineData("5")]
    [InlineData("""{"x":1}""")]
    [InlineData("""{"x":"1","y":2}""")]
    [InlineData("""{"x":1.5,"y":2}""")]
    [InlineData("""{"x":2000000000,"y":2}""")]
    public void A_wrong_place_is_ignored_and_the_rest_is_kept(string place)
    {
        File.WriteAllText(AppSettings.FilePath, $$"""{"version":1,"game":"PoE2","window":{"width":1200,"height":700},"windowPlace":{{place}}}""");
        var settings = AppSettings.Load();
        Assert.Equal((null, PoeGame.PoE2, 1200d), (settings.Place, settings.Game, settings.Window!.Width));
        Assert.Contains(settings.Ignored, i => i.StartsWith("windowPlace", StringComparison.Ordinal));
    }
}
