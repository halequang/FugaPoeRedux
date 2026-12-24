using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using PoeRedux.Services;

namespace PoeRedux.Views;

/// <summary>Who made this version, the project it is based on, and that project's license (GS-4).</summary>
public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        VersionText.Text = GitHubUpdateChecker.GetCurrentVersion();
        using var license = new StreamReader(AssetLoader.Open(new Uri("avares://PoeRedux/Assets/LICENSE.txt")));
        LicenseText.Text = license.ReadToEnd();
        Opened += (_, _) => CloseButton.Focus();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
