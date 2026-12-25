using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PoeRedux.ViewModels;

namespace PoeRedux.Views;

/// <summary>The small window of a shortcut that applies the saved choices. The QA rules are in docs/product/requirements.md.</summary>
public partial class QuickApplyWindow : Window
{
    /// <summary>How long a success stays (QA-3).</summary>
    public static TimeSpan SuccessTime { get; set; } = TimeSpan.FromSeconds(5);

    private bool _closes, _closed;

    public QuickApplyWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (ViewModel is { } vm)
                Taskbar = new TaskbarProgress(vm.Model, new WindowsTaskbarButton(() => TryGetPlatformHandle()?.Handle ?? 0),
                    () => IsActive && WindowState != WindowState.Minimized, toldTheEnd: true);
        };
        Activated += (_, _) => Taskbar?.Seen();
        Opened += async (_, _) => await RunAsync();
        Closing += OnClosing;
        Closed += (_, _) => _closed = true;
    }

    /// <summary>What the button on the taskbar shows.</summary>
    public TaskbarProgress? Taskbar { get; private set; }

    private QuickApplyViewModel? ViewModel => DataContext as QuickApplyViewModel;

    private async Task RunAsync()
    {
        if (ViewModel is not { } vm)
            return;
        await vm.RunAsync();
        // How a run ended that could not be stopped any more is told, not hidden.
        if (_closes && vm.WasStopped)
        {
            Close();
            return;
        }
        // The result of this window: a missing file or a question ends it without an error of a run (TK-2).
        Taskbar?.End(vm.Result?.Kind);
        CloseButton.Focus();
        if (vm.Result is not { Kind: NoticeKind.Success })
            return;
        await Task.Delay(SuccessTime);
        if (!_closed)
            Close();
    }

    // Closing during the run stops it first, or waits while the game file is saved (QA-8). It asks nothing (QA-6).
    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (ViewModel is not { IsRunning: true } vm)
            return;
        e.Cancel = true;
        _closes |= vm.Stop();
    }

    /// <summary>The player opened PoeRedux while this runs.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
