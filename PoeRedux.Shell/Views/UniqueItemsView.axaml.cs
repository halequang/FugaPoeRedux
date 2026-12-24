using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using PoeRedux.ViewModels;

namespace PoeRedux.Views;

public partial class UniqueItemsView : UserControl
{
    public UniqueItemsView() => InitializeComponent();

    private async void OnPasteClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not UniqueItemsViewModel items || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;
        try
        {
            var text = await clipboard.TryGetTextAsync();
            // A run or another panel can have started while the other program answered.
            if (DataContext == items && IsEffectivelyEnabled)
                items.Paste(text);
        }
        catch (Exception)
        {
            items.PasteFailed(); // another program can hold the clipboard
        }
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not UniqueItemsViewModel items || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;
        try
        {
            await clipboard.SetTextAsync(items.NamesToCopy);
            items.Copied(true);
        }
        catch (Exception)
        {
            items.Copied(false);
        }
    }
}
