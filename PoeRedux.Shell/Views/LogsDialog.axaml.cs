using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PoeRedux.Services;
using PoeRedux.ViewModels;

namespace PoeRedux.Views;

/// <summary>Shows what ran and the log of each run (LW-1 to LW-7).</summary>
public partial class LogsDialog : Window
{
    private readonly Action<string> _open = _ => { };

    public LogsDialog() => InitializeComponent();

    /// <param name="open">Opens a folder or a page.</param>
    public LogsDialog(LogsViewModel logs, Action<string> open) : this()
    {
        DataContext = logs;
        _open = open;
        FolderButton.IsVisible = Directory.Exists(RunLog.LogDirectory);
        Opened += (_, _) =>
        {
            // The chosen row, so that the arrow keys go through the list.
            if (logs.Chosen is { } chosen)
            {
                RunList.ScrollIntoView(chosen);
                RunList.ContainerFromItem(chosen)?.Focus();
            }
            else
                CloseButton.Focus();
        };
    }

    private void OnFolderClick(object? sender, RoutedEventArgs e) => _open(RunLog.LogDirectory);

    private async void OnReportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LogsViewModel logs)
            await new ReportDialog(logs.MakeReport(), () => _open(MainWindowViewModel.IssuePage)).ShowDialog(this);
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
