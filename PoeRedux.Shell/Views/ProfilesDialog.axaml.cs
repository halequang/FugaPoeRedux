using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using PoeRedux.ViewModels;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Views;

/// <summary>The profiles of a game (PF-1 to PF-8).</summary>
public partial class ProfilesDialog : Window, IProfileWindow
{
    public ProfilesDialog() => InitializeComponent();

    public ProfilesDialog(ProfilesViewModel profiles) : this()
    {
        DataContext = profiles;
        profiles.Window = this;
        Opened += (_, _) => NameBox.Focus();
    }

    private static FilePickerFileType[] Types => [new FilePickerFileType(T("Profile of PoeRedux")) { Patterns = ["*.json"] }];

    public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) =>
        new ConfirmDialog(title, message, confirm, cancel).ShowDialog<bool>(this);

    public async Task<string?> PickProfileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = T("Choose a profile"), AllowMultiple = false, FileTypeFilter = Types });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PlaceForProfileAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Export the profile"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = Types,
            ShowOverwritePrompt = true,
        });
        return file?.TryGetLocalPath();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
