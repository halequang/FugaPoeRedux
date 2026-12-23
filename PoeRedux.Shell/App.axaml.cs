using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PoeRedux.ViewModels;
using PoeRedux.Views;

namespace PoeRedux;

public partial class App : Application
{
    /// <summary>The player removed PoeRedux's files: only the file that the running app held open is left.</summary>
    internal static bool WasRemoved { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow { DataContext = new MainWindowViewModel() };
            desktop.MainWindow = window;
            window.Closed += (_, _) => WasRemoved = window.DataContext is MainWindowViewModel { IsRemoved: true };
#if DEBUG
            // With --data, to try what a crash leaves behind (TL-4).
            if (desktop.Args is ["--data", _, "--crash", ..])
                window.Opened += (_, _) => Dispatcher.UIThread.Post(() => throw new InvalidOperationException("A crash on purpose."));
#endif
            window.Opened += (_, _) => Program.Window?.Listen(() => Dispatcher.UIThread.InvokeAsync(window.BringToFront).GetTask());
        }
        base.OnFrameworkInitializationCompleted();
    }
}
