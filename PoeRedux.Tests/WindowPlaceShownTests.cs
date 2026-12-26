using Avalonia.Controls;
using Avalonia.Threading;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using System.Reflection;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>
/// The place in the real window without a screen: there is one of 1920 x 1280, at 100 percent. The WP rules are in
/// docs/product/window-additions.md.
/// </summary>
[Collection(SpokenTests.Window)]
public sealed class WindowPlaceShownTests(SpokenTests.Session session)
{
    private static void Again(Action<MainWindow> test)
    {
        var window = new MainWindow { DataContext = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null) };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            test(window);
        }
        finally { window.Close(); }
    }

    [Fact]
    public Task It_opens_where_it_was_closed() => session.Run((window, _) => // WP-1
    {
        window.SaveState();
        Assert.Null(AppSettings.Load().Place);

        window.Position = new(120, 90);
        Dispatcher.UIThread.RunJobs();
        window.SaveState();
        Assert.Equal(new WindowPlace(120, 90), AppSettings.Load().Place);
        Again(w => Assert.Equal((120, 90), (w.Position.X, w.Position.Y)));
        Assert.Equal(new WindowPlace(120, 90), AppSettings.Load().Place);
    });

    [Fact]
    public Task Off_the_screen_it_opens_in_the_middle_and_the_place_stays() => session.Run((window, vm) => // WP-2
    {
        vm.WindowPlace = new(-2000, 100);
        vm.SaveSettings();
        Again(w => Assert.Equal((410, 280), (w.Position.X, w.Position.Y)));
        Assert.Equal(new WindowPlace(-2000, 100), AppSettings.Load().Place);
    });

    [Fact]
    public Task Closed_while_minimized_it_opens_as_it_was_before() => session.Run((window, _) => // WP-1
    {
        window.Position = new(120, 90);
        window.Width = 1300;
        Dispatcher.UIThread.RunJobs();
        void Minimize()
        {
            window.WindowState = WindowState.Minimized;
            window.Position = new(-32000, -32000); // as Windows does
            Dispatcher.UIThread.RunJobs();
            window.SaveState();
        }
        Minimize();
        Assert.Equal(new WindowSize(1300, 720, false), AppSettings.Load().Window);
        Assert.Equal(new WindowPlace(120, 90), AppSettings.Load().Place);

        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        Minimize();
        Assert.Equal(new WindowSize(1300, 720, true), AppSettings.Load().Window);
        Assert.Equal(new WindowPlace(120, 90), AppSettings.Load().Place);
        Again(w => Assert.Equal(WindowState.Maximized, w.WindowState));
    });

    // Two screens cannot be made up here, so this only shows that the second try ends with the right window.
    [Theory] // WP-3
    [InlineData(false)]
    [InlineData(true)]
    public Task The_second_try_ends_with_the_saved_window(bool maximized) => session.Run((_, vm) =>
    {
        vm.WindowPlace = new(120, 90);
        vm.WindowSize = new(1300, 800, maximized);
        vm.SaveSettings();
        Again(w =>
        {
            typeof(MainWindow).GetMethod("MoveTo", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(w, [new ScreenArea(0, 0, 1920, 1280, 2, true), new WindowPlace(120, 90)]);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((1300, 800, 1000, 540), (w.Width, w.Height, w.MinWidth, w.MinHeight));
            Assert.Equal((120, 90), (w.Position.X, w.Position.Y));
            Assert.Equal(maximized, w.WindowState == WindowState.Maximized);
        });
        Assert.Equal((new WindowPlace(120, 90), new WindowSize(1300, 800, maximized)), (AppSettings.Load().Place, AppSettings.Load().Window));
    });
}
