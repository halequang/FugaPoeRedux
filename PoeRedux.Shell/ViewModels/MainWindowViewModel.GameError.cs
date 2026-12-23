using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;

namespace PoeRedux.ViewModels;

// "Problem in the game?" first asks for the game's own error. The NF rules are in docs/product/logs-and-crashes.md.
public partial class MainWindowViewModel
{
    public const string AskForErrorText = "Did the game show an error? Type or paste its text here.";

    private GameError? _error;

    // The patch that "Leave it off" turned off here, so that only this can be undone.
    private PatchItemViewModel? _leftOff;

    /// <summary>Whether the panel for the game's error is open.</summary>
    [ObservableProperty]
    public partial bool AsksForError { get; set; }

    /// <summary>What the player typed. It stays when the panel closes, for the next report (NF-7).</summary>
    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    /// <summary>Whether the status bar offers "Problem in the game?".</summary>
    public bool OffersHelp => OffersSearch && !AsksForError;

    public bool HasErrorAnswer => _error is not null;

    public string ErrorTitle => _error?.File ?? "Problem in the game?";

    public string ErrorHelp => _error is null ? AskForErrorText : ErrorAnswer(_error);

    /// <summary>The button that starts the search by trying patches.</summary>
    public string SearchInsteadText => HasErrorAnswer ? "Search for the patch" : "There was no error";

    /// <summary>The button that turns the one patch off, or on again, or null when there is nothing to do.</summary>
    public string? LeaveErrorText => ErrorPatch is not { } item ? null
        : item.IsSelected ? $"Leave {item.Name} off"
        : item == _leftOff ? "Undo" : null;

    private PatchItemViewModel? ErrorPatch => _error is { Patches: [var id] } ? Items.FirstOrDefault(i => i.Id == id) : null;

    // Never that a patch is the cause, only that it changed the file (NF-5).
    private string ErrorAnswer(GameError error) => error switch
    {
        { File: null } => "No file name found. Copy the whole text of the error, or search for the patch.",
        { IsPatched: false } => "PoeRedux did not change this file. Another patched file can still be the cause: search for the patch.",
        { Patches: [] } => "PoeRedux changed this file. Verify the game files, then apply again.",
        { Patches: [var id] } => $"{NameOf(id)} changed this file. Verify the game files, then apply again. If the error comes back, leave {NameOf(id)} off.",
        { Patches: var ids } => $"{string.Join(", ", ids.SkipLast(1).Select(NameOf))} and {NameOf(ids[^1])} changed this file. "
            + "Verify the game files, then apply again. If the error comes back, search for the patch.",
    };

    [RelayCommand]
    private void AskForError()
    {
        if (OffersSearch)
            AsksForError = true;
    }

    [RelayCommand]
    private void CloseError() => AsksForError = false;

    private bool CanReadError() => !string.IsNullOrWhiteSpace(ErrorText);

    [RelayCommand(CanExecute = nameof(CanReadError))]
    private void ReadError() => SetError(GameError.Read(ErrorText, _backup));

    /// <summary>Only changes the switch: the game changes with the next Apply (NF-6).</summary>
    [RelayCommand]
    private void LeaveErrorPatch()
    {
        if (!CanChoose || LeaveErrorText is null || ErrorPatch is not { } item)
            return;
        _leftOff = item.IsSelected ? item : null;
        item.IsSelected = !item.IsSelected;
        OnPropertyChanged(nameof(LeaveErrorText));
    }

    // An answer is about the text it was given for, and about the files of that moment.
    partial void OnErrorTextChanged(string value)
    {
        SetError(null);
        ReadErrorCommand.NotifyCanExecuteChanged();
    }

    partial void OnAsksForErrorChanged(bool value)
    {
        // The report may still need the answer, but the next opening asks again.
        if (value)
            SetError(null);
    }

    private void ForgetError()
    {
        AsksForError = false;
        ErrorText = "";
    }

    /// <summary>Shows an answer without a game, for the drawn window.</summary>
    internal void ShowError(GameError error) => SetError(error);

    private void SetError(GameError? error)
    {
        (_error, _leftOff) = (error, null);
        foreach (var name in (string[])[nameof(HasErrorAnswer), nameof(ErrorTitle), nameof(ErrorHelp), nameof(LeaveErrorText), nameof(SearchInsteadText)])
            OnPropertyChanged(name);
    }
}
