using Avalonia.Controls;
using Avalonia.Threading;

namespace PoeRedux.Views;

/// <summary>The search for the patch that breaks the game.</summary>
public partial class SearchBar : UserControl
{
    public SearchBar()
    {
        InitializeComponent();
        // The player opened it to paste. The box takes the focus only once it is laid out.
        ErrorBar.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && ErrorBar.IsVisible)
                Dispatcher.UIThread.Post(() => ErrorBox.Focus(), DispatcherPriority.Loaded);
        };
    }
}
