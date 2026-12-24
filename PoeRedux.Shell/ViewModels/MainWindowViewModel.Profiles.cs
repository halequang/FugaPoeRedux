using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Named sets of choices. The PF rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    private Notice? _profileNotice;

    /// <summary>The tooltip of Profiles: what it does, or while it is off, why (MN-2).</summary>
    public string ProfilesTip => MenuTip(T("Saves your choices under a name, to switch to or to share"), needsBackup: false);

    // The setup would start again with the switch.
    private bool CanUseProfiles() => CanChoose && !ShowsSetup;

    [RelayCommand(CanExecute = nameof(CanUseProfiles))]
    private Task ShowProfiles()
    {
        if (Window is null)
            return Task.CompletedTask;
        SaveSettings(); // takes the choices from the window
        return Window.ShowProfilesAsync(new ProfilesViewModel(Game, _settings.For(Game), _catalog, SaveProfiles, UseProfile));
    }

    private void SaveProfiles()
    {
        _playerChanged = true;
        SaveSettings();
    }

    /// <summary>Changes the choices in the window. The game changes with the next Apply (PF-2).</summary>
    private void UseProfile(Profile profile)
    {
        if (!CanUseProfiles())
            return;
        SaveSettings();
        var (current, ownPath, quiet) = (Current?.Id, _ownPath, NeedsPlayer);
        var kept = profile.SwitchTo(_settings.For(Game));
        LoadGame(Game);
        _ownPath = ownPath;
        Current = Items.FirstOrDefault(i => i.Id == current) ?? Current;
        SaveProfiles();
        // It never takes the place of something that the player has to act on.
        if (quiet)
            return;
        var name = profile.IsBefore ? T("Before the switch") : Raw(profile.Name);
        var says = ApplyHighlighted ? T($"{name} is chosen. The game does not change until you click Apply.") : T($"{name} is chosen, and the game has it already.");
        Notice = _profileNotice = new Notice(NoticeKind.Success, kept
            ? says + " " + T("What you had before is in Profiles, as Before the switch.") : says);
    }
}
