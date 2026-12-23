using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Views;

/// <summary>Shows a whole report before it is copied. Nothing is sent, and the issue page opens empty (RP-4, RP-6).</summary>
public partial class ReportDialog : Window
{
    private readonly Action _openIssuePage = () => { };

    public ReportDialog() => InitializeComponent();

    public ReportDialog(string report, Action openIssuePage) : this()
    {
        ReportText.Text = report;
        _openIssuePage = openIssuePage;
        Opened += (_, _) => CopyButton.Focus();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            await Clipboard!.SetTextAsync(ReportText.Text);
            CopyButton.Content = T("Copied").ToString();
        }
        catch (Exception)
        {
            // Another program can hold the clipboard.
            Hint.Text = T("The text could not be copied. Click into it, then press Ctrl+A and Ctrl+C.");
        }
    }

    private void OnIssueClick(object? sender, RoutedEventArgs e) => _openIssuePage();

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
