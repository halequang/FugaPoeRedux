using CommunityToolkit.Mvvm.ComponentModel;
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
    private Phrase? _question;
    private bool _stopped;

    public QuickApplyViewModel(PoeGame game, Func<OodleProblem?>? checkOodle = null, Func<PoeGame, List<IPatch>>? catalog = null)
    {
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
    [NotifyPropertyChangedFor(nameof(Text), nameof(Kind), nameof(IsRunning))]
    public partial Notice? Result { get; internal set; }

    public bool IsRunning => Result is null;

    /// <summary>The stage, then the result (QA-3).</summary>
    public string Text => Result?.Text ?? (Model.Stage.IsEmpty ? T("Reading index…") : Model.Stage);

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

    public async Task RunAsync()
    {
        var applied = await Model.ApplySavedAsync(() => _stopped);
        ExitCode = applied ? 0 : 1;
        Result = applied ? Model.Notice!
            : _question is { } question ? new Notice(NoticeKind.Error, T($"Nothing was applied. PoeRedux has a question first: {question} Open PoeRedux and click Apply."))
            : _stopped ? new Notice(NoticeKind.Warning, MainWindowViewModel.StoppedText)
            : Model.NotAppliedReason is { } reason ? new Notice(NoticeKind.Error, T($"Nothing was applied. {reason}"))
            : Model.Notice!; // the error of the run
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
