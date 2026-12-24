using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// The search for the patch that breaks the game. The FB rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    public static readonly Phrase SearchingText = T("Stop the search first. Your choices are kept.");

    private bool _notSure;

    /// <summary>The search for this game, or null when none runs.</summary>
    public PatchSearch? Search => _settings.For(Game).Search;

    public bool IsSearching => Search is not null;

    /// <summary>Whether patches, options and the game file can be changed (FB-8).</summary>
    public bool CanChoose => !IsBusy && !IsSearching;

    private IEnumerable<PatchItemViewModel> Suspicious => Items.Where(i => i.IsSelected && !i.Patch.NothingChosen);

    // The game is patched and a patch is on (ST-6). Whether something else asks for attention is up to Offer.
    private bool CanSearch => CanChoose && HasBackup && ApplyProblem is null && Suspicious.Any();

    /// <summary>Whether the panel asks about the game.</summary>
    public bool SearchAsks => Search is { InGame: true, Step: not SearchStep.Found };

    public bool SearchFound => Search is { Step: SearchStep.Found };

    /// <summary>The button that writes this round into the game, or null when it is there.</summary>
    public string? SearchApplyText => Search switch
    {
        null or { InGame: true } or { Step: SearchStep.Found } => null,
        { Step: SearchStep.Again } => T("Apply again"),
        { Testing.Count: 0 } => T("Take the patches out"),
        _ => T("Apply this round"),
    };

    public string SearchTitle => Search switch
    {
        null => "",
        { Step: SearchStep.Found } => T("Found it"),
        { Step: SearchStep.Again } => T("Problem in the game?"),
        var s => T($"Finding the patch: round {s.Round}"),
    };

    public string SearchText
    {
        get
        {
            if (Search is not { } s)
                return "";
            var suspect = s.Suspects.Count == 1 ? NameOf(s.Suspects[0]) : "";
            if (s.Step == SearchStep.Found)
                return T($"The problem comes with {suspect} and is gone without it.");
            if (!s.InGame)
                return s.Step == SearchStep.Again
                    ? T("Close the game and verify its files in your launcher. Then click Apply again. Often that is enough. If not, PoeRedux finds the patch in a few rounds.")
                    : T("Close the game. Then write this round into the game. Your choices are kept.");
            var what = s.Step switch
            {
                SearchStep.Again => T("Your patches are in the game again."),
                SearchStep.Without => T("No patch is in the game now."),
                SearchStep.Alone => T($"Only {suspect} is in the game now."),
                SearchStep.Others => T($"All patches but {suspect} are in the game now."),
                _ => s.Testing.Count == 1 ? T($"1 of {s.Suspects.Count} suspected patches is in the game now.")
                    : T($"{s.Testing.Count} of {s.Suspects.Count} suspected patches are in the game now."),
            };
            return what + " " + (_notSure ? T("Play a little longer, where you saw the problem. Is it still there?") : T("Start the game. Is the problem still there?"))
                + " " + T("Close the game before you answer.");
        }
    }

    private string NameOf(string id) => Items.FirstOrDefault(i => i.Id == id)?.Name ?? id;

    private void RefreshSearch()
    {
        foreach (var name in (string[])[nameof(Search), nameof(IsSearching), nameof(CanChoose), nameof(SearchAsks), nameof(SearchFound), nameof(SearchApplyText),
            nameof(SearchTitle), nameof(SearchText), nameof(BackupText), nameof(StatusText), nameof(ShownStatus), nameof(StatusKind), nameof(DetailsText)])
            OnPropertyChanged(name);
        ApplyCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
        DeleteBackupCommand.NotifyCanExecuteChanged();
        CheckBackupCommand.NotifyCanExecuteChanged();
        RemoveFilesCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
        CopyChoicesCommand.NotifyCanExecuteChanged();
        UndoCopyCommand.NotifyCanExecuteChanged();
        ShowProfilesCommand.NotifyCanExecuteChanged();
    }

    // A search of other choices, as an older version may have left them, or of another install is of no use.
    private void DropStaleSearch()
    {
        if (Search is { } s && !(s.IsFor(GamePath.Trim()) && s.Chosen.All(id => Items.Any(i => i.IsSelected && i.Id == id))))
            _settings.For(Game).Search = null;
        _notSure = false;
        ForgetError(); // of the game file from before
        RefreshSearch();
    }

    [RelayCommand]
    private void StartSearch()
    {
        if (!OffersSearch)
            return;
        _playerChanged = true;
        AsksForError = false;
        _notSure = false;
        _settings.For(Game).Search = PatchSearch.Start(GamePath.Trim(), Suspicious.Select(i => i.Id));
        Notice = null;
        SaveSettings(); // the choices, before the first round (FB-6)
        RefreshSearch();
    }

    /// <summary>Writes this round into the game.</summary>
    [RelayCommand]
    private async Task SearchApplyAsync()
    {
        if (IsBusy || Search is not { InGame: false } s || (s.Step != SearchStep.Again && !await IsSameGameAsync(s)))
            return;
        await WriteRoundAsync(s);
    }

    [RelayCommand]
    private Task ProblemThere() => AnswerAsync(true);

    [RelayCommand]
    private Task ProblemGone() => AnswerAsync(false);

    [RelayCommand]
    private Task NotSure() => AnswerAsync(null);

    private async Task AnswerAsync(bool? there)
    {
        // An answer about other files than this round's is worth nothing.
        if (IsBusy || !SearchAsks || Search is not { } s || !await IsSameGameAsync(s))
            return;
        _notSure = there is null;
        Notice = null;
        if (there is not { } answer)
        {
            RefreshSearch();
            return;
        }
        var end = s.Answer(answer);
        SaveSettings();
        RefreshSearch();
        switch (end)
        {
            case SearchEnd.Fixed:
                EndSearch(new Notice(NoticeKind.Success, T("Good. Verifying the game files and applying again was enough.")));
                break;
            case SearchEnd.NotPatches:
                EndSearch(new Notice(NoticeKind.Warning, T("The problem does not come from PoeRedux: it is there without patches too.") + ToApply()));
                break;
            case SearchEnd.Several:
                EndSearch(new Notice(NoticeKind.Warning, T("More than one patch is involved, so none can be named.") + ToApply()));
                break;
            case null when !SearchFound:
                await WriteRoundAsync(s);
                break;
        }
    }

    private async Task WriteRoundAsync(PatchSearch s)
    {
        _again = SearchApplyAsync; // it looks again whether this round is still the one to write
        var note = $"{s.Step}, round {s.Round}, suspected: {string.Join(", ", s.Suspects)}";
        var settings = _settings.For(Game);
        if (s.Testing.Count == 0)
        {
            // Without a backup there is nothing to take out, as when the player verified the files.
            if ((!HasBackup && LostFiles == 0) || (await RestoreGameAsync(note) && !HasBackup && LostFiles == 0))
                s.Applied([], s.GameBundles);
        }
        else
        {
            // Those with nothing chosen do nothing, but else they would wait for an Apply at the end.
            var patches = Items.Where(i => i.IsSelected && (s.Testing.Contains(i.Id) || i.Patch.NothingChosen)).Select(i => i.Patch).ToList();
            if (await ApplyPatchesAsync(patches, note))
                s.Applied(settings.Applied?.Ids ?? [], BackupStore.Find(Game, GamePath.Trim())?.GameBundles);
        }
        _notSure = false;
        SaveSettings();
        // The round says what to do now. What went wrong stays.
        if (s.InGame && Notice is { Kind: NoticeKind.Success })
            Notice = null;
        RefreshSearch();
    }

    // Reads the game, and starts over or repeats the round when it is not what the round wrote.
    private async Task<bool> IsSameGameAsync(PatchSearch s)
    {
        IsBusy = true;
        Stage = T("Looking at the game…");
        ProgressIsIndeterminate = true;
        var (path, game) = (GamePath.Trim(), Game);
        try
        {
            await _replacedCheck; // it has the game file open
            var check = await Task.Run(() => GameIndex.Check(path, game));
            _backup = check.Backup;
            ShowBackup();
            if (check.State == InstallState.Unfinished)
            {
                State = check.State;
                return false;
            }
            return !SearchSaw(check);
        }
        catch (Exception e)
        {
            Notice = ErrorNotice(e, path);
            return false;
        }
        finally
        {
            IsBusy = false;
            Stage = Phrase.Empty;
            RefreshSearch();
        }
    }

    /// <summary>Whether the game is not what the running round wrote. Then the search starts over (FB-9), or repeats the round.</summary>
    private bool SearchSaw(InstallCheck check)
    {
        // The first round is about to be written, to whatever the game is now.
        if (Search is not { Step: not SearchStep.Found } s || (s.Step == SearchStep.Again && !s.InGame))
            return false;
        if (s.GameBundles is { } bundles && bundles != check.GameBundles)
        {
            s.Restart();
            Notice = new Notice(NoticeKind.Warning, T("The game was updated, so the search starts over."));
        }
        else if (s.InGame && check.Replaced > 0)
        {
            s.Repeat();
            Notice = new Notice(NoticeKind.Warning, T("Your launcher put its own files back. This round has to be applied again."));
        }
        else
        {
            return false;
        }
        SaveSettings();
        RefreshSearch();
        return true;
    }

    /// <summary>Ends the search. The choices are still those from before (FB-6).</summary>
    [RelayCommand]
    private void StopSearch()
    {
        if (!IsBusy && IsSearching)
            EndSearch(new Notice(NoticeKind.Success, T("The search was stopped.") + ToApply()));
    }

    /// <summary>Turns the found patch off and ends the search.</summary>
    [RelayCommand]
    private void LeaveOff()
    {
        if (IsBusy || !SearchFound || Items.FirstOrDefault(i => i.Id == Search!.Suspects[0]) is not { } found)
            return;
        found.IsSelected = false;
        EndSearch(new Notice(NoticeKind.Success, T($"{NameOf(found.Patch)} is off.") + ToApply()));
    }

    private Phrase ToApply()
    {
        RefreshWaiting();
        return SelectedCount > 0 && ApplyHighlighted ? " " + T("Click Apply to put your choices into the game.") : Phrase.Empty;
    }

    private void EndSearch(Notice? notice)
    {
        _settings.For(Game).Search = null;
        _notSure = false;
        SaveSettings();
        RefreshWaiting();
        if (notice is not null)
            Notice = notice;
        RefreshSearch();
    }

    /// <summary>Shows a search without a game, for the drawn window and tests.</summary>
    public void ShowSearch(PatchSearch? search)
    {
        _settings.For(Game).Search = search;
        RefreshSearch();
    }
}
