using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using System.ComponentModel;
using System.Diagnostics;

namespace PoeRedux;

public partial class App : Application
{
    /// <summary>The player removed PoeRedux's files: only the file that the running app held open is left.</summary>
    internal static bool WasRemoved { get; private set; }

    /// <summary>The game that a shortcut applies the saved choices to, or null for the main window (QA-1).</summary>
    internal static Models.PoeGame? QuickGame { get; set; }

    /// <summary>What the process returns after such a run (QA-4).</summary>
    internal static int? QuickExitCode { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime quick && QuickGame is { } game)
        {
            var model = new QuickApplyViewModel(game, openApp: OpenApp);
            var window = new QuickApplyWindow { DataContext = model };
            quick.MainWindow = window;
            QuickExitCode = 1;
            window.Closed += (_, _) => QuickExitCode = model.ExitCode;
            model.AppOpened += window.Close;
            // Its result may say to open PoeRedux, and nothing runs any more that two copies could disturb.
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(QuickApplyViewModel.Result))
                    Program.Window?.Dispose();
            };
            window.Opened += (_, _) => Program.Window?.Listen(() => Dispatcher.UIThread.InvokeAsync(window.BringToFront).GetTask());
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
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

    // Another copy with the main window. The result is showing, so this one has given up its lock.
    private static bool OpenApp()
    {
        if (System.Environment.ProcessPath is not { } exe)
            return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, StartArguments.ToOpen) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
            return process is not null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; } // the exe is gone, and the result stays
    }
}
