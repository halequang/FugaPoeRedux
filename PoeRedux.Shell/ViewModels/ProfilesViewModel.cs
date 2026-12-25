using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>What the list of profiles needs from its window.</summary>
public interface IProfileWindow
{
    Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel);

    /// <summary>The file to import, or null.</summary>
    Task<string?> PickProfileAsync();

    /// <summary>Where to export to, or null. It asks before a file is replaced.</summary>
    Task<string?> PlaceForProfileAsync(string suggestedName);

    void Close();
}

/// <summary>One line of the list of profiles.</summary>
public sealed class ProfileRowViewModel(Profile profile, bool isInUse, int patches)
{
    public Profile Profile => profile;

    /// <summary>The window has the same choices now.</summary>
    public bool IsInUse => isInUse;
    public bool CanUse => !isInUse;

    public string Name => Title;
    internal Phrase Title => profile.IsBefore ? T("Before the switch") : Raw(profile.Name);

    public string About
    {
        get
        {
            var count = MainWindowViewModel.Patches(patches);
            return isInUse ? T($"{count}, the same as in the window") : count;
        }
    }

    // For a screen reader: every row has the same buttons.
    public string UseName => T($"Use {Title}");
    public string ExportName => T($"Export {Title}");
    public string DeleteName => T($"Delete {Title}");
}

/// <summary>The profiles of one game: save, use, export, import. The PF rules are in docs/product/requirements.md.</summary>
public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly PoeGame _game;
    private readonly GameSettings _settings;
    private readonly Func<PoeGame, List<IPatch>> _catalog;
    private readonly HashSet<string> _known;
    private readonly Action _save;
    private readonly Action<Profile> _use;

    /// <param name="settings">The choices of the window, already taken from it.</param>
    /// <param name="save">Writes the settings.</param>
    /// <param name="use">Switches the window to a profile.</param>
    public ProfilesViewModel(PoeGame game, GameSettings settings, Func<PoeGame, List<IPatch>> catalog, Action save, Action<Profile> use)
    {
        (_game, _settings, _catalog, _save, _use) = (game, settings, catalog, save, use);
        _known = catalog(game).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        ShowRows();
    }

    public IProfileWindow? Window { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    public partial IReadOnlyList<ProfileRowViewModel> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count > 0;

    public string Title => T($"Profiles for {WrongGameException.ShortName(_game)}");

    /// <summary>The name for the choices of the window.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveText), nameof(SaveTip))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string NewName { get; set; } = "";

    /// <summary>A name that is there already is replaced, and the button says so.</summary>
    public string SaveText => Existing is null ? T("Save") : T("Replace");

    public string SaveTip => !CanSave() ? T("Type a name first.")
        : Existing is { } old ? T($"Puts the choices in the window in place of those in {Raw(old.Name)}")
        : T("Saves the patches that are on, and all options");

    /// <summary>What the last click did, or why it did nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsProblem { get; private set; }

    public bool HasMessage => Message.Length > 0;

    private Profile? Existing => _settings.Profiles.Find(p => !p.IsBefore && Profile.SameName(p.Name, Profile.CleanName(NewName)));

    private void ShowRows() => Rows = [.. _settings.Profiles.Select(p => new ProfileRowViewModel(p, p.Matches(_settings), p.Selected.Count(_known.Contains)))];

    private void Say(Phrase text, bool problem = false) => (Message, IsProblem) = (text, problem);

    private void Changed(Phrase says)
    {
        _save();
        ShowRows();
        OnPropertyChanged(nameof(SaveText));
        OnPropertyChanged(nameof(SaveTip));
        Say(says);
    }

    private bool CanSave() => Profile.CleanName(NewName).Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        var name = Profile.CleanName(NewName);
        if (Existing is { } old)
            _settings.Profiles[_settings.Profiles.IndexOf(old)] = Profile.Of(_settings, old.Name);
        else
            _settings.Profiles.Add(Profile.Of(_settings, name));
        NewName = "";
        Changed(T($"Your choices are saved as {Raw(name)}."));
    }

    [RelayCommand]
    private void Use(ProfileRowViewModel row)
    {
        if (!row.CanUse)
            return;
        _use(row.Profile);
        Window?.Close(); // the status bar behind it says what happened
    }

    [RelayCommand]
    private async Task DeleteAsync(ProfileRowViewModel row)
    {
        if (Window is null || !await Window.ConfirmAsync(T($"Delete {row.Title}?"),
            T("The choices in the window and the game stay as they are."), T("Delete"), T("Cancel")))
            return;
        _settings.Profiles.Remove(row.Profile);
        Changed(T($"{row.Title} is deleted."));
    }

    [RelayCommand]
    private async Task ExportAsync(ProfileRowViewModel row)
    {
        if (Window is null || await Window.PlaceForProfileAsync($"{FileName(row.Name)} {_game}.json") is not { } path)
            return;
        try
        {
            await File.WriteAllTextAsync(path, ProfileFile.Write(row.Profile, row.Name, _game, _catalog(_game)));
            Say(T($"{row.Title} is exported as {Path.GetFileName(path)}."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(T("The file cannot be written there. Choose another folder."), problem: true);
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (Window is null || await Window.PickProfileAsync() is not { } path)
            return;
        byte[] bytes;
        try { bytes = await Task.Run(() => ProfileFile.ReadBytes(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(T("The file cannot be read."), problem: true);
            return;
        }
        var import = ProfileFile.Read(bytes, _game, _catalog(_game));
        if (import.Profile is not { } profile)
        {
            var other = _game == PoeGame.PoE1 ? PoeGame.PoE2 : PoeGame.PoE1;
            Say(import.Problem == ProfileProblem.OtherGame
                ? T($"This profile is for {WrongGameException.ShortName(other)}. Switch to {WrongGameException.ShortName(other)} to import it.")
                : T("This file is not a profile of PoeRedux."), problem: true);
            return;
        }
        profile = profile with { Name = Profile.FreeName(profile.Name, _settings.Profiles) };
        if (!await Window.ConfirmAsync(T("Add this profile?"), ImportQuestion(import, _game, profile.Name), T("Add"), T("Cancel")))
            return;
        _settings.Profiles.Add(profile);
        Changed(T($"{Raw(profile.Name)} is added. Click Use to switch to it."));
    }

    /// <summary>What is in the file, before it is kept (PF-5, PF-6, PF-8).</summary>
    public static Phrase ImportQuestion(ProfileImport import, PoeGame game, string name)
    {
        const int named = 5;
        const string line = "\n\u2022 ";
        var on = import.Patches;
        var text = T($"{Raw(name)}, for {WrongGameException.ShortName(game)}:")
            + line + (on.Count == 0 ? T("No patch is on") : T($"On: {Join(", ", on.Select(p => Known(p.Name)))}"))
            + line + (import.ChangedOptions == 0 ? T("All options are at their defaults") : T($"Options that differ from the defaults: {import.ChangedOptions}"));
        if (on.Where(p => p.Experimental).ToList() is { Count: > 0 } experimental)
            text += line + T($"Experimental, not for normal play: {Join(", ", experimental.Select(p => Known(p.Name)))}");
        if (import.LeftOut is { Count: > 0 } left)
        {
            var names = Join(", ", left.Take(named));
            text += line + T($"Left out, because it is not known here or not valid: {(left.Count > named ? T($"{names} and {left.Count - named} more") : names)}");
        }
        return text + "\n\n" + T("Nothing changes until you use the profile and click Apply.");
    }

    // Windows takes none of these in a name.
    private static string FileName(string name) => string.Concat(name.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c)).TrimEnd('.', ' ');
}
