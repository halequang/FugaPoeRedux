using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PoeRedux.ViewModels;

namespace PoeRedux.Views;

/// <summary>Asks before a new version is installed, and says what it brings (UN-1 to UN-6). "Not now" has the focus.</summary>
public partial class UpdateDialog : Window
{
    public UpdateDialog() => InitializeComponent();

    public UpdateDialog(UpdateQuestion question) : this()
    {
        Title = TitleText.Text = question.Title;
        NotesText.Text = question.Notes;
        NotesPart.IsVisible = question.Notes is not null;
        MessageText.Text = question.Message;
        UpdateButton.Click += (_, _) => Close(UpdateAnswer.Update);
        NotNowButton.Click += (_, _) => Close(UpdateAnswer.NotNow);
        HideButton.Click += (_, _) => Close(UpdateAnswer.Hide);
        Opened += (_, _) => NotNowButton.Focus();
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close(UpdateAnswer.NotNow);
}
