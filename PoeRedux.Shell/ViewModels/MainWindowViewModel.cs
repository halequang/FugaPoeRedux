using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Collections.ObjectModel;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>What the view model needs from the window.</summary>
public interface IWindowServices
{
    /// <param name="startFolder">The folder the dialog opens in, or null for the system's choice.</param>
    Task<string?> PickGameFileAsync(string? startFolder);
    Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel);
    void Open(string pathOrUrl);

    /// <summary>Asks before a new version is installed.</summary>
    async Task<UpdateAnswer> AskUpdateAsync(UpdateQuestion question) =>
        await ConfirmAsync(question.Title, question.Message, T("Update"), T("Not now")) ? UpdateAnswer.Update : UpdateAnswer.NotNow;

    /// <summary>Saves the choices and the window size now, for the program that is about to start.</summary>
    void SaveState() { }

    /// <summary>Closes the window, and the app with it.</summary>
    void Close() { }

    /// <summary>Shows the text of a report, to read and to copy.</summary>
    /// <param name="issuePage">The page for a new issue.</param>
    Task ShowReportAsync(string report, string issuePage) => Task.CompletedTask;

    /// <summary>Shows who made this version, what it is based on, and the license (GS-4).</summary>
    Task ShowAboutAsync() => Task.CompletedTask;

    /// <summary>Shows what ran, with the log of each run.</summary>
    Task ShowLogsAsync(LogsViewModel logs) => Task.CompletedTask;

    /// <summary>Shows the profiles of the game (PF-1).</summary>
    Task ShowProfilesAsync(ProfilesViewModel profiles) => Task.CompletedTask;
}

public enum UpdateAnswer
{
    NotNow,
    Update,
    /// <summary>Not this version: its button goes away until the next one (UN-6).</summary>
    Hide,
}

/// <summary>What is asked before a new version is installed.</summary>
/// <param name="Notes">What the version changes, or null when the release has no text (UN-5).</param>
public sealed record UpdateQuestion(string Title, string? Notes, string Message);

/// <summary>The kinds of buttons that the status bar can offer beside Restore original.</summary>
public enum StatusOffer
{
    None,
    /// <summary>Stops a check of the backup.</summary>
    Stop,
    /// <summary>Finishes what the last run was writing when it stopped, and a report when it ended with an error.</summary>
    Repair,
    /// <summary>A report, and for a missing or blocked Oodle also the way to solve it.</summary>
    Report,
    /// <summary>Removes the read-only attribute from the game files and runs again.</summary>
    ReadOnly,
    /// <summary>Apply again or leave it, after the game replaced patched files.</summary>
    Replaced,
    /// <summary>Switches to the game that the file is from.</summary>
    SwitchGame,
    /// <summary>A new version, after a patch found nothing.</summary>
    Update,
    /// <summary>Takes back the choices that were just copied to the other game.</summary>
    UndoCopy,
    /// <summary>Takes back the preset that was just chosen.</summary>
    Undo,
    /// <summary>The search for the patch that breaks the game.</summary>
    Search,
}

public partial class MainWindowViewModel : ObservableObject
{
    private readonly AppSettings _settings = AppSettings.Load();
    private List<IPatch> _patches = [];
    private bool _switchingGame;
    private BackupStore? _backup;
    private Notice? _replacedNotice;

    // From the last check: patched files that the game still loads.
    private int _stillPatched;
    private bool _applyingWillNotHelp;
    private Task _replacedCheck = Task.CompletedTask;

    private readonly GameFinder? _finder;
    private Notice? _foundNotice;

    // The settings were damaged. A notice about replaced files waits until the player did something (SR-3).
    private Notice? _settingsNotice;
    private bool _settingsLossTold;
    private bool _fillingIn;

    // The last Apply or Restore of each game (FR-4), and the one that a switch of game brought back.
    private readonly Dictionary<PoeGame, Notice> _results = [];
    private Notice? _returnedNotice;
    private string? _likelyFolder;
    private bool _searchLogged;

    // The path to keep for this game when the chosen file turns out to be the other game's.
    private string _ownPath = "";

    private readonly Func<OodleProblem?> _checkOodle;
    private readonly Func<PoeGame, List<IPatch>> _catalog;

    /// <summary>How long after the last change the choices are saved (SC-1). Dragging a color restarts it.</summary>
    public static TimeSpan SaveDelay { get; set; } = TimeSpan.FromSeconds(1.5);

    private readonly Timer _saveTimer;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _savePending;
    private bool _playerChanged;
    private bool _saveProblemShown;

    public MainWindowViewModel() : this(checkForUpdate: true, GameFinder.Current, updater: AppUpdater.Current) { }

    /// <param name="finder">Looks for the game file when there is none, or null to never look.</param>
    /// <param name="checkOodle">Replaces <see cref="OodleCheck.Run()"/> in tests.</param>
    /// <param name="catalog">Replaces <see cref="PatchCatalog.Create"/> in tests.</param>
    /// <param name="updater">Installs new versions, or null to only open their page.</param>
    /// <param name="update">Replaces the question to GitHub in tests.</param>
    /// <param name="quick">For a shortcut: the game to apply to, whatever game the window showed last.</param>
    public MainWindowViewModel(bool checkForUpdate, GameFinder? finder = null, Func<OodleProblem?>? checkOodle = null, Func<PoeGame, List<IPatch>>? catalog = null,
        AppUpdater? updater = null, Func<Task<GitHubUpdateChecker.UpdateInfo?>>? update = null, PoeGame? quick = null)
    {
        _updater = updater;
        _catalog = catalog ?? PatchCatalog.Create;
        _finder = finder;
        // Try works whenever Apply does, so it follows every change of it.
        ApplyCommand.CanExecuteChanged += (_, _) => TryCommand.NotifyCanExecuteChanged();
        _saveTimer = new Timer(_ => { if (_ui is null) SavePendingNow(); else _ui.Post(_ => SavePendingNow(), null); });
        Phrase.Language = _settings.Language ?? Phrase.SystemLanguage;
        // Before anything opens a game file.
        _checkOodle = checkOodle ?? OodleCheck.Run;
        CheckOodle();
        var last = _settings.Game;
        LoadGame(quick ?? last);
        _settings.Game = last; // a shortcut does not change what the window opens with
        CrashCheck = quick is null ? ShowCrashAsync() : Task.CompletedTask; // that is for the window to tell
        _askForUpdate = update ?? (() => GitHubUpdateChecker.CheckForUpdatesAsync(GitHubUpdateChecker.Owner, GitHubUpdateChecker.Repository));
        if (checkForUpdate)
            UpdateCheck = LookForUpdateAsync(_askForUpdate);
    }

    /// <summary>The running or last look at the chosen game file.</summary>
    public Task InstallCheck => _replacedCheck;

    /// <summary>The look for a crash of the last start.</summary>
    public Task CrashCheck { get; }

    // Once, and after the checks of the game: what they found goes first, and then the crash is told at the next start (TL-5).
    internal async Task ShowCrashAsync()
    {
        if (RunLog.UnreadCrash() is not { } text)
            return;
        await InstallSearch;
        await _replacedCheck;
        if (IsBusy || OodleProblem is not null || (Notice is not null && Notice != _foundNotice))
            return;
        Notice = _crashNotice = new Notice(NoticeKind.Warning, text);
        RunLog.CrashWasRead();
    }

    /// <summary>The running or last search for installs.</summary>
    public Task InstallSearch { get; private set; } = Task.CompletedTask;

    /// <summary>The installs to choose from, when there are several and no game file is chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInstalls), nameof(InstallsText))]
    public partial IReadOnlyList<FoundInstall> Installs { get; set; } = [];

    public bool HasInstalls => Installs.Count > 0 && !ShowsSetup;

    public string InstallsText => T($"Found {Installs.Count} installs of {WrongGameException.ShortName(Game)}. Choose the one to patch.");

    public IWindowServices? Window { get; set; }

    /// <summary>The saved size of the window. The window sets it before <see cref="SaveSettings"/>.</summary>
    public WindowSize? WindowSize
    {
        get => _settings.Window;
        set => _settings.Window = value;
    }

    /// <summary>The saved place of the window, set like <see cref="WindowSize"/>.</summary>
    public WindowPlace? WindowPlace
    {
        get => _settings.Place;
        set => _settings.Place = value;
    }

    public ObservableCollection<PatchGroupViewModel> Groups { get; } = [];
    private IEnumerable<PatchItemViewModel> Items => Groups.SelectMany(g => g.Items);

    public PoeGame Game { get; private set; }

    public bool IsPoe1
    {
        get => Game == PoeGame.PoE1;
        set { if (value) SwitchGame(PoeGame.PoE1); }
    }

    public bool IsPoe2
    {
        get => Game == PoeGame.PoE2;
        set { if (value) SwitchGame(PoeGame.PoE2); }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PathProblem), nameof(ApplyProblem), nameof(BackupText), nameof(StatusText), nameof(ShownStatus))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RestoreCommand), nameof(RepairCommand), nameof(LeaveItCommand))]
    public partial string GamePath { get; set; } = "";

    [ObservableProperty]
    public partial PatchItemViewModel? Current { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RestoreCommand), nameof(LeaveItCommand), nameof(DeleteBackupCommand), nameof(CheckBackupCommand), nameof(BrowseCommand), nameof(RemoveFilesCommand), nameof(ReportCommand), nameof(UpdateCommand), nameof(CheckVersionCommand), nameof(ShowLogsCommand), nameof(CreateShortcutCommand), nameof(CopyChoicesCommand), nameof(UndoCopyCommand), nameof(ShowProfilesCommand), nameof(RepairCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanChoose), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(HasDetails), nameof(CanReport), nameof(AsksAboutReplaced), nameof(OffersReleases), nameof(OffersUpdate), nameof(OffersCopyUndo), nameof(OffersRepair))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(ShownStatus))] public partial Phrase Stage { get; set; } = Phrase.Empty;
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial double ProgressMax { get; set; } = 1;
    [ObservableProperty] public partial bool ProgressIsIndeterminate { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusKind), nameof(CanReport), nameof(ShownStatus), nameof(HasDetails), nameof(AsksAboutReplaced), nameof(OffersReleases), nameof(OffersUpdate), nameof(OffersCopyUndo), nameof(DetailsText))] public partial Notice? Notice { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(RepairCommand), nameof(LeaveItCommand), nameof(DeleteBackupCommand), nameof(CheckBackupCommand))]
    [NotifyPropertyChangedFor(nameof(BackupText), nameof(HasBackup), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(DetailsText), nameof(WrongGameText), nameof(SwitchText), nameof(ApplyProblem))]
    public partial int PatchedFiles { get; set; }

    /// <summary>What Delete backup frees, or 0 when that is not known.</summary>
    [ObservableProperty] public partial long BackupBytes { get; set; }

    /// <summary>Patched files whose originals are gone, after Delete backup.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackupText), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(DetailsText))]
    public partial int LostFiles { get; set; }

    /// <summary>Patched files whose archive is not in the backup folder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackupText), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(DetailsText))]
    public partial int MissingFiles { get; set; }

    /// <summary>The button for a new version, or null for none. A hidden version is still offered where a patch needs it (KO-1).</summary>
    public string? UpdateText => _update is null || VersionOf(_update) == _settings.HiddenUpdate ? null : T($"Update {VersionOf(_update)}");

    /// <summary>The look for a new version at the start; tests wait for it. Nothing else does (KO-4).</summary>
    public Task UpdateCheck { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the last Apply found nothing for a patch, and a newer version may (KO-1).</summary>
    public bool OffersUpdate => !IsBusy && _update is not null && Notice is { NeedsUpdate: true };

    // What the look found, also when this is the newest version, and the version that the window offers.
    private GitHubUpdateChecker.UpdateInfo? _latest;
    private GitHubUpdateChecker.UpdateInfo? _update;
    private readonly AppUpdater? _updater;
    private readonly Func<Task<GitHubUpdateChecker.UpdateInfo?>> _askForUpdate;

    /// <summary>GitHub is being asked for the newest version, at the start or from the menu (CU-3).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckVersionCommand))]
    public partial bool IsLookingForUpdate { get; private set; }

    /// <summary>Closing is safe although <see cref="IsBusy"/>: only a download is lost.</summary>
    public bool IsDownloading { get; private set; }

    public const string ReleasesPage = $"https://github.com/{GitHubUpdateChecker.Owner}/{GitHubUpdateChecker.Repository}/releases";

    /// <summary>Where a report goes (RP-6). GitHub shows it only while issues are turned on in the settings of the project.</summary>
    public const string IssuePage = $"https://github.com/{GitHubUpdateChecker.Owner}/{GitHubUpdateChecker.Repository}/issues/new";

    public bool HasBackup => PatchedFiles > 0;

    public string BackupText => BackupState;

    private Phrase BackupState => PatchedFiles switch
    {
        _ when State == InstallState.PatchedElsewhere => PatchedElsewhereException.Text,
        _ when State == InstallState.MaybePatched => MaybePatchedException.Text,
        _ when State == InstallState.Unfinished => UnfinishedRunException.Text,
        _ when MissingFiles > 0 => T($"Part of the backup is missing: {Files(MissingFiles)} cannot be restored. Verify the game files in your launcher."),
        _ when LostFiles > 0 => HasBackup ? T($"{Files(PatchedFiles + LostFiles)} patched, {LostFiles:N0} without a backup") : T($"{Files(LostFiles)} patched, no backup"),
        _ when Search is { } search => T($"Finding the patch: round {search.Round}"),
        // The app has not looked at any game files yet, so it cannot say they are untouched (WO-4).
        0 when GamePath.Trim().Length == 0 => ChooseGameText,
        0 => T("Game files untouched"),
        1 => T("1 file patched, backed up"),
        _ => T($"{PatchedFiles:N0} files patched, backed up"),
    };

    /// <summary>The status bar line: the running stage, else what keeps the app from working, else the last result, else the backup state.</summary>
    public string StatusText => Status;

    // Without Oodle that problem stays in view, but an answer that was asked for is told before it.
    private Phrase Status => IsBusy ? Stage
        : OodleProblem is { } problem ? (ShowsVersionAnswer ? Notice!.Text + ". " + problem.Text : problem.Text)
        : Notice?.Text ?? BackupState;

    /// <summary>
    /// What a screen reader announces: how a run ended, with what the dot says by its color (SP-3). During a run it stays
    /// the same, because each change is read aloud, and there are too many stages (SP-2).
    /// </summary>
    public string SpokenStatus => StatusKind switch
    {
        "busy" => T("Working"),
        "warning" => T($"Warning: {StatusText}"),
        "error" => T($"Error: {StatusText}"),
        _ => StatusText,
    };

    /// <summary>Whether <see cref="StatusText"/> fits into the status bar. The window measures it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownStatus), nameof(HasDetails))]
    public partial bool StatusFits { get; set; } = true;

    private Notice? ShownNotice => OodleProblem is null ? Notice : null;

    /// <summary>What the status bar shows: all of <see cref="StatusText"/>, or its start when it does not fit (FR-1).</summary>
    public string ShownStatus => IsBusy || StatusFits ? StatusText : ShownNotice?.Short ?? Status.Edit(Notice.FirstSentence);

    // Another notice, such as one about replaced files, may stand in the place of the last result.
    private Notice? HiddenResult => _results.GetValueOrDefault(Game) is { } result && result != ShownNotice ? result : null;

    public bool HasDetails => !IsBusy && (!StatusFits || HiddenResult is not null);

    /// <summary>Everything there is to read, with the last result of this game (FR-1, FR-4).</summary>
    public string DetailsText => Everything;

    private Phrase Everything => (ShownNotice?.Details ?? Status)
        + (HiddenResult is { } result ? Environment.NewLine + Environment.NewLine + T($"Last result: {result.Details}") : Phrase.Empty);

    /// <summary>The color of the status dot: busy, success, warning, error or idle.</summary>
    public string StatusKind => IsBusy ? "busy"
        : OodleProblem is not null ? "error"
        : Notice is { } n ? n.Kind switch { NoticeKind.Warning => "warning", NoticeKind.Error => "error", _ => "success" }
        : LostFiles > 0 || MissingFiles > 0 || State != InstallState.Known ? "warning" : HasBackup ? "success" : "idle";

    private Notice? _crashNotice;

    /// <summary>Whether the status bar offers a report: after an error or a crash (RP-1). Details always does.</summary>
    public bool CanReport => StatusKind == "error" || (!IsBusy && Notice is not null && Notice == _crashNotice);

    /// <summary>What the player can add to an issue, in English for those who read it (LG-6). Nothing is sent (RP-4).</summary>
    /// <param name="log">The name of the log to add in place of the newest, or null (LW-5).</param>
    public string MakeReport(string? log = null) => new ProblemReport(Game, GamePath.Trim(), [.. Items.Where(i => i.IsSelected).Select(i => i.Patch)],
        PatchedFiles, LostFiles, OodleProblem is { } problem ? $"{Everything.English}{Environment.NewLine}{problem.Error}" : Everything.English,
        ErrorText, _error is null ? null : ErrorAnswer(_error).English, log).ToString();

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task Report() => Window?.ShowReportAsync(MakeReport(), IssuePage) ?? Task.CompletedTask;

    /// <summary>Whether the notice about replaced files shows, with its buttons Apply again and Leave it (UP-1).</summary>
    public bool AsksAboutReplaced => !IsBusy && !IsSearching && _replaced > 0 && Notice is not null && ReferenceEquals(Notice, _replacedNotice);

    /// <summary>Whether that notice also links to the releases, because only a new version can help (LL-4).</summary>
    public bool OffersReleases => AsksAboutReplaced && _applyingWillNotHelp;

    /// <summary>
    /// The one kind of button beside Restore original (ST-5): what the state needs, and only when nothing does, the
    /// search for a bad patch.
    /// </summary>
    public StatusOffer Offer => IsChecking ? StatusOffer.Stop
        : IsBusy ? StatusOffer.None
        : OffersClearReadOnly ? StatusOffer.ReadOnly
        : OffersRepair && !ShowsSetup ? StatusOffer.Repair
        : CanReport ? StatusOffer.Report
        : ShowsSetup ? StatusOffer.None
        : AsksAboutReplaced ? StatusOffer.Replaced
        : SwitchText is not null ? StatusOffer.SwitchGame
        : OffersUpdate ? StatusOffer.Update
        : OffersCopyUndo ? StatusOffer.UndoCopy
        : CanUndoPreset ? StatusOffer.Undo
        : CanSearch ? StatusOffer.Search
        : StatusOffer.None;

    public int SelectedCount => Items.Count(i => i.IsSelected);

    // Files of the install that the game replaced, from the check when it opens. Every applied patch then waits (AS-4).
    private int _replaced;
    private bool _knowsApplied;

    /// <summary>
    /// Whether the Apply button stands out: something waits, or nothing is known about this install. It always works,
    /// because applying again is how patches return after a game update (AS-3).
    /// </summary>
    public bool ApplyHighlighted => !_knowsApplied || Items.Any(i => i.Waits);

    /// <summary>Marks the rows whose choices are not in the game yet, by what the last Apply to this install put there.</summary>
    private void RefreshWaiting()
    {
        var applied = PathProblem is null && GamePath.Trim() is { Length: > 0 } path ? _settings.For(Game).Applied : null;
        _knowsApplied = false;
        foreach (var item in Items)
        {
            bool? waits = null;
            try { waits = applied?.Waits(item.Patch, item.IsSelected, GamePath.Trim(), _replaced > 0); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { } // a path being typed
            _knowsApplied |= waits is not null;
            item.Waits = waits ?? false;
        }
        OnPropertyChanged(nameof(ApplyHighlighted));
        RefreshFilter();
        RefreshBasic();
    }

    public string ApplyText => SelectedCount switch
    {
        0 => T("Apply"),
        1 => T("Apply 1 patch"),
        _ => T($"Apply {SelectedCount} patches"),
    };

    /// <summary>Why no game file can be opened on this PC, or null when it can. Apply and Restore are off until then.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusKind), nameof(CanReport), nameof(ShownStatus), nameof(HasDetails), nameof(DetailsText), nameof(PathProblem), nameof(ApplyProblem), nameof(NeedsRuntime), nameof(CanRetryOodle))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RestoreCommand), nameof(RepairCommand), nameof(LeaveItCommand))]
    public partial OodleProblem? OodleProblem { get; set; }

    public bool NeedsRuntime => OodleProblem is { NeedsRuntime: true };

    /// <summary>Whether the user can solve it while the app is open.</summary>
    public bool CanRetryOodle => OodleProblem is { NeedsRuntime: true } or { Denied: true };

    private void CheckOodle()
    {
        OodleProblem = _checkOodle();
        if (OodleProblem is null)
            return;
        using var log = RunLog.Start("start", _settings.Game.ToString());
        log.Line(OodleProblem.Text.English);
        log.Line("looked for oo2core.dll in: " + OodleCheck.Folders);
        log.Line("error: " + OodleProblem.Error);
    }

    [RelayCommand]
    private void OpenRuntimePage() => Window?.Open(OodleCheck.RuntimePage);

    /// <summary>Checks again, for a user who installed the runtime or allowed the file while the app was open.</summary>
    [RelayCommand]
    private void RetryOodle()
    {
        CheckOodle();
        if (OodleProblem is { } problem)
        {
            // The same text again would look as if the button did nothing.
            if (problem.NeedsRuntime)
                OodleProblem = problem with { Text = T("The Visual C++ runtime is still missing. Install the X64 version.") };
            else if (problem.Denied)
                OodleProblem = problem with { Text = T($"Still blocked. {problem.Text}") };
            return;
        }
        LoadCurrentSettings();
        RefreshBackup();
        CheckReplaced();
        CheckSetupFile();
    }

    /// <summary>Why the game file cannot be used, or null when it can.</summary>
    public string? PathProblem => OodleProblem?.Text ?? (
        GamePath.Trim() is var path && path.Length == 0 ? T("Choose Content.ggpk (standalone client) or Bundles2\\_.index.bin (Steam, Epic).")
        : FileProblem(path));

    /// <summary>The game the chosen file is from, once it was looked at and when that is clear.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WrongGameText), nameof(SwitchText), nameof(ApplyProblem))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial PoeGame? FileGame { get; set; }

    /// <summary>Why the chosen game does not fit the file, or null when it does.</summary>
    public string? WrongGameText => WrongGame;

    private Phrase? WrongGame => FileGame is not { } file || file == Game ? null
        : HasBackup ? T($"This is a {WrongGameException.LongName(file)} file, patched as {WrongGameException.ShortName(Game)}. Click Restore original, then switch to {WrongGameException.ShortName(file)}.")
        : WrongGameException.TextFor(Game, file);

    /// <summary>The button that switches to the file's game. What was patched under this one is restored first.</summary>
    public string? SwitchText => WrongGameText is null || HasBackup ? null : T($"Switch to {WrongGameException.ShortName(FileGame!.Value)}");

    public static readonly Phrase ChooseGameText = T("Choose the game file");
    public static readonly Phrase BusyText = T("Wait until PoeRedux is done.");
    public static readonly Phrase NoPatchText = T("Turn on at least one patch.");
    public static readonly Phrase TakeOutText = " " + T("To take patches out, click Restore original.");
    public static readonly Phrase NothingToRestoreText = T("There is nothing to restore.");
    public static readonly Phrase NoBackupText = T("There is no backup for this game file.");

    /// <summary>The tooltip of Apply: while it is off, the first reason that holds (WO-2, WO-3), else null.</summary>
    public string? ApplyTip => CanApply() ? null
        : IsBusy ? BusyText
        : IsSearching ? SearchingText
        : ApplyProblem ?? (ShowsSetup ? ChooseGameText : null) ?? NoPatchText + (HasBackup ? TakeOutText : Phrase.Empty);

    /// <summary>The tooltip of Try: what it does, or while it is off, why. It is off when Apply is, for the same reasons (WO-2).</summary>
    public string? TryTip => CanApply() ? T("Shows what Apply would change, without changing anything") : ApplyTip;

    /// <summary>The tooltip of Restore original: what it does, or while it is off, why (WO-2).</summary>
    public string RestoreTip => CanRestore() ? T("Puts the backed-up originals back into the game and deletes the backup")
        : IsBusy ? BusyText
        : PathProblem ?? StateProblem ?? NothingToRestoreText;

    /// <summary>The tooltip of Delete backup: what it does, or while it is off, why (WO-2).</summary>
    public string DeleteTip => State == InstallState.Unfinished && !IsBusy && !IsSearching ? UnfinishedRunException.Text
        : MenuTip(BackupBytes > 0 ? T($"Deletes the originals and frees {SizeOf(BackupBytes)}. Restore original will no longer work.")
            : T("Deletes the originals. Restore original will no longer work."), needsBackup: true);

    /// <summary>The tooltip of Check the backup: what it does, or while it is off, why (MN-2).</summary>
    public string CheckTip => MenuTip(T("Reads every original and changes nothing"), needsBackup: true);

    /// <summary>The tooltip of Copy report: what it does, or while it is off, why (MN-2).</summary>
    public string ReportTip => IsBusy ? BusyText : T("Shows a text for a bug report first");

    /// <summary>The tooltip of Logs: what it does, or while it is off, why (MN-2).</summary>
    public string LogsTip => IsBusy ? BusyText : T("Shows what PoeRedux did and how it ended");

    /// <summary>The tooltip of Remove PoeRedux's files: what it does, or while it is off, why (MN-2).</summary>
    public string RemoveTip => MenuTip(T("Restores the originals and deletes PoeRedux's files. It asks first."), needsBackup: false);

    /// <summary>The tooltip of Check for a new version: what it does, or while it is off, why (MN-2).</summary>
    public string VersionTip => IsBusy ? BusyText : IsLookingForUpdate ? LookingText : T("Asks GitHub for the newest version of PoeRedux");

    private string MenuTip(Phrase does, bool needsBackup) =>
        IsBusy ? BusyText : IsSearching ? SearchingText : needsBackup && !HasBackup ? NoBackupText : does;

    // They depend on most of the window's state.
    private static readonly string[] FollowEveryChange =
        [nameof(ApplyTip), nameof(TryTip), nameof(RestoreTip), nameof(DeleteTip), nameof(CheckTip), nameof(ReportTip), nameof(RemoveTip), nameof(VersionTip), nameof(LogsTip), nameof(ShortcutText), nameof(ShortcutTip), nameof(ProfilesTip), nameof(OffersCrashLog), nameof(Offer),
            nameof(OffersSearch), nameof(OffersHelp), nameof(OffersStart), nameof(OffersRoundStart), nameof(StartText), nameof(SpokenStatus),
            nameof(ShowsSetup), nameof(ShowsSetupProblem), nameof(ShowsGameStep), nameof(ShowsFileStep), nameof(ShowsGameSwitch), nameof(OffersLookAround),
            nameof(FileStepText), nameof(SetupFoundText), nameof(SetupProblem), nameof(SetupSwitchText), nameof(LauncherText), nameof(PathText), nameof(PathTip)];

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (FollowEveryChange.Contains(e.PropertyName))
            return;
        foreach (var name in FollowEveryChange)
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(name));
    }

    /// <summary>Why Apply is off.</summary>
    public string? ApplyProblem => PathProblem ?? WrongGameText ?? StateProblem;

    /// <summary>What neither Apply nor Restore can go on with.</summary>
    private string? StateProblem => State switch
    {
        InstallState.PatchedElsewhere => PatchedElsewhereException.Text,
        InstallState.Unfinished => UnfinishedRunException.Text,
        _ => null,
    };

    /// <summary>Whether the last run stopped while it wrote, so that the status bar offers to repair the game (WI-4).</summary>
    public bool OffersRepair => CanRepair();

    /// <summary>Whether the game is patched without a backup in this Windows account, once it was looked at.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackupText), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(DetailsText), nameof(ApplyProblem), nameof(OffersRepair), nameof(OffersCopyUndo))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RestoreCommand), nameof(RepairCommand), nameof(LeaveItCommand), nameof(DeleteBackupCommand))]
    public partial InstallState State { get; set; }

    private DateTime _lookedAt;

    /// <summary>
    /// Looks at the game file again if it changed while the app was open. The icons of the open panel follow a game
    /// update. If Apply is off because the game is patched elsewhere, the user may have restored or verified it.
    /// </summary>
    public void LookAgain()
    {
        if (!IsBusy && PathProblem is null)
            _ = Current?.Settings.LookAgain(GamePath.Trim());
        if (State is InstallState.PatchedElsewhere or InstallState.Unfinished && !IsBusy && PathProblem is null && File.GetLastWriteTimeUtc(GamePath.Trim()) != _lookedAt)
            CheckReplaced();
    }

    [RelayCommand]
    private void SwitchToFileGame()
    {
        if (SwitchText is null || IsBusy)
            return;
        var (path, file) = (GamePath.Trim(), FileGame!.Value);
        SaveSettings();
        _settings.For(Game).Path = _ownPath;
        _settings.For(file).Path = path;
        LoadGame(file);
    }

    private void SwitchGame(PoeGame game)
    {
        if (game == Game || _switchingGame || IsBusy)
            return;
        SaveSettings();
        LoadGame(game);
    }

    private void LoadGame(PoeGame game)
    {
        _switchingGame = true;
        var starts = _patches.Count == 0;
        Game = game;
        _settings.Game = game;
        var saved = _settings.For(game);
        // Those of the whole file once, at the start.
        List<string> ignored = [.. _patches.Count == 0 ? _settings.Ignored : []];
        _patches = _catalog(game);
        saved.ApplyTo(_patches, text => ignored.Add($"{game} {text}"));
        LogIgnored(game, ignored);

        foreach (var item in Items)
        {
            item.PropertyChanged -= ItemChanged;
            item.Settings.Changed -= ChoiceChanged;
            item.Settings.ListRead -= ListWasRead;
        }
        Groups.Clear();
        _filter = PatchFilter.All; // FT-5
        var icons = new IconCatalog(game);
        foreach (var group in _patches.GroupBy(PatchGroupViewModel.ColumnOf).OrderBy(g => g.Key))
        {
            var items = group.OrderBy(PatchGroupViewModel.OrderOf).Select(p => new PatchItemViewModel(p, SettingsViewModel.For(p, icons))
            {
                IsSelected = saved.Selected?.Contains(p.Id) ?? false,
            }).ToList();
            Groups.Add(new PatchGroupViewModel(group.Key, items));
        }
        FoldersViewModel.Pair(Items.Select(i => i.Settings));
        foreach (var item in Items)
        {
            item.PropertyChanged += ItemChanged;
            item.Settings.Changed += ChoiceChanged;
            item.Settings.ListRead += ListWasRead;
        }

        GamePath = _ownPath = saved.Path;
        Current = Items.FirstOrDefault();
        DropStaleSearch();
        Notice = _returnedNotice = IsSearching ? null : _results.GetValueOrDefault(game);
        // Notice does not change when neither game has one, but Game did.
        OnPropertyChanged(nameof(HasDetails));
        OnPropertyChanged(nameof(DetailsText));
        OnPropertyChanged(nameof(IsPoe1));
        OnPropertyChanged(nameof(IsPoe2));
        OnPropertyChanged(nameof(CopyText));
        OnSelectionChanged();
        RefreshBasic(rows: true);
        TellSettingsLoss();
        RefreshBackup();
        _switchingGame = false;
        CheckReplaced();
        Installs = [];
        ShowSetupFor(game, starts);
        if (NeedsFile)
            LookForInstalls(forSetup: false);
    }

    public static readonly Phrase SettingsLostText = T("Your settings could not be read, so the defaults are used. The old file was kept.");

    // Before the backup is opened, whose error matters more. Once per start: a switch of game does not bring it back (SR-3).
    private void TellSettingsLoss()
    {
        if (!_settings.WasUnreadable || _settingsLossTold)
            return;
        _settingsLossTold = true;
        Notice = _settingsNotice = new Notice(NoticeKind.Warning, SettingsLostText);
        using var log = RunLog.Start("settings", Game.ToString());
        log.Line("the settings could not be read, so the defaults are used: " + AppSettings.FilePath);
        if (File.Exists(AppSettings.UnreadableCopy))
            log.Line("copy of the old file: " + AppSettings.UnreadableCopy);
        log.Line("error: " + _settings.ReadError);
    }

    private static void LogIgnored(PoeGame game, List<string> ignored)
    {
        if (ignored.Count == 0)
            return;
        using var log = RunLog.Start("settings", game.ToString());
        log.Line("these saved values are not valid, so their defaults are used:");
        foreach (var text in ignored)
            log.Line(text);
    }

    private bool ShowsSettingsLoss => Notice is not null && ReferenceEquals(Notice, _settingsNotice);

    // Nothing chosen yet, or the file is gone. A path that works is never replaced.
    private bool NeedsFile => GamePath.Trim() is var path && (path.Length == 0 || !File.Exists(path));

    /// <summary>
    /// Fills in the game file when one install is found, and offers a choice when there are several. For a game that
    /// never had a file, and with <paramref name="forSetup"/>, only the setup shows them.
    /// </summary>
    private async Task FindInstallAsync(GameFinder finder, PoeGame game, string path, int search, bool forSetup)
    {
        var found = await finder.FindAsync();
        _found.AddRange(found.Installs.Except(_found));
        if (search == _setupSearch)
            SetupLooks = false;
        _likelyFolder = found.LikelyFolder;
        var installs = found.Installs.Where(i => i.Game == game).ToList();
        LogSearch(found, game, installs.Count);
        // The user may have switched the game or typed a path in the meantime.
        if (IsBusy || game != Game || path != GamePath)
            return;
        if (ShowsSetup && search == _setupSearch)
            ListInSetup(installs);
        if (forSetup || ShowsSetup || NeverHadFile)
            return;
        if (installs.Count > 1)
            Installs = installs;
        if (installs.Count != 1)
            return;
        // Not a choice of the player: settings that were only out of reach must not be replaced for it (SC-5).
        _fillingIn = true;
        GamePath = installs[0].Path;
        _fillingIn = false;
        Notice ??= _foundNotice = new Notice(NoticeKind.Success, FoundText(installs[0]));
    }

    // One log per start, and only when it can explain something: only the newest logs are kept, and those of Apply matter more.
    private void LogSearch(FoundGames found, PoeGame game, int count)
    {
        if (_searchLogged || (count > 0 && !found.HasErrors))
            return;
        _searchLogged = true;
        using var log = RunLog.Start("find", game.ToString());
        foreach (var install in found.Installs)
            log.Line($"found: {install.Game}, {install.Launcher}, {install.Path}");
        foreach (var note in found.Notes)
            log.Line(note);
    }

    [RelayCommand]
    private void ChooseInstall(FoundInstall install)
    {
        if (!IsBusy)
            GamePath = install.Path;
    }

    partial void OnCurrentChanged(PatchItemViewModel? oldValue, PatchItemViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsCurrent = false;
            oldValue.Settings.Close();
        }
        // Also one that the filter hides: its settings are shown now.
        if (newValue is not null) (newValue.IsCurrent, newValue.IsShown) = (true, true);
        LoadCurrentSettings();
    }

    private void ItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PatchItemViewModel.IsSelected))
        {
            // Undo of a preset would take back this change by hand too.
            if (CanUndoPreset && !_usingPreset)
                Notice = _beforePreset.Notice;
            OnSelectionChanged();
            SaveSoon();
        }
        else if (e.PropertyName == nameof(PatchItemViewModel.IsCurrent) && sender is PatchItemViewModel { IsCurrent: true } item)
            Current = item;
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(ApplyText));
        RefreshPresets();
        RefreshWaiting();
        OnPropertyChanged(nameof(LeaveErrorText));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private void RefreshBackup()
    {
        try
        {
            var path = GamePath.Trim();
            _backup = GameIndex.IsSupported(path) ? BackupStore.Find(Game, path) : null;
            ShowBackup();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _backup = null;
            ShowBackup();
            Notice = new Notice(NoticeKind.Error, T($"Backup unreadable: {Of(e)}"));
        }
    }

    partial void OnIsBusyChanged(bool value) => RefreshBasic(); // a run may have found choices that are gone

    private void ShowBackup()
    {
        PatchedFiles = _backup?.PatchedCount ?? 0;
        LostFiles = _backup?.LostCount ?? 0;
        MissingFiles = _backup?.MissingCount ?? 0;
        OnPropertyChanged(nameof(HasUsableBackup));
        BackupBytes = _backup?.ArchiveBytes() ?? 0;
        LastApplied = _backup?.LastApplied?.ToLocalTime();
        ShowLastCheck();
    }

    /// <summary>When patches were last applied to this install, or null when that is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastAppliedText))]
    public partial DateTime? LastApplied { get; set; }

    /// <summary>The line at the end of the menu that says it (LR-4).</summary>
    public string? LastAppliedText => LastApplied is { } when ? T($"Last applied: {Day(when)}") : null;

    /// <summary>When every original was last good, or null when that is not known (BC-8, BC-11).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckText))]
    public partial DateTime? LastGood { get; set; }

    /// <summary>The entry in the menu that checks the backup.</summary>
    public string CheckText => LastGood is { } when ? T($"Check the backup, last good on {Day(when)}") : T("Check the backup");

    private void ShowLastCheck() =>
        LastGood = _backup is { } backup && _settings.For(Game).CheckOf(GamePath.Trim()) is { } check && check.Covers(backup) ? check.When.ToLocalTime() : null;

    // A date stays only as long as nothing speaks against it (BC-9).
    private void RememberCheck(PoeGame game, string path, LastBackupCheck? good)
    {
        if (!_settings.For(game).SetCheck(path, good))
            return;
        ShowLastCheck();
        SaveSettings();
    }

    /// <summary>
    /// Looks in the background whether the file is from the chosen game, and for patched files the game has replaced,
    /// and says so in the status bar. An install without a backup may get an existing one: from an older version, or
    /// from before the game was moved.
    /// </summary>
    private void CheckReplaced()
    {
        if (Notice is not null && (Notice == _replacedNotice || Notice == _foundNotice))
            Notice = null;
        _stillPatched = 0;
        FileGame = null;
        State = InstallState.Known;
        _replaced = 0;
        RefreshWaiting();
        LookForStart();
        if (PathProblem is null)
            _replacedCheck = CheckReplacedAsync(_replacedCheck, GamePath.Trim(), Game, _backup);
    }

    // One check at a time: each holds the whole game index in memory.
    private async Task CheckReplacedAsync(Task previous, string path, PoeGame game, BackupStore? backup)
    {
        await previous;
        bool Current() => !IsBusy && backup == _backup && game == Game && path == GamePath.Trim();
        if (!Current())
            return;
        try
        {
            var changed = File.GetLastWriteTimeUtc(path);
            var check = await Task.Run(() => GameIndex.Check(path, game));
            var (found, count, fileGame, state) = check;
            if (!Current())
                return;
            if (backup is not null || found.Entries.Count > 0)
            {
                _backup = found;
                ShowBackup();
            }
            FileGame = fileGame;
            (_lookedAt, State) = (changed, state);
            _replaced = state == InstallState.Known ? count : 0;
            RefreshWaiting();
            if (WrongGameText is null)
                _ownPath = path;
            else if (_ownPath == path)
                _ownPath = "";
            if (WrongGame is { } wrong && CanReplaceNotice())
                Notice = _replacedNotice = new Notice(NoticeKind.Warning, wrong);
            // The status bar says it below any notice.
            if (state != InstallState.Known && CanReplaceNotice())
                Notice = null;
            if (IsSearching)
                SearchSaw(check);
            else if (count > 0 && state == InstallState.Known && (CanReplaceNotice() || ShowsSettingsLoss))
                ShowReplaced(count, check.StillPatched, check.ReplacedBy);
        }
        catch (Exception)
        {
            // The check is only a convenience: Apply reports what is wrong with the game file.
        }

        // What is wrong with a file matters more than that it was found, or than a result from before a switch of game.
        bool CanReplaceNotice() => Notice is null || Notice == _foundNotice || Notice == _returnedNotice || Notice == _presetNotice || Notice == _profileNotice;
    }

    internal void ShowReplaced(int count, int stillPatched, ReplacedBy by)
    {
        (_replaced, _stillPatched, _applyingWillNotHelp) = (count, stillPatched, by == ReplacedBy.LauncherAgain);
        _replacedNotice = new Notice(NoticeKind.Warning, ReplacedText(count, by));
        if (!ShowsSettingsLoss)
            Notice = _replacedNotice;
        OnPropertyChanged(nameof(OffersReleases));
    }

    /// <summary>What the notice says about files that the game replaced (LL-2 to LL-4).</summary>
    public static Phrase ReplacedText(int count, ReplacedBy by) => by switch
    {
        ReplacedBy.Launcher => T("Your launcher put its own files back, or they were verified."),
        ReplacedBy.LauncherAgain => T("Your launcher undoes the patches each time. Applying again will not help until there is a new PoeRedux."),
        ReplacedBy.Unknown => count == 1 ? T("1 patched file was replaced, probably by a game update. Apply again.")
            : T($"{count:N0} patched files were replaced, probably by a game update. Apply again."),
        _ => count == 1 ? T("1 patched file was replaced by a game update. Apply again.")
            : T($"{count:N0} patched files were replaced by a game update. Apply again."),
    };

    private void ChoiceChanged(object? sender, EventArgs e)
    {
        RefreshWaiting();
        SaveSoon();
    }

    // Color Mods remembers which lines it has seen, so there may be something to save.
    private void ListWasRead(object? sender, EventArgs e)
    {
        RefreshWaiting();
        if (!_switchingGame)
            SaveLater();
    }

    /// <summary>Saves the choices once no change came for <see cref="SaveDelay"/>, so a crash does not cost them (SC-1).</summary>
    public void SaveSoon()
    {
        if (_switchingGame)
            return;
        if (!_fillingIn)
        {
            _playerChanged = true;
            // The player has seen it. Now files that the game replaced can be told.
            if (ShowsSettingsLoss)
                Notice = _replaced > 0 ? _replacedNotice : null;
        }
        SaveLater();
    }

    private void SaveLater()
    {
        _savePending = true;
        _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Whether a change waits for <see cref="SaveDelay"/> to pass.</summary>
    public bool SavePending => _savePending;

    /// <summary>Saves a change that still waits; the timer calls it, and tests do.</summary>
    public void SavePendingNow()
    {
        if (!_savePending)
            return;
        // Apply saves before its run, and reads the choices then; a save half way would only repeat that.
        if (IsBusy)
        {
            _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
            return;
        }
        SaveSettings();
    }

    /// <summary>Takes the choices from the window and writes them when they changed (SC-2).</summary>
    /// <returns>Whether the file has them now.</returns>
    public bool SaveSettings()
    {
        if (IsRemoved)
            return false; // it would bring the folder back
        _savePending = false;
        _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
        var saved = _settings.For(Game);
        saved.Path = GamePath.Trim();
        saved.CaptureFrom(_patches, Items.Where(i => i.IsSelected).Select(i => i.Id));
        // Choices that were only out of reach at the start stay in the file until the player makes new ones (SC-5).
        if (_settings.WasUnreadable && !_playerChanged)
            return false;
        try
        {
            _settings.Save();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience: never stop Apply or the close for them, and say so once (SC-3).
            // A run's own result comes first; the next save says it.
            if (_saveProblemShown || IsBusy || Notice is not (null or { Kind: NoticeKind.Success }))
                return false;
            _saveProblemShown = true;
            Notice = new Notice(NoticeKind.Warning, T($"Your choices cannot be saved: {Of(e)}"));
            return false;
        }
    }

    partial void OnGamePathChanged(string value)
    {
        if (_switchingGame)
            return;
        CloseSetup();
        if (!NeedsFile)
            Installs = [];
        SaveSoon();
        DropStaleSearch();
        LoadCurrentSettings();
        RefreshBackup();
        CheckReplaced();
    }

    private void LoadCurrentSettings()
    {
        if (Current == null)
            return;
        var path = PathProblem is null ? GamePath.Trim() : null;
        GameLists.Together(() =>
        {
            _ = Current.Settings.LoadAsync(path);
            // The file is opened anyway, so the other lists come with it, after the one that the player waits for (OO-1).
            if (path is null || IsBusy || !Current.Settings.ReadsList)
                return;
            foreach (var item in Items.Where(i => i != Current && i.Settings.ReadsList))
                _ = item.Settings.LoadAsync(path);
        });
    }

    private bool CanBrowse() => CanChoose;

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (Window is null)
            return;
        var current = SetupPath.Trim();
        var folder = current.Length > 0 ? Path.GetDirectoryName(current) : null;
        if (await Window.PickGameFileAsync(Directory.Exists(folder) ? folder : _likelyFolder) is { } path)
            SetupPath = path;
    }

    private bool CanApply() => CanChoose && !ShowsSetup && SelectedCount > 0 && ApplyProblem is null;

    /// <summary>
    /// Runs the chosen patches as Apply would, without writing, and says what that Apply would do (TF-1 to TF-3). It can
    /// be stopped like an Apply (TF-6), and what would stop an Apply is shown as for one (TF-5).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task TryAsync()
    {
        _again = () => CanApply() ? TryAsync() : Task.CompletedTask;
        var patches = Items.Where(i => i.IsSelected).Select(i => i.Patch).ToList();
        var path = GamePath.Trim();
        var game = Game;
        using var log = RunLog.Start("try", game.ToString());
        log.Line("file: " + path);
        log.Line("patches: " + string.Join(", ", patches.Select(p => p.Id)));
        await RunAsync(log, async progress =>
        {
            var preflight = new Preflight(path, game, restoring: false, log.Line);
            try
            {
                var result = await Task.Run(() =>
                {
                    preflight.BeforeOpening(trying: true);
                    return GameIndex.Use(path, parsePaths: true,
                        index => PatchRunner.Try(index, patches, BackupStore.OpenToTry(game, path, index), progress, stop: Stopping, preflight: preflight));
                });
                log.Line($"would: write {result.FilesWritten}, restore {result.FilesRestored}, back up {result.FilesBackedUp} ({result.OriginalBytes} bytes)");
                return TriedNotice(patches, result);
            }
            catch (MaybePatchedException e)
            {
                // Try does not lead into that decision: it says that Apply would ask (TF-5).
                log.Line("would ask: " + e.Message);
                return new Notice(NoticeKind.Warning, TriedAskText);
            }
        }, stoppable: true, keepFound: true);
    }

    public static readonly Phrase TriedAskText = T("Tried, nothing was changed.") + " " + MaybePatchedException.Text + " " + T("Apply would ask you about it first.");

    /// <summary>What Try says: per patch how many files it would change, then the whole run (TF-2, TF-3).</summary>
    public static Notice TriedNotice(IReadOnlyList<IPatch> patches, PatchResult result)
    {
        var failed = result.Failed ?? [];
        var each = patches.Select((p, i) =>
            failed.Any(f => f.Patch == p) ? T($"{NameOf(p)} fails")
            : p.NothingChosen ? T($"{NameOf(p)}: nothing chosen")
            : result.PatchesThatFoundNothing.Contains(p) ? T($"{NameOf(p)} finds nothing")
            : T($"{NameOf(p)}: {Files(result.Planned?.ElementAtOrDefault(i) ?? 0)}"));
        var all = result.FilesWritten == 0 ? T("Apply would change nothing.")
            : (result.FilesRestored > 0 ? T($"Apply would write {Files(result.FilesWritten)}, {result.FilesRestored:N0} of them back to the original.")
                : T($"Apply would write {Files(result.FilesWritten)}."))
              + (result.FilesBackedUp > 0 ? " " + T($"The backup needs up to {Preflight.Size(result.OriginalBytes)} more.") : Phrase.Empty);
        var text = T("Tried, nothing was changed.") + " " + Join(", ", each) + ". " + all;
        return new Notice(failed.Count > 0 ? NoticeKind.Warning : NoticeKind.Success, text);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync()
    {
        _again = () => CanApply() ? ApplyAsync() : Task.CompletedTask;
        return ApplyPatchesAsync(Items.Where(i => i.IsSelected).Select(i => i.Patch).ToList());
    }

    /// <summary>Applies <paramref name="patches"/> and says whether the run came to its end.</summary>
    /// <param name="round">For the log: the round of a search that this is.</param>
    private async Task<bool> ApplyPatchesAsync(List<IPatch> patches, string? round = null)
    {
        SaveSettings();
        var finished = false;
        var path = GamePath.Trim();
        var game = Game;
        using var log = RunLog.Start("apply", game.ToString());
        log.Line("file: " + path);
        if (round is not null)
            log.Line("search: " + round);
        log.Line("patches: " + string.Join(", ", patches.Select(p => p.Id)));
        foreach (var patch in patches.OfType<IPatchSettings>())
        {
            if (patch.SaveSettings() is { } options)
                log.Line($"  {((IPatch)patch).Id}: {options.ToJsonString()}");
        }

        await RunAsync(log, async progress =>
        {
            var preflight = new Preflight(path, game, restoring: false, log.Line) { AskLargeBackup = LargeBackupQuestion(log) };
            Task<PatchResult> Run(bool notPatched) => Task.Run(() =>
            {
                preflight.BeforeOpening();
                return GameIndex.Use(path, parsePaths: true,
                    index => PatchRunner.Run(index, patches, OpenBackup(log, game, path, index), progress, notPatched, preflight, Stopping));
            });
            PatchResult result;
            try
            {
                result = await Run(notPatched: false);
            }
            catch (MaybePatchedException e)
            {
                log.Line("asked: " + e.Message);
                if (Window is null || !await Window.ConfirmAsync(T("Is this game still patched?"), MaybePatchedQuestion, T("Not patched, apply"), T("Cancel")))
                {
                    log.Line("canceled");
                    return new Notice(NoticeKind.Warning, T("Nothing was changed. Verify the game files in your launcher, then apply again."));
                }
                log.Line("confirmed");
                result = await Run(notPatched: true);
            }
            State = InstallState.Known;
            if (BackupStore.Find(game, path) is { GameBundles: { } bundles } applied)
                log.Line($"game bundles: {bundles[..Math.Min(12, bundles.Length)]}, put back without an update: {applied.PutBack}");
            ChoiceMemory.Remember(patches, result);
            PartReport.Show(patches, result);
            SaveSettings();
            foreach (var item in Items)
            {
                item.Settings.ShowGone();
                item.Settings.ShowParts();
            }
            if (result.Planned is { } planned)
                log.Line("planned files: " + string.Join(", ", patches.Zip(planned, (p, n) => $"{p.Id} {n}")));
            log.Line($"result: checked {result.FilesChecked}, written {result.FilesWritten}, restored {result.FilesRestored}, backed up {result.FilesBackedUp}, replaced by game {result.FilesReplacedByGame}");
            foreach (var note in patches.OfType<MonsterIcons>().SelectMany(p => p.Notes))
                log.Line("monster-icons: " + note);

            foreach (var (patch, parts) in MissingParts(patches, result))
                log.Line($"{patch.Id}: found nothing: {string.Join(", ", parts)}");

            if (patches.Where(p => p.NothingChosen).ToList() is { Count: > 0 } empty)
                log.Line("nothing chosen: " + string.Join(", ", empty.Select(p => p.Id)));
            foreach (var (patch, error) in result.Failed ?? [])
                log.Line($"failed: {patch.Id}: {error}");
            if (result.PatchesThatFoundNothing.Count > 0)
                log.Line("found nothing: " + string.Join(", ", result.PatchesThatFoundNothing.Select(p => p.Id)));
            if (patches.OfType<UniqueItems>().SelectMany(p => p.Missing).ToList() is { Count: > 0 } missing)
                log.Line("unique-items: not available: " + string.Join(", ", missing));
            foreach (var patch in patches.OfType<IGameChoices>().Where(p => p.Memory.JustGone.Count > 0))
                log.Line($"{((IPatch)patch).Id}: no longer in the game: {string.Join(", ", patch.Memory.JustGone)}");
            // Only what was written: a patch that found nothing or failed is not in the game (AS-1, AS-6).
            var failed = (result.Failed ?? []).Select(f => f.Patch).ToHashSet();
            _settings.For(game).Applied = AppliedState.Of(path, patches.Where(p => !failed.Contains(p) && !result.PatchesThatFoundNothing.Contains(p)),
                result.PatchesThatFoundNothing.Where(p => !failed.Contains(p)));
            _settings.For(game).Remember(path, p => Services.KnownInstalls.MustStay(game, p));
            _replaced = 0;
            SaveSettings();
            finished = true;
            return AppliedNotice(patches, result, _latest);
        }, stoppable: true);
        return finished;
    }

    public static readonly Phrase MaybePatchedQuestion = MaybePatchedException.Text + " "
        + T("PoeRedux wrote to it before, and this Windows account has no backup. Go on only if you clicked Restore original after the last Apply: "
            + "patches that are still in it could not be undone any more.");

    /// <summary>What to do about patches that found nothing: update, or wait (KO-1 to KO-3).</summary>
    private static Phrase FoundNothingText(List<Phrase> names, GitHubUpdateChecker.UpdateInfo? update)
    {
        // A release without a version in its name says nothing about what is newest.
        if (update?.LatestVersion?.TrimStart('v', 'V') is not { } latest || !Version.TryParse(latest, out _))
            return T($"Nothing found for {Join(", ", names)}: wrong game or outdated PoE Redux");
        var who = names.Count == 1 ? names[0] : T($"{Join(", ", names.SkipLast(1))} and {names[^1]}");
        return update.IsUpdateAvailable ? T($"{who} found nothing. Version {latest} is out: update") : T($"{who} found nothing. No newer version is out yet");
    }

    /// <summary>The status bar line after an Apply: what was done, then what needs the user's attention.</summary>
    /// <param name="update">What the look for a new version found, or null when it failed or is not done.</param>
    public static Notice AppliedNotice(IReadOnlyList<IPatch> patches, PatchResult result, GitHubUpdateChecker.UpdateInfo? update = null)
    {
        var failed = result.Failed ?? [];
        var worked = patches.Except(failed.Select(f => f.Patch)).ToList();
        var empty = worked.Where(p => p.NothingChosen).ToList();
        var used = patches.Count - empty.Count;
        var applied = used - result.PatchesThatFoundNothing.Count - failed.Count;
        var done = applied == used ? T($"Applied {Patches(applied)}") : T($"Applied {applied} of {Patches(used)}");
        var text = T($"{done}, {Files(result.FilesWritten)} changed");
        if (result.FilesRestored > 0)
            text += T($", {result.FilesRestored:N0} restored");
        if (result.FilesReplacedByGame > 0)
            text += T($", {result.FilesReplacedByGame:N0} re-patched after a game update");

        var kind = NoticeKind.Success;
        // Each as the paragraph says it, with long lists cut, and whole for Details.
        var things = new List<(Phrase Text, Phrase Whole)>();
        void Add(Phrase thing, Phrase? whole = null) => things.Add((thing, whole ?? thing));
        void Warn(Phrase thing, Phrase? whole = null)
        {
            kind = NoticeKind.Warning;
            Add(thing, whole);
        }

        const int explained = 2;
        for (var i = 0; i < failed.Count; i++)
        {
            var (patch, error) = failed[i];
            // The app's own readers say what they miss. The text of any other error helps only a developer.
            var why = T($"{NameOf(patch)} failed: {(error is InvalidDataException ? Of(error).TrimPeriod() : T("the log has the details"))}");
            var left = i < explained ? why : Phrase.Empty;
            if (i == failed.Count - 1)
            {
                if (failed.Count > explained)
                    left = T($"{Patches(failed.Count - explained)} more failed: the log has the details");
                left += ". " + (failed.Count == 1 ? T("Its changes are not in the game") : T("Their changes are not in the game"));
            }
            Warn(left, why + ". " + T("Its changes are not in the game"));
        }
        var missing = worked.OfType<UniqueItems>().SelectMany(p => p.Missing).ToList();
        // Unique Items with only missing items had nothing to look for; the line below says why.
        var foundNothing = result.PatchesThatFoundNothing.Where(p => p is not (UniqueItems { Missing.Count: > 0 } or FolderSweepPatch { HidesOnly: true })).ToList();
        if (foundNothing.Count > 0)
            Warn(FoundNothingText([.. foundNothing.Select(NameOf)], update));
        foreach (var patch in result.PatchesThatFoundNothing.OfType<FolderSweepPatch>().Where(p => p.HidesOnly))
            Warn(T($"{NameOf(patch)}: none of the folders to hide has files in this game"));
        if (missing.Count > 0)
        {
            Phrase Lacks(Phrase names) => missing.Count == 1 ? T($"1 selected unique is not available in this game version: {names}")
                : T($"{missing.Count} selected uniques are not available in this game version: {names}");
            Warn(Lacks(FirstOf(missing)), Lacks(Join(", ", missing)));
        }
        // Effects and Particles often keep the same folder.
        var folders = patches.OfType<FolderSweepPatch>().Where(p => !p.HidesOnly).SelectMany(p => p.Memory.JustGone).Distinct(StringComparer.Ordinal).ToList();
        if (folders.Count > 0)
        {
            Phrase Gone(Phrase names) => folders.Count == 1 ? T($"1 folder you kept is no longer in the game: {names}. Its effects may be hidden")
                : T($"{folders.Count} folders you kept are no longer in the game: {names}. Their effects may be hidden");
            Warn(Gone(FirstOf(folders)), Gone(Join(", ", folders)));
        }
        var shown = patches.OfType<FolderSweepPatch>().Where(p => p.HidesOnly).SelectMany(p => p.Memory.JustGone).Distinct(StringComparer.Ordinal).ToList();
        if (shown.Count > 0)
        {
            Phrase Gone(Phrase names) => shown.Count == 1 ? T($"1 folder you hide is no longer in the game: {names}. Its effects may show again")
                : T($"{shown.Count} folders you hide are no longer in the game: {names}. Their effects may show again");
            Warn(Gone(FirstOf(shown)), Gone(Join(", ", shown)));
        }
        var lines = patches.OfType<ColorMods>().SelectMany(p => p.Memory.JustGone).ToList();
        if (lines.Count > 0)
            Warn(lines.Count == 1 ? T("1 colored line is no longer in the game") : T($"{lines.Count} colored lines are no longer in the game"));
        // A part of the last of the two, not a thing of its own.
        if (patches.OfType<IGameChoices>().Any(p => p.Memory.JustGone.Any(p.IsDefaultChoice)))
        {
            var hint = ". " + T("A newer PoeRedux may know the new place");
            things[^1] = (things[^1].Text + hint, things[^1].Whole + hint);
        }
        // The rest of the patch works, so this alone is no warning.
        foreach (var (patch, parts) in MissingParts(patches, result))
        {
            const int named = 6;
            var whole = T($"{NameOf(patch)}: {All([.. parts.Select(Known)])} found nothing");
            Add(parts.Count > named ? T($"{NameOf(patch)}: {FirstNames(parts.Select(Known), named)} found nothing") : whole, whole);
        }
        if (empty.Count > 0)
        {
            var names = All([.. empty.Select(NameOf)]);
            Add(empty.Count == 1 ? T($"{names} has nothing chosen") : T($"{names} have nothing chosen"));
            // Turning off the last option is a way to take a patch out, so this is a warning only when nothing happened.
            if (used == 0 && result.FilesRestored == 0)
                kind = NoticeKind.Warning;
        }
        return Notice.Of(kind, done, text, [.. things]) with
        {
            NeedsUpdate = foundNothing.Count > 0 && update is { IsUpdateAvailable: true },
            // With some patches left out it is still worth a look, but not when nothing came into the game.
            GameIsReady = kind == NoticeKind.Success || applied > 0,
        };

        static Phrase All(Phrase[] names) => names.Length == 1 ? names[0] : T($"{Join(", ", names.SkipLast(1))} and {names[^1]}");

        static Phrase FirstOf(List<string> names) => FirstNames(names.Select(Raw), 3);

        static Phrase FirstNames(IEnumerable<Phrase> names, int named) =>
            names.Count() is var count && count > named ? T($"{Join(", ", names.Take(named))} and {count - named} more") : Join(", ", names);
    }

    private static Phrase NameOf(IPatch patch) => Known(patch.Name);

    // The parts that found nothing, of patches that did something. A patch that found nothing at all is reported as a whole.
    private static IEnumerable<(IPatch Patch, IReadOnlyList<string> Parts)> MissingParts(IReadOnlyList<IPatch> patches, PatchResult result) =>
        from patch in patches
        where !result.PatchesThatFoundNothing.Contains(patch) && result.Failed?.Any(f => f.Patch == patch) != true
        let missing = (patch as IPatchParts)?.Parts.Missing ?? []
        where missing.Count > 0
        select (patch, missing);

    private static BackupStore OpenBackup(RunLog log, PoeGame game, string path, LibBundle3.Index index)
    {
        var backup = BackupStore.Open(game, path, index);
        if (backup.Entries.Values.Count(e => e.Legacy) is > 0 and var old)
            log.Line($"backup: {old} originals from an old version have no hash and are not checked");
        if (backup.GameBundles is { } bundles)
            log.Line($"game bundles at the last apply: {bundles[..Math.Min(12, bundles.Length)]}, put back without an update: {backup.PutBack}");
        return backup;
    }

    private static void LogUnknown(RunLog log, IReadOnlyList<string> files)
    {
        const int named = 10;
        if (files.Count > 0)
            log.Line($"unknown bytes in PoE Redux's bundles: {files.Count} files: {string.Join(", ", files.Take(named))}{(files.Count > named ? ", ..." : "")}");
    }

    public static readonly Phrase RebuiltWarning =
        T("The list of the backup was damaged and was made again from the saved originals. Files that a game update changed "
        + "since PoeRedux patched them may be put back to an older version. Verify the game files in your launcher afterwards if the game does not start.");

    private bool CanRestore() => !IsBusy && HasBackup && PathProblem is null && StateProblem is null;

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync()
    {
        _again = () => CanRestore() ? RestoreAsync() : Task.CompletedTask;
        // The player wants the game without patches, so a search has nothing more to try (FB-8).
        if (await RestoreGameAsync() && IsSearching)
            EndSearch(null);
    }

    /// <summary>Restores the game and says whether the run came to its end.</summary>
    /// <param name="round">For the log: the round of a search that this is.</param>
    private async Task<bool> RestoreGameAsync(string? round = null)
    {
        var finished = false;
        var path = GamePath.Trim();
        var game = Game;
        // A list made from the archives has no hashes: it cannot tell a file the game updated from one it patched (BR-3).
        if (_backup?.Repair == BackupRepair.Rebuilt
            && (Window is null || !await Window.ConfirmAsync(T("Restore from a repaired backup?"), RebuiltWarning, T("Restore"), T("Cancel"))))
            return false;
        using var log = RunLog.Start("restore", game.ToString());
        log.Line("file: " + path);
        if (round is not null)
            log.Line("search: " + round);
        if (_backup is { Repair: not BackupRepair.None } repaired)
            log.Line("backup list: " + (repaired.Repair == BackupRepair.Previous ? "damaged, the previous one was used" : "damaged, rebuilt from the archives"));
        await RunAsync(log, async progress =>
        {
            var preflight = new Preflight(path, game, restoring: true, log.Line);
            var result = await Task.Run(() =>
            {
                preflight.BeforeOpening();
                return GameIndex.Use(path, parsePaths: false, index => PatchRunner.Restore(index, OpenBackup(log, game, path, index), progress, preflight, Stopping));
            });
            log.Line($"result: restored {result.FilesRestored}, replaced by game {result.FilesReplacedByGame}, damaged in the backup {result.FilesDamaged}");
            LogUnknown(log, result.UnknownFiles ?? []);
            // Restore clears what was remembered (AS-5). With files left patched, nothing is claimed until the next Apply.
            var clean = result.UnknownFiles is not { Count: > 0 } && (BackupStore.Find(game, path)?.LostCount ?? 0) == 0;
            _settings.For(game).Applied = clean ? AppliedState.Of(path, []) : null;
            SaveSettings();
            finished = true;
            var done = T($"Restored {Files(result.FilesRestored)}");
            var text = done;
            Notice Warning(Phrase thing) => Notice.Of(NoticeKind.Warning, done, text, [(thing, thing)]);
            if (result.FilesReplacedByGame > 0)
                text += T($", {result.FilesReplacedByGame:N0} skipped (updated by the game)");
            if (result.UnknownFiles is { Count: > 0 })
                return Warning(T("The game's files were damaged: verify them in your launcher. The backup is kept"));
            var lost = BackupStore.Find(game, path)?.LostCount ?? 0;
            if (lost > 0)
                return Warning(result.FilesDamaged > 0
                    ? T($"{Files(lost)} still patched because the backup is damaged: verify the game files in your launcher")
                    : T($"{Files(lost)} still patched without a backup: verify the game files in your launcher"));
            // "Skipped" and "0 files" would sound as if something was left to do (UP-4). Verified files count as neither.
            if (result.FilesReplacedByGame > 0 || result.FilesRestored == 0)
                text = T("The patches are out of the game") + (result.FilesRestored > 0 ? ". " + done : Phrase.Empty);
            return new Notice(NoticeKind.Success, text) { GameIsReady = true };
        }, stoppable: true);
        return finished;
    }

    private bool CanRepair() => !IsBusy && State == InstallState.Unfinished;

    public static readonly Phrase RepairedText = T("The game is repaired, and the last run is finished");
    public static readonly Phrase NotRepairedText = T("The game could not be repaired. Verify the game files in your launcher.");

    /// <summary>Finishes what the last run was writing when it stopped (WI-5).</summary>
    [RelayCommand(CanExecute = nameof(CanRepair))]
    private async Task RepairAsync()
    {
        _again = () => CanRepair() ? RepairAsync() : Task.CompletedTask;
        var (path, game) = (GamePath.Trim(), Game);
        using var log = RunLog.Start("repair", game.ToString());
        log.Line("file: " + path);
        await RunAsync(log, async _ =>
        {
            var (repaired, readable) = await Task.Run(() =>
            {
                new Preflight(path, game, restoring: true, log.Line).BeforeOpening();
                return (UnfinishedRun.Repair(path), BackupStore.Find(game, path) is not { } backup || UnfinishedRun.CanReadAll(path, backup, log.Line));
            });
            log.Line($"result: repaired {repaired}, readable {readable}");
            State = InstallState.Known;
            return !readable ? new Notice(NoticeKind.Error, NotRepairedText)
                : new Notice(NoticeKind.Success, repaired ? RepairedText : T("The game was updated or verified, so there is nothing to repair"));
        });
    }

    public static Phrase LeaveItQuestion(int files) =>
        (files == 1 ? T("1 file is still patched.") : T($"{files:N0} files are still patched."))
        + " " + T("PoeRedux puts the originals back. Files that were replaced stay as they are now.");

    /// <summary>
    /// The user wants the game without the patches, as after verifying its files to be rid of them. Restore does that: what the
    /// game replaced stays, and the backup goes, so that nothing asks again (UP-2).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task LeaveItAsync()
    {
        // Restore asks by itself when the list was rebuilt.
        if (_stillPatched > 0 && _backup?.Repair != BackupRepair.Rebuilt
            && (Window is null || !await Window.ConfirmAsync(T("Take the patches out?"), LeaveItQuestion(_stillPatched), T("Restore them"), T("Cancel"))))
            return;
        await RestoreAsync();
    }

    // The rounds of a search need the backup.
    private bool CanUseBackup() => CanChoose && HasBackup;

    private bool CanDeleteBackup() => CanUseBackup() && State != InstallState.Unfinished;

    private static Phrase SizeOf(long bytes) => bytes >= 1L << 30 ? T($"{bytes / (double)(1L << 30):0.0} GB")
        : bytes >= 1L << 20 ? T($"{bytes / (double)(1L << 20):0} MB")
        : T("less than 1 MB");

    /// <param name="bytes">What it frees (BZ-1). 0 says nothing about it.</param>
    /// <param name="folder">Where the backups are.</param>
    public static Phrase DeleteBackupWarning(int files, long bytes, string folder) =>
        (bytes <= 0 ? Phrase.Empty : (Path.GetPathRoot(folder) is [var letter, ':', ..] ? T($"This frees {SizeOf(bytes)} on drive {letter}:.") : T($"This frees {SizeOf(bytes)}.")) + " ")
        + T($"Restore original will no longer undo the patches to {Files(files)}. Verify integrity in Steam or PackCheck.exe can still bring the originals back.")
        + " " + T("You will have to verify the game files before you can apply patches again.");

    [RelayCommand(CanExecute = nameof(CanDeleteBackup))]
    private async Task DeleteBackupAsync()
    {
        if (Window is null)
            return;
        var confirmed = await Window.ConfirmAsync(
            T("Delete the backup?"),
            DeleteBackupWarning(PatchedFiles, _backup?.ArchiveBytes() ?? 0, BackupStore.BackupDirectory),
            T("Delete backup"),
            T("Keep backup"));
        if (!confirmed)
            return;
        await _replacedCheck; // it may save the backup list
        try
        {
            _backup?.DeleteOriginals();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            RefreshBackup();
            Notice = new Notice(NoticeKind.Error, T($"Cannot delete the backup: {Of(e)}"));
            return;
        }
        RefreshBackup();
        Notice = new Notice(NoticeKind.Success, T("Backup deleted. Verify the game files before you apply again"));
    }

    private CancellationTokenSource? _checkStop;

    /// <summary>The backup is being checked. That only reads, so it can be stopped, also by closing the window.</summary>
    [ObservableProperty] public partial bool IsChecking { get; set; }

    [RelayCommand]
    public void StopCheck() => _checkStop?.Cancel();

    /// <summary>Compares every original in the backup with its hash (BC-4).</summary>
    [RelayCommand(CanExecute = nameof(CanUseBackup))]
    private async Task CheckBackupAsync()
    {
        using var stop = _checkStop = new CancellationTokenSource();
        var (game, path) = (Game, GamePath.Trim());
        LastBackupCheck? good = null;
        using var log = RunLog.Start("check", game.ToString());
        (IsBusy, IsChecking) = (true, true);
        Notice? notice;
        Stage = T("Checking the backup…");
        ProgressIsIndeterminate = true;
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            if (!IsChecking)
                return; // a report that came after the end
            ProgressIsIndeterminate = false;
            (ProgressMax, Progress) = (Math.Max(p.Total, 1), p.Done);
            Stage = T($"Backup {p.Done:N0}/{p.Total:N0}");
        });
        try
        {
            await _replacedCheck; // it may save the backup list
            if (_backup is not { } backup)
            {
                log.End(RunEnd.Stopped);
                return;
            }
            var before = LastBackupCheck.Of(backup, path, DateTime.UtcNow);
            var check = await Task.Run(() => BackupCheck.Run(backup, progress, stop.Token));
            good = check.Good == check.Total ? before : null;
            log.Line($"result: good {check.Good}, missing {check.Missing.Count}, damaged {check.Damaged.Count}, cannot be checked {check.Unknown.Count}");
            LogFirst(log, "missing", check.Missing);
            LogFirst(log, "damaged", check.Damaged);
            LogFirst(log, "cannot be checked", check.Unknown);
            notice = CheckedNotice(check);
            log.End(EndOf(notice));
        }
        catch (OperationCanceledException)
        {
            log.Line("stopped");
            log.End(RunEnd.Stopped);
            notice = new Notice(NoticeKind.Success, T("The check was stopped. Nothing was changed."));
        }
        catch (Exception e)
        {
            log.Line($"error: 0x{e.HResult:X8} {e}");
            log.End(RunEnd.Failed);
            // Only a file that is in use is sure to be fine later (BC-7).
            notice = new Notice(NoticeKind.Error, e is IOException && (e.HResult & 0xFFFF) is 32 or 33
                ? T("Another program is using the backup. Close it and check again.")
                : T($"The backup could not be checked: {Of(e).TrimPeriod()}. The log has the details."));
        }
        finally
        {
            _checkStop = null;
            (IsChecking, IsBusy) = (false, false);
            Stage = Phrase.Empty;
        }
        Notice = notice;
        RememberCheck(game, path, good);
    }

    /// <summary>What a check of the backup found, and what to do (BC-5).</summary>
    public static Notice CheckedNotice(BackupCheck check)
    {
        static Phrase Originals(int count) => count == 1 ? T("1 original") : T($"{count:N0} originals");
        if (check.Good == check.Total)
            return new Notice(NoticeKind.Success, check.Good == 1 ? T("The 1 original is good") : T($"All {check.Good:N0} originals are good"));
        var things = new List<Phrase>();
        if (check.Missing.Count > 0)
            things.Add(T($"{Originals(check.Missing.Count)} missing"));
        if (check.Damaged.Count > 0)
            things.Add(T($"{Originals(check.Damaged.Count)} damaged"));
        if (things.Count > 0)
            things[^1] += ". " + T("Click Restore original to put the others back, then verify the game files in your launcher");
        if (check.Unknown.Count > 0)
            things.Add(T($"{Originals(check.Unknown.Count)} cannot be checked, because the list has nothing to compare with"));
        return Notice.Of(NoticeKind.Warning, T($"Checked {Originals(check.Total)}"), T($"{check.Good:N0} of {Originals(check.Total)} are good"), [.. things.Select(t => (t, t))]);
    }

    private static void LogFirst(RunLog log, string what, IReadOnlyList<string> files)
    {
        const int named = 10;
        if (files.Count > 0)
            log.Line($"{what}: {string.Join(", ", files.Take(named))}{(files.Count > named ? ", ..." : "")}");
    }

    /// <summary>PoeRedux's files were deleted, and the app is about to close.</summary>
    public bool IsRemoved { get; private set; }

    /// <summary>What is restored before anything is deleted (LC-2).</summary>
    public static Phrase RemoveQuestion(IReadOnlyList<PatchedInstall> installs) =>
        T("PoeRedux first puts the originals back into:") + "\n\n"
        + Join("\n", installs.Select(i => $"\u2022 {i.Name}: " + Files(i.Files)))
        + "\n\n" + T("Close the game first. Then PoeRedux asks before it deletes its own files.")
        + (installs.Any(i => i.Rebuilt) ? "\n\n" + RebuiltWarning : Phrase.Empty);

    /// <summary>What is deleted, and what is not (LC-4, LC-5).</summary>
    public static Phrase DeleteFilesQuestion(string folder, string? exe) =>
        T($"This deletes your choices, settings and logs in {folder} and closes PoeRedux. No game needs them any more.") + "\n\n"
        + T($"PoeRedux does not delete itself. To finish, delete {exe ?? "PoeRedux.exe"}.");

    /// <summary>Restores every patched install, then deletes PoeRedux's own files and closes the app.</summary>
    [RelayCommand(CanExecute = nameof(CanChoose))]
    private async Task RemoveFilesAsync()
    {
        if (Window is null)
            return;
        SaveSettings(); // the chosen game file tells where a moved game is
        await _replacedCheck; // it may save a backup list
        IReadOnlyList<PatchedInstall> installs;
        try { installs = await Task.Run(() => Removal.Installs(_settings)); }
        catch (Exception e)
        {
            Notice = new Notice(NoticeKind.Error, T($"Nothing was deleted: a backup cannot be read. {Of(e)}"));
            return;
        }
        if (installs.Count > 0)
        {
            if (!await Window.ConfirmAsync(T("Remove PoeRedux's files?"), RemoveQuestion(installs), T("Restore the originals"), T("Cancel")))
                return;
            var failed = new List<(Phrase, Phrase)>();
            using (var log = RunLog.Start("remove", "all"))
                await RunAsync(log, progress => RestoreAllAsync(log, installs, failed, progress));
            if (failed.Count > 0 || Notice is not { Kind: NoticeKind.Success })
                return;
        }
        if (!await Window.ConfirmAsync(T("Delete PoeRedux's files?"), DeleteFilesQuestion(Removal.Folder, System.Environment.ProcessPath), T("Delete them"), T("Keep them")))
            return;
        try
        {
            IsRemoved = true;
            var left = await Task.Run(Removal.DeleteFiles);
            if (left.Count == 0)
            {
                Window.Close();
                return;
            }
            IsRemoved = false;
            Notice = new Notice(NoticeKind.Warning, T($"{Files(left.Count)} could not be deleted, such as {left[0]}. Close other programs and try again"));
        }
        catch (Exception e)
        {
            IsRemoved = false;
            Notice = new Notice(NoticeKind.Error, T($"PoeRedux's files could not be deleted: {Of(e)}"));
        }
    }

    // One after the other. An install that fails keeps its backup and does not stop the others (LC-3).
    private async Task<Notice> RestoreAllAsync(RunLog log, IReadOnlyList<PatchedInstall> installs, List<(Phrase, Phrase)> failed, IProgress<PatchProgress> progress)
    {
        foreach (var install in installs)
        {
            log.Line($"install: {install.Game} {install.Path}, {install.Files} files");
            try
            {
                var result = await Task.Run(() => Removal.Restore(install, progress, log.Line));
                log.Line($"result: restored {result.FilesRestored}, replaced by game {result.FilesReplacedByGame}");
                // Restore clears what was remembered (AS-5).
                if (_settings.For(install.Game).Applied is { } applied && string.Equals(applied.Install, install.Path, StringComparison.OrdinalIgnoreCase))
                    _settings.For(install.Game).Applied = AppliedState.Of(applied.Install, []);
                // And a search has nothing more to try (FB-8).
                if (_settings.For(install.Game).Search?.IsFor(install.Path!) == true)
                    _settings.For(install.Game).Search = null;
            }
            catch (Exception e)
            {
                log.Line($"error: 0x{e.HResult:X8} {e}");
                var why = e is InvalidOperationException ? Of(e) : ErrorNotice(e, install.Path ?? "").Text;
                var text = $"{install.Name}: " + why.TrimPeriod();
                failed.Add((text, text));
            }
        }
        SaveSettings();
        RefreshSearch();
        var restored = installs.Count - failed.Count;
        var done = restored == 1 ? T("Restored 1 game") : T($"Restored {restored} games");
        return failed.Count == 0 ? new Notice(NoticeKind.Success, done + ". " + T("PoeRedux's files are still there"))
            : Notice.Of(NoticeKind.Warning, done, done + ". " + T("Nothing else was deleted"), failed);
    }

    [RelayCommand]
    private void OpenReleases() => Window?.Open(ReleasesPage);

    /// <summary>The answers to common questions (PQ-1).</summary>
    public const string QuestionsPage = $"https://github.com/{GitHubUpdateChecker.Owner}/{GitHubUpdateChecker.Repository}#questions";

    /// <summary>Whether the notice about a crash shows, with its link to that log (LW-6).</summary>
    public bool OffersCrashLog => !IsBusy && Notice is not null && Notice == _crashNotice;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ShowLogs() => ShowLogsAsync(null);

    [RelayCommand]
    private Task ShowCrashLog() => ShowLogsAsync("crash");

    private Task ShowLogsAsync(string? action) => Window?.ShowLogsAsync(new LogsViewModel(RunLog.Recent(),
        [.. Enum.GetValues<PoeGame>().Select(g => _settings.For(g).Path)], MakeReport, action)) ?? Task.CompletedTask;

    [RelayCommand]
    private void OpenQuestions() => Window?.Open(QuestionsPage);

    [RelayCommand]
    private Task AboutAsync() => Window?.ShowAboutAsync() ?? Task.CompletedTask;

    /// <summary>Shows the button for a new version.</summary>
    public void OfferUpdate(GitHubUpdateChecker.UpdateInfo update)
    {
        _update = update;
        OnPropertyChanged(nameof(UpdateText));
    }

    private static string VersionOf(GitHubUpdateChecker.UpdateInfo update) => update.LatestVersion?.TrimStart('v', 'V') ?? "";

    private bool CanUpdate() => !IsBusy;

    /// <summary>Downloads the new version, puts it in the place of this one and starts it. Where that is not possible, opens its page.</summary>
    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private async Task UpdateAsync()
    {
        if (_update is not { } update || Window is not { } window)
            return;
        if (_updater is null || update.File is not { } file)
        {
            OpenUpdatePage();
            return;
        }
        var version = VersionOf(update);
        var megabytes = Math.Max(1, file.Size / 1_000_000);
        // The last sentence holds while UpdateNotesTests proves it for the version before (UN-4).
        var answer = await window.AskUpdateAsync(new UpdateQuestion(T($"Update to {version}?"), update.Notes,
            T($"PoeRedux downloads {megabytes} MB from GitHub, closes and starts again. Your choices and backups stay, and the game is not touched.")
                + " " + T("You do not have to restore first.")));
        if (answer == UpdateAnswer.Hide)
            HideUpdate(version);
        if (answer != UpdateAnswer.Update || IsBusy)
            return;

        using var log = RunLog.Start("update", version);
        log.Line("file: " + file.Url);
        IsBusy = IsDownloading = true;
        Notice = null;
        Stage = T($"Downloading {version}…");
        ProgressIsIndeterminate = false;
        ProgressMax = file.Size;
        Progress = 0;
        try
        {
            await _updater.DownloadAsync(file, new Progress<long>(done => Progress = done));
            log.Line("downloaded, hash " + file.Sha256);
            IsDownloading = false;
            window.SaveState();
            _updater.ReplaceAndStart();
            log.Line("started the new version");
            log.End(RunEnd.Done);
            IsBusy = false;
            window.Close();
        }
        catch (Exception e)
        {
            log.Line("error: " + e);
            log.End(RunEnd.Failed);
            var reason = e switch
            {
                InvalidDataException => T("The download was damaged"),
                UnauthorizedAccessException => T("Windows does not let PoeRedux change its own folder"),
                HttpRequestException or TimeoutException => T("The download did not finish"),
                _ => T("The new version could not be put in place"),
            };
            Notice = new Notice(NoticeKind.Error, T($"{reason}. This version still works. Try again, or get {version} from the page that opened"));
            OpenUpdatePage();
        }
        finally
        {
            IsBusy = IsDownloading = false;
            Stage = Phrase.Empty;
        }
    }

    private void HideUpdate(string version)
    {
        _settings.HiddenUpdate = version;
        OnPropertyChanged(nameof(UpdateText));
        SaveWindowSoon();
        if (!IsBusy)
            Notice = new Notice(NoticeKind.Success, T($"The button for {version} is hidden. It comes back with the next version, or when you check for a new version in the menu"));
    }

    private void OpenUpdatePage()
    {
        if (_update?.DownloadUrl is { } url)
            Window?.Open(url);
    }

    /// <param name="stoppable">Whether <paramref name="work"/> uses <see cref="Stopping"/>.</param>
    /// <param name="keepFound">For Try: what the last Apply found stays, since nothing is changed.</param>
    private async Task RunAsync(RunLog log, Func<IProgress<PatchProgress>, Task<Notice>> work, bool stoppable = false, bool keepFound = false)
    {
        BeginRun(stoppable);
        IsBusy = true;
        AsksForError = false; // its answer is about the files from before this run
        var game = Game;
        var lastResult = _results.GetValueOrDefault(game);
        if (!keepFound)
            _results.Remove(game);
        Notice = _returnedNotice = null;
        // What the last Apply found is no longer true, whatever comes of this run.
        var found = new Dictionary<IPatchParts, PartReport>();
        foreach (var item in Items)
        {
            if (item.Patch is not IPatchParts parts)
                continue;
            if (keepFound)
                found[parts] = parts.Parts.Copy();
            else
            {
                parts.Parts.Clear();
                item.Settings.ShowParts();
            }
        }
        Stage = T("Reading index…");
        ProgressIsIndeterminate = true;
        Progress = 0;
        var progress = log.Stages(new Progress<PatchProgress>(ShowProgress));
        try
        {
            await _replacedCheck; // it has the game file open
            await Task.WhenAll(Items.Select(i => i.Settings.Reading)); // and so does this
            log.Stage("opening the game file");
            Notice = await work(progress);
        }
        catch (OperationCanceledException) when (Stopping.IsCancellationRequested)
        {
            log.Line("stopped");
            log.End(RunEnd.Stopped);
            Notice = new Notice(NoticeKind.Success, StoppedText);
        }
        catch (SaidException e)
        {
            log.Line("error: " + e.Message);
            if (e is PreflightException { InnerException: { } cause })
                log.Line($"error: 0x{cause.HResult:X8} {cause}");
            if (e is DamagedGameException damaged)
                LogUnknown(log, damaged.Files);
            if (e is WrongGameException { FileGame: { } file })
                FileGame = file;
            if (e is PatchedElsewhereException)
                (State, _lookedAt) = (InstallState.PatchedElsewhere, File.GetLastWriteTimeUtc(GamePath.Trim()));
            var notice = new Notice(NoticeKind.Error, e.Said);
            if (e is ReadOnlyFilesException { Files: var files } && _again is { } again)
                _readOnly = new ReadOnlyStop(notice, GamePath.Trim(), files, again);
            Notice = notice;
        }
        catch (Exception e)
        {
            log.Line($"error: 0x{e.HResult:X8} {e}");
            Notice = ErrorNotice(e, GamePath.Trim());
        }
        finally
        {
            log.End(EndOf(Notice));
            if (keepFound)
            {
                // Try changed nothing, so the result of the last Apply is still the one to come back to, and its parts hold.
                if (lastResult is not null)
                    _results[game] = lastResult;
                foreach (var item in Items)
                {
                    if (item.Patch is IPatchParts parts && found.TryGetValue(parts, out var before))
                    {
                        parts.Parts.SetFrom(before);
                        item.Settings.ShowParts();
                    }
                }
            }
            else if (Notice is { } ended)
                _results[game] = ended;
            IsBusy = false;
            Stage = Phrase.Empty;
            RefreshBackup();
            RefreshWaiting();
            EndWaitingFilter();
            ShowUnfinished();
            EndRun();
        }
    }

    private static RunEnd EndOf(Notice? notice) => notice?.Kind switch
    {
        NoticeKind.Success => RunEnd.Done,
        NoticeKind.Warning => RunEnd.Warnings,
        _ => RunEnd.Failed,
    };

    // A run can also stop with an error while it writes.
    private void ShowUnfinished()
    {
        try
        {
            var path = GamePath.Trim();
            if (Notice?.Kind == NoticeKind.Error && path.EndsWith(".ggpk", StringComparison.OrdinalIgnoreCase) && UnfinishedRun.IsPending(path))
                (State, _lookedAt) = (InstallState.Unfinished, File.GetLastWriteTimeUtc(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next start looks again
    }

    /// <summary>The status bar line for an error: the next step, or for an unknown cause what failed. The log has the error itself.</summary>
    public static Notice ErrorNotice(Exception error, string gamePath) => new(NoticeKind.Error,
        ErrorAdvice.For(error, gamePath) ?? T($"Error: {Of(error).TrimPeriod()}. The log has the details."));

    private void ShowProgress(PatchProgress p)
    {
        if (!GoesOn(p.Stage))
            return;
        ProgressIsIndeterminate = p.Total == 0;
        ProgressMax = Math.Max(p.Total, 1);
        Progress = p.Done;
        Stage = p.Stage switch
        {
            PatchStage.Patching => T($"Checking {p.Done:N0}/{p.Total:N0}"),
            PatchStage.Writing => T($"Writing {p.Done:N0}/{p.Total:N0}"),
            PatchStage.Saving => T("Saving index…"),
            _ => T("Finding files…"),
        };
    }

    private static Phrase Files(int count) => count == 1 ? T("1 file") : T($"{count:N0} files");

    internal static Phrase Patches(int count) => count == 1 ? T("1 patch") : T($"{count} patches");

    internal async Task LookForUpdateAsync(Func<Task<GitHubUpdateChecker.UpdateInfo?>> look)
    {
        IsLookingForUpdate = true;
        try
        {
            if (_updater is not null && await _updater.CleanUpAsync() && Notice is null && !IsBusy)
                Notice = new Notice(NoticeKind.Success, T($"PoeRedux was updated to {GitHubUpdateChecker.GetCurrentVersion().TrimStart('v')}"));
            var update = _latest = await look();
            if (update?.IsUpdateAvailable == true)
                OfferUpdate(update);
        }
        catch (Exception)
        {
            // No network or GitHub is down: the check is only a convenience.
        }
        finally
        {
            IsLookingForUpdate = false;
        }
    }

    private static readonly Phrase LookingText = T("Looking for a new version…");

    private bool CanCheckVersion() => !IsBusy && !IsLookingForUpdate;

    /// <summary>Asks for the newest version again, and unlike the look at the start always says what came of it (CU-1, CU-2).</summary>
    [RelayCommand(CanExecute = nameof(CanCheckVersion))]
    private async Task CheckVersionAsync()
    {
        IsLookingForUpdate = true;
        AnswerVersion(NoticeKind.Success, LookingText, " ");
        GitHubUpdateChecker.UpdateInfo? update = null;
        try
        {
            update = await _askForUpdate();
        }
        catch (Exception)
        {
            // The same as no answer.
        }
        finally
        {
            IsLookingForUpdate = false;
        }
        // A release without a version in its name says nothing about what is newest.
        var known = update is not null && Version.TryParse(VersionOf(update), out _);
        if (known)
        {
            _latest = update;
            _update = update!.IsUpdateAvailable ? update : null; // a release can also be taken back
            // Who looks for a new version wants the button, also after hiding it.
            if (_settings.HiddenUpdate is not null)
            {
                _settings.HiddenUpdate = null;
                SaveWindowSoon();
            }
            OnPropertyChanged(nameof(UpdateText));
        }
        // Something else was said since, or a run started: its result must not be covered. A new version still has its button at the top.
        if (IsBusy || !ShowsVersionAnswer)
            return;
        if (!known)
            AnswerVersion(NoticeKind.Warning, T("GitHub did not say if there is a new version. Check your connection or try again later"));
        else if (update!.IsUpdateAvailable)
            AnswerVersion(NoticeKind.Success, T($"Version {VersionOf(update)} is out"), needsUpdate: true);
        else
            AnswerVersion(NoticeKind.Success, T($"This is the newest version, {update.CurrentVersion?.TrimStart('v')}"));
    }

    private Notice? _versionAnswer, _beforeAnswer;

    private bool ShowsVersionAnswer => Notice is not null && ReferenceEquals(Notice, _versionAnswer);

    // The question about replaced files stays, with its buttons: right after a game update is when players look for a new version.
    private void AnswerVersion(NoticeKind kind, Phrase answer, string separator = ". ", bool needsUpdate = false)
    {
        var before = ShowsVersionAnswer ? _beforeAnswer : Notice;
        if (AsksAboutReplaced && before is not null)
            _replacedNotice = _versionAnswer = new Notice(before.Kind, answer + separator + before.Text) { NeedsUpdate = needsUpdate };
        else
            _versionAnswer = new Notice(kind, answer) { NeedsUpdate = needsUpdate };
        _beforeAnswer = before;
        Notice = _versionAnswer;
    }
}
