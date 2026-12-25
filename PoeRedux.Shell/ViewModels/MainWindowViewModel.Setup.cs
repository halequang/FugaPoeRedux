using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>What the setup shows.</summary>
public enum SetupStep { Closed, Game, File }

/// <summary>An install that the setup lists.</summary>
public sealed partial class SetupInstall(FoundInstall install, Action<FoundInstall> choose) : ObservableObject
{
    public FoundInstall Install => install;

    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    /// <summary>PoeRedux has a backup of it with patched files. False also means that nothing is known (SW-7).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mark))]
    public partial bool IsPatched { get; set; }

    /// <summary>What a screen reader adds to the path (SW-6).</summary>
    public string? Mark => IsPatched ? T("Patched with PoeRedux") : null;

    partial void OnIsChosenChanged(bool value)
    {
        if (value)
            choose(install);
    }
}

// The game, then its file. The WZ and HD rules are in docs/design/ui-ux-design.md, the SW rules in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    // The setup is not brought back for a game that the player only wants to look at, until the next start.
    private readonly HashSet<PoeGame> _lookedAround = [];

    // Installs that a search found since the start. Only they have a launcher (HD-4).
    private readonly List<FoundInstall> _found = [];

    // "Change" opened it: Back then closes it, instead of asking for the game (SW-4).
    private bool _changesFile;
    private int _setupSearch;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(LeaveSetupCommand), nameof(ContinueSetupCommand), nameof(ShowProfilesCommand))]
    [NotifyPropertyChangedFor(nameof(HasInstalls))]
    public partial SetupStep SetupStep { get; set; }

    /// <summary>The file in step 2. It becomes <see cref="GamePath"/> only with Continue, so that Back changes nothing (SW-4).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueSetupCommand))]
    public partial string SetupPath { get; set; } = "";

    /// <summary>The game that <see cref="SetupPath"/> is from, once it was looked at and when that is clear.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueSetupCommand))]
    public partial PoeGame? SetupFileGame { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SetupInstall> SetupInstalls { get; set; } = [];

    /// <summary>Whether the launchers are still being read.</summary>
    [ObservableProperty]
    public partial bool SetupLooks { get; set; }

    /// <summary>The running or last look for which of <see cref="SetupInstalls"/> are patched.</summary>
    public Task SetupMarks { get; private set; } = Task.CompletedTask;

    /// <summary>The running or last look at the file in step 2.</summary>
    public Task SetupCheck { get; private set; } = Task.CompletedTask;

    public bool ShowsSetup => SetupStep != SetupStep.Closed;

    /// <summary>Without Oodle no game file works, so this comes before the steps (WZ-5).</summary>
    public bool ShowsSetupProblem => ShowsSetup && OodleProblem is not null;

    public bool ShowsGameStep => SetupStep == SetupStep.Game && OodleProblem is null;
    public bool ShowsFileStep => SetupStep == SetupStep.File && OodleProblem is null;

    /// <summary>The game is chosen in the first step, and the switch in the header would ask the same twice.</summary>
    public bool ShowsGameSwitch => SetupStep != SetupStep.Game;

    public bool OffersLookAround => ShowsSetup && !_changesFile;

    public string FileStepText => _changesFile ? WrongGameException.LongName(Game) : T($"Step 2 of 2 · {WrongGameException.LongName(Game)}");

    /// <summary>What the search for installs came to (WZ-2), or null when it found none and the player has a file.</summary>
    public string? SetupFoundText => SetupLooks ? T("Looking for your installs…")
        : SetupInstalls.Count switch
        {
            0 when SetupPath.Trim().Length > 0 => null,
            0 => T("No install found. Browse for the game file."),
            1 => FoundText(SetupInstalls[0].Install),
            _ => T($"Found {SetupInstalls.Count} installs of {WrongGameException.ShortName(Game)}. Choose the one to patch."),
        };

    /// <summary>What is wrong with the file in step 2, or null (WZ-4).</summary>
    public string? SetupProblem => SetupPath.Trim() is not { Length: > 0 } path ? null
        : FileProblem(path) ?? (SetupFileGame is { } file && file != Game ? WrongGameException.TextFor(Game, file) : null);

    /// <summary>The button for a file of the other game.</summary>
    public string? SetupSwitchText => SetupFileGame is { } file && file != Game ? T($"Switch to {WrongGameException.ShortName(file)}") : null;

    /// <summary>The launcher of the chosen file, or null for a path that no search found (HD-4).</summary>
    public string? LauncherText => _found.Find(f => f.Path == GamePath.Trim()) is { } install ? LabelConverter.LabelOf(install) : null;

    public string PathText => GamePath.Trim() is { Length: > 0 } path ? path : ChooseGameText;

    /// <summary>All of the path, which the header may cut (HD-2), and what is wrong with it.</summary>
    public string PathTip => GamePath.Trim() is not { Length: > 0 } path ? PathProblem!
        : PathProblem is { } problem ? path + Environment.NewLine + problem : path;

    private static Phrase? FileProblem(string path) =>
        !GameIndex.IsSupported(path) ? T("This is not Content.ggpk or _.index.bin.")
        : !File.Exists(path) ? T("There is no file at this path.")
        : null;

    private static Phrase FoundText(FoundInstall install) => install.Launcher == "Standalone"
        ? T($"Found your standalone install of {WrongGameException.ShortName(install.Game)}.")
        : T($"Found your {install.Launcher} install of {WrongGameException.ShortName(install.Game)}.");

    // Settings that could not be read do not tell whether the game had a file. The search then fills it in as before,
    // because a choice of the player would replace those settings (SC-5).
    private bool NeverHadFile => GamePath.Trim().Length == 0 && !_settings.WasUnreadable;

    private void ShowSetupFor(PoeGame game, bool starts)
    {
        _changesFile = false;
        ShowStep(!NeverHadFile || _lookedAround.Contains(game) ? SetupStep.Closed : starts ? SetupStep.Game : SetupStep.File, "");
    }

    private void ShowStep(SetupStep step, string path)
    {
        SetupInstalls = [];
        SetupPath = path;
        SetupStep = step;
    }

    private void CloseSetup()
    {
        _changesFile = false;
        SetupStep = SetupStep.Closed;
    }

    private void LookForInstalls(bool forSetup)
    {
        if (_finder is null)
            return;
        SetupLooks = true;
        InstallSearch = FindInstallAsync(_finder, Game, GamePath, ++_setupSearch, forSetup);
    }

    private void ListInSetup(List<FoundInstall> installs)
    {
        SetupInstalls = [.. installs.Select(i => new SetupInstall(i, chosen => SetupPath = chosen.Path) { IsChosen = i.Path == SetupPath.Trim() })];
        SetupMarks = MarkPatchedAsync(SetupInstalls, Game);
        // Several: none is chosen for the player. A path that is there already is the player's.
        if (installs.Count == 1 && SetupPath.Trim().Length == 0)
            SetupPath = installs[0].Path;
    }

    // After the list is shown, so that it does not wait for the drive of the backups (SW-8).
    private static async Task MarkPatchedAsync(IReadOnlyList<SetupInstall> installs, PoeGame game)
    {
        try
        {
            var patched = await Task.Run(() => BackupStore.PatchedAmong(game, installs.Select(i => i.Install.Path)));
            foreach (var install in installs)
                install.IsPatched = patched.Contains(install.Install.Path);
        }
        catch (Exception)
        {
            // The mark is only a help: without it the list works as before.
        }
    }

    partial void OnSetupPathChanged(string value)
    {
        foreach (var install in SetupInstalls)
            install.IsChosen = install.Install.Path == value.Trim();
        CheckSetupFile();
    }

    private void CheckSetupFile()
    {
        SetupFileGame = null;
        var path = SetupPath.Trim();
        if (path.Length > 0 && OodleProblem is null && FileProblem(path) is null)
            SetupCheck = CheckSetupFileAsync(SetupCheck, path);
    }

    // One check at a time, as in CheckReplacedAsync.
    private async Task CheckSetupFileAsync(Task previous, string path)
    {
        await previous;
        await _replacedCheck;
        if (!ShowsSetup || path != SetupPath.Trim())
            return;
        try
        {
            var game = await Task.Run(() => GameIndex.FindGame(path));
            if (ShowsSetup && path == SetupPath.Trim())
                SetupFileGame = game;
        }
        catch (Exception)
        {
            // The check is only a convenience: Apply reports what is wrong with the game file.
        }
    }

    /// <summary>Step 1: the game. One that has a file already needs no second step (HD-1).</summary>
    [RelayCommand]
    private void ChooseGame(PoeGame game)
    {
        if (IsBusy || SetupStep != SetupStep.Game)
            return;
        _lookedAround.Remove(game);
        if (game != Game)
            SwitchGame(game);
        else
            SetupStep = SetupStep.File;
    }

    /// <summary>"Change" beside the path (SW-4).</summary>
    [RelayCommand(CanExecute = nameof(CanChoose))]
    private void ChangeFile()
    {
        _changesFile = true;
        ShowStep(SetupStep.File, GamePath.Trim());
        LookForInstalls(forSetup: true);
    }

    private bool CanLeaveSetup() => SetupStep == SetupStep.File;

    /// <summary>Back and Escape: they change nothing (SW-4).</summary>
    [RelayCommand(CanExecute = nameof(CanLeaveSetup))]
    private void LeaveSetup()
    {
        if (IsBusy)
            return;
        if (_changesFile)
            CloseSetup();
        else
            SetupStep = SetupStep.Game;
    }

    /// <summary>Shows the patches without a file (SW-2).</summary>
    [RelayCommand]
    private void LookAround()
    {
        _lookedAround.Add(Game);
        CloseSetup();
    }

    private bool CanContinueSetup() => SetupStep == SetupStep.File && SetupPath.Trim().Length > 0 && SetupProblem is null;

    /// <summary>Takes the file. Nothing is written into the game (SW-5).</summary>
    [RelayCommand(CanExecute = nameof(CanContinueSetup))]
    private void ContinueSetup()
    {
        if (IsBusy || !CanContinueSetup()) // the file may be gone since
            return;
        var path = SetupPath.Trim();
        CloseSetup();
        GamePath = path;
    }

    /// <summary>The file is the other game's: goes on with that game and this file. The game before keeps its own.</summary>
    [RelayCommand]
    private void SwitchSetupGame()
    {
        if (IsBusy || SetupSwitchText is null)
            return;
        var (path, file) = (SetupPath.Trim(), SetupFileGame!.Value);
        SaveSettings();
        _settings.For(file).Path = path;
        LoadGame(file);
        SaveSoon();
    }
}
