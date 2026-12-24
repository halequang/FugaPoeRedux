using Avalonia.Controls;
using Avalonia.Threading;

namespace PoeRedux.Views;

/// <summary>The setup: the game, then its file.</summary>
public partial class SetupView : UserControl
{
    public SetupView()
    {
        InitializeComponent();
        // The button that led here is gone, and the keyboard needs a place to go on from.
        FocusWhenShown(GameStep, () => FirstGame);
        FocusWhenShown(FileStep, () => ContinueButton.IsEffectivelyEnabled ? ContinueButton : BrowseButton);
    }

    private static void FocusWhenShown(Control step, Func<Control> first) => step.PropertyChanged += (_, e) =>
    {
        if (e.Property == IsVisibleProperty && step.IsVisible)
            Dispatcher.UIThread.Post(() => first().Focus(), DispatcherPriority.Loaded);
    };
}
