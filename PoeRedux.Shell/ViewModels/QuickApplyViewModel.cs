using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>
/// One Apply of the saved choices, without the main window. It runs the window's own Apply, so that every check is the same
/// (QA-2). A question of that Apply is never shown: it ends the run (QA-6).
/// </summary>
public sealed partial class QuickApplyViewModel : ObservableObject, IWindowServices
{
    private readonly Func<bool>? _openApp;
    private Phrase? _question;
    private bool _stopped;

    /// <param name="openApp">Starts PoeRedux with its main window, and says whether that worked.</param>
    public QuickApplyViewModel(PoeGame game, Func<OodleProblem?>? checkOodle = null, Func<PoeGame, List<IPatch>>? catalog = null, Func<bool>? openApp = null)
    {
        _openApp = openApp;
        Model = new MainWindowViewModel(checkForUpdate: false, checkOodle: checkOodle, catalog: catalog, quick: game) { Window = this };
        Title = MainWindowViewModel.QuickName(game);
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.Stage) or "")
                OnPropertyChanged(nameof(Text));
        };
    }

    public MainWindowViewModel Model { get; }

    public string Title { get; }

    /// <summary>How it ended, or null while it runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Spoken), nameof(Kind), nameof(IsRunning), nameof(OffersApp))]
    public partial Notice? Result { get; set; }

    public bool IsRunning => Result is null;

    /// <summary>The stage, then the result (QA-3).</summary>
    public string Text => Result?.Text ?? (Model.Stage.IsEmpty ? T("Reading index…") : Model.Stage);

    /// <summary>What a screen reader announces: how it ended, and not every stage, as in the main window (SP-2, SP-3).</summary>
    public string Spoken => Result?.Kind switch
    {
        null => T("Working"),
        NoticeKind.Success => Text,
        NoticeKind.Warning => T($"Warning: {Text}"),
        _ => T($"Error: {Text}"),
    };

    /// <summary>A success needs nothing more from the player.</summary>
    public bool OffersApp => Result is { Kind: not NoticeKind.Success };

    /// <summary>PoeRedux was opened, so this window has nothing left to say.</summary>
    public event Action? AppOpened;

    /// <summary>Opens the main window with the game of this shortcut, where the player can do what the result asks for.</summary>
    [RelayCommand]
    private void OpenApp()
    {
        if (!OffersApp)
            return;
        MainWindowViewModel.OpenNextWith(Model.Game);
        if (_openApp?.Invoke() == true)
            AppOpened?.Invoke();
    }

    /// <summary>The color of the dot, as <see cref="MainWindowViewModel.StatusKind"/>.</summary>
    public string Kind => Result?.Kind switch
    {
        null => "busy",
        NoticeKind.Success => "success",
        NoticeKind.Warning => "warning",
        _ => "error",
    };

    /// <summary>0 when the patches were applied, also with a warning, and else 1 (QA-4).</summary>
    public int ExitCode { get; private set; } = 1;

    /// <summary>The player ended it before anything was written.</summary>
    public bool WasStopped { get; private set; }

    public async Task RunAsync()
    {
        var applied = await Model.ApplySavedAsync(() => _stopped);
        ExitCode = applied == true ? 0 : 1;
        // A stop can come too late to have an effect, so the end of the run counts and not the click.
        WasStopped = _question is null && (applied is null ? _stopped : applied == false && MainWindowViewModel.StoppedText.Equals(Model.Notice?.Text));
        var result = applied == true ? Model.Notice!
            : _question is { } question ? new Notice(NoticeKind.Error, T($"Nothing was applied. PoeRedux has a question first: {question} Open PoeRedux and click Apply."))
            : WasStopped ? new Notice(NoticeKind.Warning, MainWindowViewModel.StoppedText)
            : applied is null && Model.NotAppliedReason is { } reason ? new Notice(NoticeKind.Error, T($"Nothing was applied. {reason}"))
            : Model.Notice!; // the error of the run
        // The button for that is in the main window.
        Result = Model.OffersRepair ? new Notice(result.Kind, result.Text.TrimPeriod() + ". " + T("Open PoeRedux and click Repair the game.")) : result;
    }

    /// <summary>Stops the run and says whether it still could: not while the index is saved (QA-8).</summary>
    public bool Stop()
    {
        if (Model.IsBusy && !Model.CanCancel && !_stopped)
        {
            Model.SayWait();
            return false;
        }
        _stopped = true;
        _ = Model.StopRunAsync();
        return true;
    }

    Task<bool> IWindowServices.ConfirmAsync(string title, string message, string confirm, string cancel)
    {
        _question = Raw(title);
        return Task.FromResult(false);
    }

    Task<string?> IWindowServices.PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);

    void IWindowServices.Open(string pathOrUrl) { }
}
