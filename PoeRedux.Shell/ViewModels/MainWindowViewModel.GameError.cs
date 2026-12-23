using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// "Problem in the game?" first asks for the game's own error. The NF rules are in docs/product/logs-and-crashes.md.
public partial class MainWindowViewModel
{
    public static readonly Phrase AskForErrorText = T("Did the game show an error? Type or paste its text here.");

    private GameError? _error;

    // The patch that "Leave it off" turned off here, so that only this can be undone.
    private PatchItemViewModel? _leftOff;

    /// <summary>Whether the panel for the game's error is open.</summary>
    [ObservableProperty]
    public partial bool AsksForError { get; set; }

    /// <summary>What the player typed. It stays when the panel closes, for the next report (NF-7).</summary>
    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    /// <summary>Whether the search for a bad patch can start. In the open panel also after a preset, whose Undo has the place in the status bar.</summary>
    public bool OffersSearch => Offer == StatusOffer.Search || (Offer == StatusOffer.Undo && AsksForError && CanSearch);

    /// <summary>Whether the status bar shows "Problem in the game?": not while its panel is open.</summary>
    public bool OffersHelp => OffersSearch && !AsksForError;

    public bool HasErrorAnswer => _error is not null;

    public string ErrorTitle => _error?.File ?? T("Problem in the game?");

    public string ErrorHelp => _error is null ? AskForErrorText : ErrorAnswer(_error);

    /// <summary>The button that starts the search by trying patches.</summary>
    public string SearchInsteadText => HasErrorAnswer ? T("Search for the patch") : T("There was no error");

    /// <summary>The button that turns the one patch off, or on again, or null when there is nothing to do.</summary>
    public string? LeaveErrorText => ErrorPatch is not { } item ? null
        : item.IsSelected ? T($"Leave {item.Name} off")
        : item == _leftOff ? T("Undo") : null;

    private PatchItemViewModel? ErrorPatch => _error is { Patches: [var id] } ? Items.FirstOrDefault(i => i.Id == id) : null;

    // Never that a patch is the cause, only that it changed the file (NF-5).
    private Phrase ErrorAnswer(GameError error) => error switch
    {
        { File: null } => T("No file name found. Copy the whole text of the error, or search for the patch."),
        { IsPatched: false } => T("PoeRedux did not change this file. Another patched file can still be the cause: search for the patch."),
        { Patches: [] } => T("PoeRedux changed this file. Verify the game files, then apply again."),
        { Patches: [var id] } => T($"{PhraseOf(id)} changed this file. Verify the game files, then apply again. If the error comes back, leave {PhraseOf(id)} off."),
        { Patches: var ids } => T($"{Join(", ", ids.SkipLast(1).Select(PhraseOf))} and {PhraseOf(ids[^1])} changed this file. Verify the game files, then apply again. If the error comes back, search for the patch."),
    };

    // Not NameOf, which is in the language of the window: a report is in English.
    private Phrase PhraseOf(string id) => Known(Items.FirstOrDefault(i => i.Id == id)?.Patch.Name ?? id);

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
