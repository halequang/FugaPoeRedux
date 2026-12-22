using PoeRedux.Models;
using PoeRedux.Services;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The size of the window. The SC rules are in docs/product/requirements.md.</summary>
public sealed class WindowSizeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("poeredux-window-").FullName;

    public WindowSizeTests() => AppSettings.FilePath = Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData(1920, 1032, 1100, 720)] // room enough
    [InlineData(1092.8, 566.4, 1092.8, 566.4)] // 1366x768 at 125%, less the taskbar
    [InlineData(910, 472, 910, 472)] // smaller than the smallest size: still all of it on the screen
    public void The_window_is_never_larger_than_the_free_screen(double freeWidth, double freeHeight, double width, double height) => // SC-2
        Assert.Equal(new WindowSize(width, height, false), new WindowSize(1100, 720, false).Fit(1000, 540, freeWidth, freeHeight));

    [Fact]
    public void A_saved_size_below_the_smallest_is_raised() => // SC-1
        Assert.Equal(new WindowSize(1000, 540, true), new WindowSize(10, 10, true).Fit(1000, 540, 1920, 1032));

    [Fact]
    public void The_size_is_remembered() // SC-4
    {
        new AppSettings { Game = PoeGame.PoE2, Window = new(1234.5, 700, true) }.Save();

        Assert.Equal(new WindowSize(1234.5, 700, true), AppSettings.Load().Window);

        new AppSettings().Save();
        Assert.Null(AppSettings.Load().Window);
    }

    [Theory]
    [InlineData("""{"game":"PoE2"}""")] // from 1.2.4
    [InlineData("""{"game":"PoE2","window":5}""")]
    [InlineData("""{"game":"PoE2","window":{"width":"x","height":700}}""")]
    [InlineData("""{"game":"PoE2","window":{"width":-5,"height":700}}""")]
    [InlineData("""{"game":"PoE2","window":{"width":1e300,"height":700}}""")]
    [InlineData("""{"game":"PoE2","window":{"height":700,"maximized":true}}""")]
    public void A_missing_or_wrong_size_is_ignored_and_the_rest_is_kept(string json)
    {
        File.WriteAllText(AppSettings.FilePath, json);

        var settings = AppSettings.Load();

        Assert.Null(settings.Window);
        Assert.Equal(PoeGame.PoE2, settings.Game);
    }
}
