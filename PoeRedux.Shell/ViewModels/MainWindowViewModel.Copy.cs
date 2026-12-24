using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Taking the choices of one game along to the other. The CG rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    private static PoeGame OtherThan(PoeGame game) => game == PoeGame.PoE1 ? PoeGame.PoE2 : PoeGame.PoE1;

    // The last copy and the game that got it, until it is taken back or PoE Redux closes.
    private (ChoiceCopy Before, PoeGame Target)? _copy;
    private Notice? _copyNotice;

    public string CopyText => T($"Copy my choices to {WrongGameException.ShortName(OtherThan(Game))}…");

    public bool HasCopy => _copy is not null;
    public string UndoCopyText => _copy is { } copy ? T($"Undo the copy to {WrongGameException.ShortName(copy.Target)}") : T("Undo the copy");

    /// <summary>Whether the status bar offers to take the copy back: right after it. The menu does so for longer.</summary>
    public bool OffersCopyUndo => HasCopy && CanChoose && !OffersRepair && Notice is not null && ReferenceEquals(Notice, _copyNotice);

    /// <summary>What is copied, what is replaced and what is not (CG-3, CG-4).</summary>
    public static Phrase CopyQuestion(PoeGame from, int on)
    {
        var (source, target) = (WrongGameException.ShortName(from), WrongGameException.ShortName(OtherThan(from)));
        return T($"{target} gets these choices from {source}, in place of its own:")
            + "\n\u2022 " + T($"Which patches are on: {(on == 0 ? T("none, so they are turned off there too") : Patches(on))}")
            + "\n\u2022 " + T("The options of Camera, Minimap, Environment, Light and Screen Filters") + "\n\n"
            + T($"Not copied, because it fits only one game: the game file, mod lines and their colors, icons, unique items and lists of folders. {target} keeps its own.") + "\n\n"
            + T($"The game does not change until you click Apply in {target}.");
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task CopyChoicesAsync()
    {
        var (from, to) = (Game, OtherThan(Game));
        if (Window is null || StopForSearch(to))
            return;
        var name = WrongGameException.ShortName(to);
        if (!await Window.ConfirmAsync(T($"Copy your choices to {name}?"), CopyQuestion(from, SharedSelected(to)), T("Copy"), T("Cancel")))
            return;
        if (Game != from || !CanChoose)
            return;
        SaveSettings(); // takes the choices from the window
        _copy = (ChoiceCopy.Copy(_settings.For(from), _patches, _settings.For(to), _catalog(to)), to);
        Notice = _copyNotice = new Notice(NoticeKind.Success, T($"Your choices are copied to {name}. The game does not change until you apply them there."));
        SaveCopied();
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private void UndoCopy()
    {
        if (_copy is not { } copy || StopForSearch(copy.Target))
            return;
        SaveSettings();
        copy.Before.Undo(_settings.For(copy.Target));
        _copy = null;
        if (Game == copy.Target)
            LoadGame(Game);
        Notice = new Notice(NoticeKind.Success, T($"{WrongGameException.ShortName(copy.Target)} has its own choices again."));
        SaveCopied();
    }

    private int SharedSelected(PoeGame to)
    {
        var there = _catalog(to).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        return Items.Count(i => i.IsSelected && there.Contains(i.Id));
    }

    // A search switches patches by itself and goes by those that were on when it began (FB-8).
    private bool StopForSearch(PoeGame target)
    {
        if (_settings.For(target).Search is null)
            return false;
        Notice = new Notice(NoticeKind.Warning, T($"PoeRedux is still finding a patch in {WrongGameException.ShortName(target)}. End that search first."));
        return true;
    }

    private void SaveCopied()
    {
        _playerChanged = true;
        SaveSettings();
        foreach (var name in (string[])[nameof(HasCopy), nameof(UndoCopyText), nameof(OffersCopyUndo)])
            OnPropertyChanged(name);
    }
}
