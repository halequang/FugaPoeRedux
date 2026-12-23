using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace PoeRedux.Views;

public partial class ColorModsView : UserControl
{
    private const double RoomForPreview = 480;

    public ColorModsView()
    {
        InitializeComponent();
        // Every line of the list shows its color too, so the preview is what a short window can do without.
        SizeChanged += (_, e) => Preview.IsVisible = e.NewSize.Height >= RoomForPreview;
        // A click on a group in a line's menu sets the group (the button's command) and closes the menu.
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { Classes: var classes } button && classes.Contains("menuitem"))
                button.FindLogicalAncestorOfType<Popup>()?.Close();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }
}
