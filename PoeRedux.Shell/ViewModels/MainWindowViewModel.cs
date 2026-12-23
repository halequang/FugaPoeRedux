using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Collections.ObjectModel;

namespace PoeRedux.ViewModels;

/// <summary>What the view model needs from the window.</summary>
public interface IWindowServices
{
    /// <param name="startFolder">The folder the dialog opens in, or null for the system's choice.</param>
    Task<string?> PickGameFileAsync(string? startFolder);
    Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel);
    void Open(string pathOrUrl);

    /// <summary>Closes the window, and the app with it.</summary>
    void Close() { }

    /// <summary>Shows the text of a report, to read and to copy.</summary>
    /// <param name="issuePage">The page for a new issue.</param>
    Task ShowReportAsync(string report, string issuePage) => Task.CompletedTask;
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

    public MainWindowViewModel() : this(checkForUpdate: true, GameFinder.Current) { }

    /// <param name="finder">Looks for the game file when there is none, or null to never look.</param>
    /// <param name="checkOodle">Replaces <see cref="OodleCheck.Run()"/> in tests.</param>
    /// <param name="catalog">Replaces <see cref="PatchCatalog.Create"/> in tests.</param>
    /// <param name="update">Replaces the question to GitHub in tests.</param>
    public MainWindowViewModel(bool checkForUpdate, GameFinder? finder = null, Func<OodleProblem?>? checkOodle = null, Func<PoeGame, List<IPatch>>? catalog = null,
        Func<Task<GitHubUpdateChecker.UpdateInfo?>>? update = null)
    {
        _catalog = catalog ?? PatchCatalog.Create;
        _finder = finder;
        _saveTimer = new Timer(_ => { if (_ui is null) SavePendingNow(); else _ui.Post(_ => SavePendingNow(), null); });
        // Before anything opens a game file.
        _checkOodle = checkOodle ?? OodleCheck.Run;
        CheckOodle();
        LoadGame(_settings.Game);
        CrashCheck = ShowCrashAsync();
        if (checkForUpdate)
            UpdateCheck = LookForUpdateAsync(update ?? (() => GitHubUpdateChecker.CheckForUpdatesAsync(ProjectOwner, ProjectName)));
    }

    /// <summary>The running or last look at the chosen game file.</summary>
    public Task InstallCheck => _replacedCheck;

    /// <summary>The look for a crash of the last start.</summary>
    public Task CrashCheck { get; }

    // Once, and after the checks of the game: what they found goes first, and then the crash is told at the next start (TL-5).
    private async Task ShowCrashAsync()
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

    public bool HasInstalls => Installs.Count > 0;

    public string InstallsText => $"Found {Installs.Count} installs of {WrongGameException.ShortName(Game)}. Choose the one to patch.";

    public IWindowServices? Window { get; set; }

    /// <summary>The saved size of the window. The window sets it before <see cref="SaveSettings"/>.</summary>
    public WindowSize? WindowSize
    {
        get => _settings.Window;
        set => _settings.Window = value;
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
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RestoreCommand), nameof(LeaveItCommand), nameof(DeleteBackupCommand), nameof(CheckBackupCommand), nameof(BrowseCommand), nameof(RemoveFilesCommand), nameof(CopyChoicesCommand), nameof(UndoCopyCommand), nameof(RepairCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanChoose), nameof(StatusText), nameof(StatusKind), nameof(ShownStatus), nameof(HasDetails), nameof(CanReport), nameof(AsksAboutReplaced), nameof(OffersReleases), nameof(OffersUpdate), nameof(OffersCopyUndo), nameof(OffersRepair))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(StatusText), nameof(ShownStatus))] public partial string Stage { get; set; } = "";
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

    [ObservableProperty] public partial string? UpdateText { get; set; }
    private GitHubUpdateChecker.UpdateInfo? _update;
    private string? _updateUrl;

    /// <summary>The look for a new version at the start; tests wait for it. Nothing else does (KO-4).</summary>
    public Task UpdateCheck { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the last Apply found nothing for a patch, and a newer version may (KO-1).</summary>
    public bool OffersUpdate => !IsBusy && _updateUrl is not null && Notice is { NeedsUpdate: true };

    public const string ReleasesPage = $"https://github.com/{ProjectOwner}/{ProjectName}/releases";

    public bool HasBackup => PatchedFiles > 0;

    public string BackupText => PatchedFiles switch
    {
        _ when State == InstallState.PatchedElsewhere => PatchedElsewhereException.Text,
        _ when State == InstallState.MaybePatched => MaybePatchedException.Text,
        _ when State == InstallState.Unfinished => UnfinishedRunException.Text,
        _ when MissingFiles > 0 => $"Part of the backup is missing: {Files(MissingFiles)} cannot be restored. Verify the game files in your launcher.",
        _ when LostFiles > 0 => $"{Files(PatchedFiles + LostFiles)} patched, {(HasBackup ? $"{LostFiles:N0} without a" : "no")} backup",
        _ when Search is { } search => $"Finding the patch: round {search.Round}",
        // The app has not looked at any game files yet, so it cannot say they are untouched (WO-4).
        0 when GamePath.Trim().Length == 0 => ChooseGameText,
        0 => "Game files untouched",
        1 => "1 file patched, backed up",
        _ => $"{PatchedFiles:N0} files patched, backed up",
    };

    /// <summary>The status bar line: the running stage, else what keeps the app from working, else the last result, else the backup state.</summary>
    public string StatusText => IsBusy ? Stage : OodleProblem?.Text ?? Notice?.Text ?? BackupText;

    /// <summary>
    /// What a screen reader announces: how a run ended, with what the dot says by its color (SP-3). During a run it stays
    /// the same, because each change is read aloud, and there are too many stages (SP-2).
    /// </summary>
    public string SpokenStatus => StatusKind switch
    {
        "busy" => "Working",
        "warning" => "Warning: " + StatusText,
        "error" => "Error: " + StatusText,
        _ => StatusText,
    };

    /// <summary>Whether <see cref="StatusText"/> fits into the status bar. The window measures it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownStatus), nameof(HasDetails))]
    public partial bool StatusFits { get; set; } = true;

    private Notice? ShownNotice => OodleProblem is null ? Notice : null;

    /// <summary>What the status bar shows: all of <see cref="StatusText"/>, or its start when it does not fit (FR-1).</summary>
    public string ShownStatus => IsBusy || StatusFits ? StatusText : ShownNotice?.Short ?? Notice.FirstSentence(StatusText);

    // Another notice, such as one about replaced files, may stand in the place of the last result.
    private Notice? HiddenResult => _results.GetValueOrDefault(Game) is { } result && result != ShownNotice ? result : null;

    public bool HasDetails => !IsBusy && (!StatusFits || HiddenResult is not null);

    /// <summary>Everything there is to read, with the last result of this game (FR-1, FR-4).</summary>
    public string DetailsText => (ShownNotice?.Details ?? StatusText)
        + (HiddenResult is { } result ? $"{Environment.NewLine}{Environment.NewLine}Last result: {result.Details}" : "");

    /// <summary>The color of the status dot: busy, success, warning, error or idle.</summary>
    public string StatusKind => IsBusy ? "busy"
        : OodleProblem is not null ? "error"
        : Notice is { } n ? n.Kind switch { NoticeKind.Warning => "warning", NoticeKind.Error => "error", _ => "success" }
        : LostFiles > 0 || MissingFiles > 0 || State != InstallState.Known ? "warning" : HasBackup ? "success" : "idle";

    private Notice? _crashNotice;

    /// <summary>Whether the status bar offers a report: after an error or a crash (RP-1). Details always does.</summary>
    public bool CanReport => StatusKind == "error" || (!IsBusy && Notice is not null && Notice == _crashNotice);

    /// <summary>What the player can add to an issue. Nothing is sent (RP-4).</summary>
    public string MakeReport() => new ProblemReport(Game, GamePath.Trim(), [.. Items.Where(i => i.IsSelected).Select(i => i.Patch)],
        PatchedFiles, LostFiles, OodleProblem is { } problem ? $"{DetailsText}{Environment.NewLine}{problem.Error}" : DetailsText).ToString();

    [RelayCommand]
    private Task Report() => Window?.ShowReportAsync(MakeReport(), $"https://github.com/{ProjectOwner}/{ProjectName}/issues/new") ?? Task.CompletedTask;

    /// <summary>Whether the notice about replaced files shows, with its buttons Apply again and Leave it (UP-1).</summary>
    public bool AsksAboutReplaced => !IsBusy && !IsSearching && _replaced > 0 && Notice is not null && ReferenceEquals(Notice, _replacedNotice);

    /// <summary>Whether that notice also links to the releases, because only a new version can help (LL-4).</summary>
    public bool OffersReleases => AsksAboutReplaced && _applyingWillNotHelp;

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
    }

    public string ApplyText => SelectedCount switch
    {
        0 => "Apply",
        1 => "Apply 1 patch",
        _ => $"Apply {SelectedCount} patches",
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
        log.Line(OodleProblem.Text);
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
                OodleProblem = problem with { Text = "The Visual C++ runtime is still missing. Install the X64 version." };
            else if (problem.Denied)
                OodleProblem = problem with { Text = "Still blocked. " + problem.Text };
            return;
        }
        LoadCurrentSettings();
        RefreshBackup();
        CheckReplaced();
    }

    /// <summary>Why the game file cannot be used, or null when it can.</summary>
    public string? PathProblem => OodleProblem?.Text ?? (
        GamePath.Trim() is var path && path.Length == 0 ? "Choose Content.ggpk (standalone client) or Bundles2\\_.index.bin (Steam, Epic)."
        : !GameIndex.IsSupported(path) ? "This is not Content.ggpk or _.index.bin."
        : !File.Exists(path) ? "There is no file at this path."
        : null);

    /// <summary>The game the chosen file is from, once it was looked at and when that is clear.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WrongGameText), nameof(SwitchText), nameof(ApplyProblem))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial PoeGame? FileGame { get; set; }

    /// <summary>Why the chosen game does not fit the file, or null when it does.</summary>
    public string? WrongGameText => FileGame is not { } file || file == Game ? null
        : HasBackup ? $"This is a {WrongGameException.LongName(file)} file, patched as {WrongGameException.ShortName(Game)}. Click Restore original, then switch to {WrongGameException.ShortName(file)}."
        : WrongGameException.TextFor(Game, file);

    /// <summary>The button that switches to the file's game. What was patched under this one is restored first.</summary>
    public string? SwitchText => WrongGameText is null || HasBackup ? null : "Switch to " + WrongGameException.ShortName(FileGame!.Value);

    public const string ChooseGameText = "Choose the game file";
    public const string BusyText = "Wait until PoeRedux is done.";
    public const string NoPatchText = "Turn on at least one patch.";
    public const string TakeOutText = " To take patches out, click Restore original.";
    public const string NothingToRestoreText = "There is nothing to restore.";
    public const string NoBackupText = "There is no backup for this game file.";

    /// <summary>The tooltip of Apply: while it is off, the first reason that holds (WO-2, WO-3), else null.</summary>
    public string? ApplyTip => CanApply() ? null
        : IsBusy ? BusyText
        : IsSearching ? SearchingText
        : ApplyProblem ?? NoPatchText + (HasBackup ? TakeOutText : "");

    /// <summary>The tooltip of Restore original: what it does, or while it is off, why (WO-2).</summary>
    public string RestoreTip => CanRestore() ? "Puts the backed-up originals back into the game and deletes the backup"
        : IsBusy ? BusyText
        : PathProblem ?? StateProblem ?? NothingToRestoreText;

    /// <summary>The tooltip of Delete backup: what it does, or while it is off, why (WO-2).</summary>
    public string DeleteTip => CanDeleteBackup() ? "Delete the backup" + (BackupBytes > 0 ? $" and free {SizeOf(BackupBytes)}" : "") : IsBusy ? BusyText : IsSearching ? SearchingText : State == InstallState.Unfinished ? UnfinishedRunException.Text : NoBackupText;

    // The tooltips depend on most of the window's state: they follow every change, which costs three string builds.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not (nameof(ApplyTip) or nameof(RestoreTip) or nameof(DeleteTip) or nameof(OffersSearch) or nameof(SpokenStatus)))
        {
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(ApplyTip)));
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(RestoreTip)));
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(DeleteTip)));
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(OffersSearch)));
            base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(SpokenStatus)));
        }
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
    /// Looks at the game file again if it changed and Apply is off because the game is patched elsewhere: the user may
    /// have restored or verified it while the app was open.
    /// </summary>
    public void LookAgain()
    {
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
        Game = game;
        _settings.Game = game;
        var saved = _settings.For(game);
        _patches = _catalog(game);
        saved.ApplyTo(_patches);

        foreach (var item in Items)
        {
            item.PropertyChanged -= ItemChanged;
            item.Settings.Changed -= ChoiceChanged;
        }
        Groups.Clear();
        var icons = new IconCatalog(game);
        foreach (var group in _patches.GroupBy(PatchGroupViewModel.ColumnOf).OrderBy(g => g.Key))
        {
            var items = group.OrderBy(PatchGroupViewModel.OrderOf).Select(p => new PatchItemViewModel(p, SettingsViewModel.For(p, icons))
            {
                IsSelected = saved.Selected?.Contains(p.Id) ?? false,
            }).ToList();
            Groups.Add(new PatchGroupViewModel(PatchGroupViewModel.TitleOf(group.Key), items));
        }
        FoldersViewModel.Pair(Items.Select(i => i.Settings));
        foreach (var item in Items)
        {
            item.PropertyChanged += ItemChanged;
            item.Settings.Changed += ChoiceChanged;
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
        RefreshBackup();
        _switchingGame = false;
        CheckReplaced();
        Installs = [];
        if (_finder is not null && NeedsFile)
            InstallSearch = FindInstallAsync(_finder, game, GamePath);
    }

    // Nothing chosen yet, or the file is gone. A path that works is never replaced.
    private bool NeedsFile => GamePath.Trim() is var path && (path.Length == 0 || !File.Exists(path));

    /// <summary>Fills in the game file when one install is found, and offers a choice when there are several.</summary>
    private async Task FindInstallAsync(GameFinder finder, PoeGame game, string path)
    {
        var found = await finder.FindAsync();
        _likelyFolder = found.LikelyFolder;
        var installs = found.Installs.Where(i => i.Game == game).ToList();
        LogSearch(found, game, installs.Count);
        // The user may have switched the game or typed a path in the meantime.
        if (IsBusy || game != Game || path != GamePath)
            return;
        if (installs.Count > 1)
            Installs = installs;
        if (installs.Count != 1)
            return;
        GamePath = installs[0].Path;
        var launcher = installs[0].Launcher == "Standalone" ? "standalone" : installs[0].Launcher;
        Notice ??= _foundNotice = new Notice(NoticeKind.Success, $"Found your {launcher} install of {WrongGameException.ShortName(game)}.");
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
        if (newValue is not null) newValue.IsCurrent = true;
        LoadCurrentSettings();
    }

    private void ItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PatchItemViewModel.IsSelected))
        {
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
        RefreshWaiting();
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
            Notice = new Notice(NoticeKind.Error, "Backup unreadable: " + e.Message);
        }
    }

    private void ShowBackup()
    {
        PatchedFiles = _backup?.PatchedCount ?? 0;
        LostFiles = _backup?.LostCount ?? 0;
        MissingFiles = _backup?.MissingCount ?? 0;
        BackupBytes = _backup?.ArchiveBytes() ?? 0;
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
            if (WrongGameText is { } wrong && CanReplaceNotice())
                Notice = _replacedNotice = new Notice(NoticeKind.Warning, wrong);
            // The status bar says it below any notice.
            if (state != InstallState.Known && CanReplaceNotice())
                Notice = null;
            if (IsSearching)
                SearchSaw(check);
            else if (count > 0 && state == InstallState.Known && CanReplaceNotice())
                ShowReplaced(count, check.StillPatched, check.ReplacedBy);
        }
        catch (Exception)
        {
            // The check is only a convenience: Apply reports what is wrong with the game file.
        }

        // What is wrong with a file matters more than that it was found, or than a result from before a switch of game.
        bool CanReplaceNotice() => Notice is null || Notice == _foundNotice || Notice == _returnedNotice;
    }

    internal void ShowReplaced(int count, int stillPatched, ReplacedBy by)
    {
        (_replaced, _stillPatched, _applyingWillNotHelp) = (count, stillPatched, by == ReplacedBy.LauncherAgain);
        Notice = _replacedNotice = new Notice(NoticeKind.Warning, ReplacedText(count, by));
        OnPropertyChanged(nameof(OffersReleases));
    }

    /// <summary>What the notice says about files that the game replaced (LL-2 to LL-4).</summary>
    public static string ReplacedText(int count, ReplacedBy by) => by switch
    {
        ReplacedBy.Launcher => "Your launcher put its own files back, or they were verified.",
        ReplacedBy.LauncherAgain => "Your launcher undoes the patches each time. Applying again will not help until there is a new PoeRedux.",
        _ => $"{(count == 1 ? "1 patched file was" : $"{count:N0} patched files were")} replaced{(by == ReplacedBy.Unknown ? ", probably" : "")} by a game update. Apply again.",
    };

    private void ChoiceChanged(object? sender, EventArgs e)
    {
        RefreshWaiting();
        SaveSoon();
    }

    /// <summary>Saves the choices once no change came for <see cref="SaveDelay"/>, so a crash does not cost them (SC-1).</summary>
    public void SaveSoon()
    {
        if (_switchingGame)
            return;
        _playerChanged = true;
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
    public void SaveSettings()
    {
        if (IsRemoved)
            return; // it would bring the folder back
        _savePending = false;
        _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
        var saved = _settings.For(Game);
        saved.Path = GamePath.Trim();
        saved.CaptureFrom(_patches, Items.Where(i => i.IsSelected).Select(i => i.Id));
        // Choices that were only out of reach at the start stay in the file until the player makes new ones (SC-5).
        if (_settings.WasUnreadable && !_playerChanged)
            return;
        try { _settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience: never stop Apply or the close for them, and say so once (SC-3).
            // A run's own result comes first; the next save says it.
            if (_saveProblemShown || IsBusy || Notice is not (null or { Kind: NoticeKind.Success }))
                return;
            _saveProblemShown = true;
            Notice = new Notice(NoticeKind.Warning, "Your choices cannot be saved: " + e.Message);
        }
    }

    partial void OnGamePathChanged(string value)
    {
        if (_switchingGame)
            return;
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
        if (Current != null)
            _ = Current.Settings.LoadAsync(PathProblem is null ? GamePath.Trim() : null);
    }

    private bool CanBrowse() => CanChoose;

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (Window is null)
            return;
        var current = GamePath.Trim();
        var folder = current.Length > 0 ? Path.GetDirectoryName(current) : null;
        if (await Window.PickGameFileAsync(Directory.Exists(folder) ? folder : _likelyFolder) is { } path)
            GamePath = path;
    }

    private bool CanApply() => CanChoose && SelectedCount > 0 && ApplyProblem is null;

    /// <summary>
    /// Runs the chosen patches as Apply would, without writing, and says what that Apply would do (TF-1 to TF-3). It can
    /// be stopped like an Apply (TF-6), and what would stop an Apply is shown as for one (TF-5).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task TryAsync()
    {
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

    public const string TriedAskText = "Tried, nothing was changed. " + MaybePatchedException.Text + " Apply would ask you about it first.";

    /// <summary>What Try says: per patch how many files it would change, then the whole run (TF-2, TF-3).</summary>
    public static Notice TriedNotice(IReadOnlyList<IPatch> patches, PatchResult result)
    {
        var failed = result.Failed ?? [];
        var each = patches.Select((p, i) =>
            failed.Any(f => f.Patch == p) ? $"{p.Name} fails"
            : p.NothingChosen ? $"{p.Name}: nothing chosen"
            : result.PatchesThatFoundNothing.Contains(p) ? $"{p.Name} finds nothing"
            : $"{p.Name}: {Files(result.Planned?.ElementAtOrDefault(i) ?? 0)}");
        var all = result.FilesWritten == 0 ? "Apply would change nothing"
            : $"Apply would write {Files(result.FilesWritten)}"
              + (result.FilesRestored > 0 ? $", {result.FilesRestored:N0} of them back to the original" : "")
              + (result.FilesBackedUp > 0 ? $". The backup needs up to {Preflight.Size(result.OriginalBytes)} more" : "");
        var text = "Tried, nothing was changed. " + string.Join(", ", each) + ". " + all + ".";
        return new Notice(failed.Count > 0 ? NoticeKind.Warning : NoticeKind.Success, text);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => ApplyPatchesAsync(Items.Where(i => i.IsSelected).Select(i => i.Patch).ToList());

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
            var preflight = new Preflight(path, game, restoring: false, log.Line);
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
                if (Window is null || !await Window.ConfirmAsync("Is this game still patched?", MaybePatchedQuestion, "Not patched, apply", "Cancel"))
                {
                    log.Line("canceled");
                    return new Notice(NoticeKind.Warning, "Nothing was changed. Verify the game files in your launcher, then apply again.");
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
            return AppliedNotice(patches, result, _update);
        }, stoppable: true);
        return finished;
    }

    public const string MaybePatchedQuestion = MaybePatchedException.Text
        + " PoeRedux wrote to it before, and this Windows account has no backup. Go on only if you clicked Restore original after the last Apply: "
        + "patches that are still in it could not be undone any more.";

    /// <summary>What to do about patches that found nothing: update, or wait (KO-1 to KO-3).</summary>
    private static string FoundNothingText(List<string> names, GitHubUpdateChecker.UpdateInfo? update)
    {
        // A release without a version in its name says nothing about what is newest.
        if (update?.LatestVersion?.TrimStart('v', 'V') is not { } latest || !Version.TryParse(latest, out _))
            return $"Nothing found for {string.Join(", ", names)}: wrong game or outdated PoE Redux";
        var who = names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
        return $"{who} found nothing. " + (update.IsUpdateAvailable ? $"Version {latest} is out: update" : "No newer version is out yet");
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
        var done = applied == used ? $"Applied {Patches(applied)}" : $"Applied {applied} of {Patches(used)}";
        var text = $"{done}, {Files(result.FilesWritten)} changed";
        if (result.FilesRestored > 0)
            text += $", {result.FilesRestored:N0} restored";
        if (result.FilesReplacedByGame > 0)
            text += $", {result.FilesReplacedByGame:N0} re-patched after a game update";

        var kind = NoticeKind.Success;
        // Each as the paragraph says it, with long lists cut, and whole for Details.
        var things = new List<(string Text, string Whole)>();
        void Add(string thing, string? whole = null) => things.Add((thing, whole ?? thing));
        void Warn(string thing, string? whole = null)
        {
            kind = NoticeKind.Warning;
            Add(thing, whole);
        }

        const int explained = 2;
        for (var i = 0; i < failed.Count; i++)
        {
            var (patch, error) = failed[i];
            // The app's own readers say what they miss. The text of any other error helps only a developer.
            var why = $"{patch.Name} failed: " + (error is InvalidDataException ? error.Message.TrimEnd().TrimEnd('.') : "the log has the details");
            var left = i < explained ? why : "";
            if (i == failed.Count - 1)
            {
                if (failed.Count > explained)
                    left = $"{Patches(failed.Count - explained)} more failed: the log has the details";
                left += failed.Count == 1 ? ". Its changes are not in the game" : ". Their changes are not in the game";
            }
            Warn(left, why + ". Its changes are not in the game");
        }
        var missing = worked.OfType<UniqueItems>().SelectMany(p => p.Missing).ToList();
        // Unique Items with only missing items had nothing to look for; the line below says why.
        var foundNothing = result.PatchesThatFoundNothing.Where(p => p is not (UniqueItems { Missing.Count: > 0 } or FolderSweepPatch { HidesOnly: true })).ToList();
        if (foundNothing.Count > 0)
            Warn(FoundNothingText([.. foundNothing.Select(p => p.Name)], update));
        foreach (var patch in result.PatchesThatFoundNothing.OfType<FolderSweepPatch>().Where(p => p.HidesOnly))
            Warn($"{patch.Name}: none of the folders to hide has files in this game");
        if (missing.Count > 0)
        {
            var many = missing.Count == 1 ? "1 selected unique is" : $"{missing.Count} selected uniques are";
            Warn($"{many} not available in this game version: {FirstOf(missing)}", $"{many} not available in this game version: {string.Join(", ", missing)}");
        }
        // Effects and Particles often keep the same folder.
        var folders = patches.OfType<FolderSweepPatch>().Where(p => !p.HidesOnly).SelectMany(p => p.Memory.JustGone).Distinct(StringComparer.Ordinal).ToList();
        if (folders.Count > 0)
        {
            string Gone(string names) => folders.Count == 1 ? $"1 folder you kept is no longer in the game: {names}. Its effects may be hidden"
                : $"{folders.Count} folders you kept are no longer in the game: {names}. Their effects may be hidden";
            Warn(Gone(FirstOf(folders)), Gone(string.Join(", ", folders)));
        }
        var shown = patches.OfType<FolderSweepPatch>().Where(p => p.HidesOnly).SelectMany(p => p.Memory.JustGone).Distinct(StringComparer.Ordinal).ToList();
        if (shown.Count > 0)
        {
            string Gone(string names) => shown.Count == 1 ? $"1 folder you hide is no longer in the game: {names}. Its effects may show again"
                : $"{shown.Count} folders you hide are no longer in the game: {names}. Their effects may show again";
            Warn(Gone(FirstOf(shown)), Gone(string.Join(", ", shown)));
        }
        var lines = patches.OfType<ColorMods>().SelectMany(p => p.Memory.JustGone).ToList();
        if (lines.Count > 0)
            Warn(lines.Count == 1 ? "1 colored line is no longer in the game" : $"{lines.Count} colored lines are no longer in the game");
        // A part of the last of the two, not a thing of its own.
        if (patches.OfType<IGameChoices>().Any(p => p.Memory.JustGone.Any(p.IsDefaultChoice)))
        {
            const string hint = ". A newer PoeRedux may know the new place";
            things[^1] = (things[^1].Text + hint, things[^1].Whole + hint);
        }
        // The rest of the patch works, so this alone is no warning.
        foreach (var (patch, parts) in MissingParts(patches, result))
        {
            const int named = 6;
            var whole = $"{patch.Name}: {(parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}")} found nothing";
            Add(parts.Count > named ? $"{patch.Name}: {string.Join(", ", parts.Take(named))} and {parts.Count - named} more found nothing" : whole, whole);
        }
        if (empty.Count > 0)
        {
            var last = empty[^1].Name;
            Add(empty.Count == 1 ? $"{last} has nothing chosen"
                : $"{string.Join(", ", empty.SkipLast(1).Select(p => p.Name))} and {last} have nothing chosen");
            // Turning off the last option is a way to take a patch out, so this is a warning only when nothing happened.
            if (used == 0 && result.FilesRestored == 0)
                kind = NoticeKind.Warning;
        }
        return Notice.Of(kind, done, text, [.. things]) with { NeedsUpdate = foundNothing.Count > 0 && update is { IsUpdateAvailable: true } };

        static string FirstOf(List<string> names)
        {
            const int named = 3;
            return string.Join(", ", names.Take(named)) + (names.Count > named ? $" and {names.Count - named} more" : "");
        }
    }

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

    public const string RebuiltWarning =
        "The list of the backup was damaged and was made again from the saved originals. Files that a game update changed "
        + "since PoeRedux patched them may be put back to an older version. Verify the game files in your launcher afterwards if the game does not start.";

    private bool CanRestore() => !IsBusy && HasBackup && PathProblem is null && StateProblem is null;

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync()
    {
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
            && (Window is null || !await Window.ConfirmAsync("Restore from a repaired backup?", RebuiltWarning, "Restore", "Cancel")))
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
            var done = $"Restored {Files(result.FilesRestored)}";
            var text = done;
            Notice Warning(string thing) => Notice.Of(NoticeKind.Warning, done, text, [(thing, thing)]);
            if (result.FilesReplacedByGame > 0)
                text += $", {result.FilesReplacedByGame:N0} skipped (updated by the game)";
            if (result.UnknownFiles is { Count: > 0 })
                return Warning("The game's files were damaged: verify them in your launcher. The backup is kept");
            var lost = BackupStore.Find(game, path)?.LostCount ?? 0;
            if (lost > 0)
                return Warning($"{Files(lost)} still patched {(result.FilesDamaged > 0 ? "because the backup is damaged" : "without a backup")}: verify the game files in your launcher");
            // "Skipped" and "0 files" would sound as if something was left to do (UP-4). Verified files count as neither.
            if (result.FilesReplacedByGame > 0 || result.FilesRestored == 0)
                text = "The patches are out of the game" + (result.FilesRestored > 0 ? $". Restored {Files(result.FilesRestored)}" : "");
            return new Notice(NoticeKind.Success, text);
        }, stoppable: true);
        return finished;
    }

    private bool CanRepair() => !IsBusy && State == InstallState.Unfinished;

    public const string RepairedText = "The game is repaired, and the last run is finished";
    public const string NotRepairedText = "The game could not be repaired. Verify the game files in your launcher.";

    /// <summary>Finishes what the last run was writing when it stopped (WI-5).</summary>
    [RelayCommand(CanExecute = nameof(CanRepair))]
    private async Task RepairAsync()
    {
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
                : new Notice(NoticeKind.Success, repaired ? RepairedText : "The game was updated or verified, so there is nothing to repair");
        });
    }

    public static string LeaveItQuestion(int files) =>
        $"{Files(files)} {(files == 1 ? "is" : "are")} still patched. PoeRedux puts the originals back. Files that were replaced stay as they are now.";

    /// <summary>
    /// The user wants the game without the patches, as after verifying its files to be rid of them. Restore does that: what the
    /// game replaced stays, and the backup goes, so that nothing asks again (UP-2).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task LeaveItAsync()
    {
        // Restore asks by itself when the list was rebuilt.
        if (_stillPatched > 0 && _backup?.Repair != BackupRepair.Rebuilt
            && (Window is null || !await Window.ConfirmAsync("Take the patches out?", LeaveItQuestion(_stillPatched), "Restore them", "Cancel")))
            return;
        await RestoreAsync();
    }

    // The rounds of a search need the backup.
    private bool CanDeleteBackup() => CanChoose && HasBackup && State != InstallState.Unfinished;

    private bool CanCheckBackup() => !IsBusy && HasBackup;

    private static string SizeOf(long bytes) => bytes >= 1L << 30 ? FormattableString.Invariant($"{bytes / (double)(1L << 30):0.0} GB")
        : bytes >= 1L << 20 ? FormattableString.Invariant($"{bytes / (double)(1L << 20):0} MB")
        : "less than 1 MB";

    /// <param name="bytes">What it frees (BZ-1). 0 says nothing about it.</param>
    /// <param name="folder">Where the backups are.</param>
    public static string DeleteBackupWarning(int files, long bytes, string folder) =>
        (bytes <= 0 ? "" : $"This frees {SizeOf(bytes)}{(Path.GetPathRoot(folder) is [var letter, ':', ..] ? $" on drive {letter}:" : "")}. ") +
        $"Restore original will no longer undo the patches to {Files(files)}. Verify integrity in Steam or PackCheck.exe can still bring the originals back. "
        + "You will have to verify the game files before you can apply patches again.";

    [RelayCommand(CanExecute = nameof(CanDeleteBackup))]
    private async Task DeleteBackupAsync()
    {
        if (Window is null)
            return;
        var confirmed = await Window.ConfirmAsync(
            "Delete the backup?",
            DeleteBackupWarning(PatchedFiles, _backup?.ArchiveBytes() ?? 0, BackupStore.BackupDirectory),
            "Delete backup",
            "Keep backup");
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
            Notice = new Notice(NoticeKind.Error, "Cannot delete the backup: " + e.Message);
            return;
        }
        RefreshBackup();
        Notice = new Notice(NoticeKind.Success, "Backup deleted. Verify the game files before you apply again");
    }

    private CancellationTokenSource? _checkStop;

    /// <summary>The backup is being checked. That only reads, so it can be stopped, also by closing the window.</summary>
    [ObservableProperty] public partial bool IsChecking { get; set; }

    [RelayCommand]
    public void StopCheck() => _checkStop?.Cancel();

    /// <summary>Compares every original in the backup with its hash (BC-4).</summary>
    [RelayCommand(CanExecute = nameof(CanCheckBackup))]
    private async Task CheckBackupAsync()
    {
        using var stop = _checkStop = new CancellationTokenSource();
        var game = Game;
        using var log = RunLog.Start("check", game.ToString());
        (IsBusy, IsChecking) = (true, true);
        Notice? notice;
        Stage = "Checking the backup…";
        ProgressIsIndeterminate = true;
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            if (!IsChecking)
                return; // a report that came after the end
            ProgressIsIndeterminate = false;
            (ProgressMax, Progress) = (Math.Max(p.Total, 1), p.Done);
            Stage = $"Backup {p.Done:N0}/{p.Total:N0}";
        });
        try
        {
            await _replacedCheck; // it may save the backup list
            if (_backup is not { } backup)
                return;
            var check = await Task.Run(() => BackupCheck.Run(backup, progress, stop.Token));
            log.Line($"result: good {check.Good}, missing {check.Missing.Count}, damaged {check.Damaged.Count}, cannot be checked {check.Unknown.Count}");
            LogFirst(log, "missing", check.Missing);
            LogFirst(log, "damaged", check.Damaged);
            LogFirst(log, "cannot be checked", check.Unknown);
            notice = CheckedNotice(check);
        }
        catch (OperationCanceledException)
        {
            log.Line("stopped");
            notice = new Notice(NoticeKind.Success, "The check was stopped. Nothing was changed.");
        }
        catch (Exception e)
        {
            log.Line($"error: 0x{e.HResult:X8} {e}");
            // Only a file that is in use is sure to be fine later (BC-7).
            notice = new Notice(NoticeKind.Error, e is IOException && (e.HResult & 0xFFFF) is 32 or 33
                ? "Another program is using the backup. Close it and check again."
                : $"The backup could not be checked: {e.Message.TrimEnd().TrimEnd('.')}. The log has the details.");
        }
        finally
        {
            _checkStop = null;
            (IsChecking, IsBusy) = (false, false);
            Stage = "";
        }
        Notice = notice;
    }

    /// <summary>What a check of the backup found, and what to do (BC-5).</summary>
    public static Notice CheckedNotice(BackupCheck check)
    {
        static string Originals(int count) => count == 1 ? "1 original" : $"{count:N0} originals";
        if (check.Good == check.Total)
            return new Notice(NoticeKind.Success, check.Good == 1 ? "The 1 original is good" : $"All {check.Good:N0} originals are good");
        var things = new List<string>();
        if (check.Missing.Count > 0)
            things.Add($"{Originals(check.Missing.Count)} missing");
        if (check.Damaged.Count > 0)
            things.Add($"{Originals(check.Damaged.Count)} damaged");
        if (things.Count > 0)
            things[^1] += ". Click Restore original to put the others back, then verify the game files in your launcher";
        if (check.Unknown.Count > 0)
            things.Add($"{Originals(check.Unknown.Count)} cannot be checked, because the list has nothing to compare with");
        return Notice.Of(NoticeKind.Warning, $"Checked {Originals(check.Total)}", $"{check.Good:N0} of {Originals(check.Total)} are good", [.. things.Select(t => (t, t))]);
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
    public static string RemoveQuestion(IReadOnlyList<PatchedInstall> installs) =>
        "PoeRedux first puts the originals back into:\n\n"
        + string.Join("\n", installs.Select(i => $"\u2022 {i.Name}: {Files(i.Files)}"))
        + "\n\nClose the game first. Then PoeRedux asks before it deletes its own files."
        + (installs.Any(i => i.Rebuilt) ? "\n\n" + RebuiltWarning : "");

    /// <summary>What is deleted, and what is not (LC-4, LC-5).</summary>
    public static string DeleteFilesQuestion(string folder, string? exe) =>
        $"This deletes your choices, settings and logs in {folder} and closes PoeRedux. No game needs them any more.\n\n"
        + $"PoeRedux does not delete itself. To finish, delete {exe ?? "PoeRedux.exe"}.";

    /// <summary>Restores every patched install, then deletes PoeRedux's own files and closes the app.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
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
            Notice = new Notice(NoticeKind.Error, "Nothing was deleted: a backup cannot be read. " + e.Message);
            return;
        }
        if (installs.Count > 0)
        {
            if (!await Window.ConfirmAsync("Remove PoeRedux's files?", RemoveQuestion(installs), "Restore the originals", "Cancel"))
                return;
            var failed = new List<(string, string)>();
            using (var log = RunLog.Start("remove", "all"))
                await RunAsync(log, progress => RestoreAllAsync(log, installs, failed, progress));
            if (failed.Count > 0 || Notice is not { Kind: NoticeKind.Success })
                return;
        }
        if (!await Window.ConfirmAsync("Delete PoeRedux's files?", DeleteFilesQuestion(Removal.Folder, System.Environment.ProcessPath), "Delete them", "Keep them"))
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
            Notice = new Notice(NoticeKind.Warning, $"{Files(left.Count)} could not be deleted, such as {left[0]}. Close other programs and try again");
        }
        catch (Exception e)
        {
            IsRemoved = false;
            Notice = new Notice(NoticeKind.Error, "PoeRedux's files could not be deleted: " + e.Message);
        }
    }

    // One after the other. An install that fails keeps its backup and does not stop the others (LC-3).
    private async Task<Notice> RestoreAllAsync(RunLog log, IReadOnlyList<PatchedInstall> installs, List<(string, string)> failed, IProgress<PatchProgress> progress)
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
                var why = e is InvalidOperationException ? e.Message : ErrorNotice(e, install.Path ?? "").Text;
                var text = $"{install.Name}: {why.TrimEnd('.')}";
                failed.Add((text, text));
            }
        }
        SaveSettings();
        RefreshSearch();
        var restored = installs.Count - failed.Count;
        var done = $"Restored {(restored == 1 ? "1 game" : $"{restored} games")}";
        return failed.Count == 0 ? new Notice(NoticeKind.Success, done + ". PoeRedux's files are still there")
            : Notice.Of(NoticeKind.Warning, done, done + ". Nothing else was deleted", failed);
    }

    [RelayCommand]
    private void OpenReleases() => Window?.Open(ReleasesPage);

    /// <summary>The answers to common questions (PQ-1).</summary>
    public const string QuestionsPage = $"https://github.com/{ProjectOwner}/{ProjectName}#questions";

    [RelayCommand]
    private void OpenQuestions() => Window?.Open(QuestionsPage);

    [RelayCommand]
    private void OpenUpdate()
    {
        if (_updateUrl is not null)
            Window?.Open(_updateUrl);
    }

    /// <param name="stoppable">Whether <paramref name="work"/> uses <see cref="Stopping"/>.</param>
    /// <param name="keepFound">For Try: what the last Apply found stays, since nothing is changed.</param>
    private async Task RunAsync(RunLog log, Func<IProgress<PatchProgress>, Task<Notice>> work, bool stoppable = false, bool keepFound = false)
    {
        BeginRun(stoppable);
        IsBusy = true;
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
        Stage = "Reading index…";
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
            Notice = new Notice(NoticeKind.Success, StoppedText);
        }
        catch (InvalidOperationException e) when (e is PreflightException or LostBackupException or OtherPathException or DamagedBackupException or DamagedGameException or WrongGameException or PatchedElsewhereException or UnfinishedRunException)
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
            Notice = new Notice(NoticeKind.Error, e.Message);
        }
        catch (Exception e)
        {
            log.Line($"error: 0x{e.HResult:X8} {e}");
            Notice = ErrorNotice(e, GamePath.Trim());
        }
        finally
        {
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
            Stage = "";
            RefreshBackup();
            RefreshWaiting();
            ShowUnfinished();
            EndRun();
        }
    }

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
        ErrorAdvice.For(error, gamePath) ?? $"Error: {error.Message.TrimEnd().TrimEnd('.')}. The log has the details.");

    private void ShowProgress(PatchProgress p)
    {
        if (!GoesOn(p.Stage))
            return;
        ProgressIsIndeterminate = p.Total == 0;
        ProgressMax = Math.Max(p.Total, 1);
        Progress = p.Done;
        Stage = p.Stage switch
        {
            PatchStage.Patching => $"Checking {p.Done:N0}/{p.Total:N0}",
            PatchStage.Writing => $"Writing {p.Done:N0}/{p.Total:N0}",
            PatchStage.Saving => "Saving index…",
            _ => "Finding files…",
        };
    }

    private static string Files(int count) => count == 1 ? "1 file" : $"{count:N0} files";

    private static string Patches(int count) => count == 1 ? "1 patch" : $"{count} patches";

    // Where updates come from, and where a report goes.
    private const string ProjectOwner = "Gineticus";
    private const string ProjectName = "PoeRedux";

    internal async Task LookForUpdateAsync(Func<Task<GitHubUpdateChecker.UpdateInfo?>> look)
    {
        try
        {
            var update = _update = await look();
            if (update?.IsUpdateAvailable == true)
            {
                _updateUrl = update.DownloadUrl;
                UpdateText = $"Update {update.LatestVersion?.TrimStart('v', 'V')}";
            }
        }
        catch (Exception)
        {
            // No network or GitHub is down: the check is only a convenience.
        }
    }
}
