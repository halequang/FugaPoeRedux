using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PoeRedux.ViewModels;
using PoeRedux.Views;

namespace PoeRedux;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow { DataContext = new MainWindowViewModel() };
            desktop.MainWindow = window;
            window.Opened += (_, _) => Program.Window?.Listen(() => Dispatcher.UIThread.InvokeAsync(window.BringToFront).GetTask());
        }
        base.OnFrameworkInitializationCompleted();
    }
}
