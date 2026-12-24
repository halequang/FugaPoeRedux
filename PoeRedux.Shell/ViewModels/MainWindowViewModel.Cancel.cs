using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Stopping an Apply or a Restore. The CA rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    public static readonly Phrase StoppedText = T("Stopped. No game file was changed.");
    public static readonly Phrase StopQuestion = T("PoeRedux is still working on the game. If you stop now, the game stays as it was before.");

    /// <summary>
    /// How long Cancel does nothing after a run began. It takes the place of Apply, so the second click of a double click
    /// would stop what the first one started.
    /// </summary>
    public static TimeSpan CancelDelay { get; set; } = TimeSpan.FromSeconds(0.6);

    private CancellationTokenSource? _stop;
    private TaskCompletionSource _run = new();
    private long _runBegan;

    private CancellationToken Stopping => _stop?.Token ?? CancellationToken.None;

    /// <summary>Whether Cancel stands in the place of Apply (CA-1).</summary>
    [ObservableProperty]
    public partial bool OffersCancel { get; set; }

    /// <summary>Whether the run can still be stopped: not while the index is saved (CA-3).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CancelTip))]
    public partial bool CanCancel { get; set; }

    public string CancelTip => CanCancel ? T("Stops and leaves the game as it was before") : BusyText;

    private void BeginRun(bool stoppable)
    {
        _stop = stoppable ? new CancellationTokenSource() : null;
        _run = new TaskCompletionSource();
        _runBegan = System.Environment.TickCount64;
        OffersCancel = CanCancel = stoppable;
    }

    private void EndRun()
    {
        OffersCancel = CanCancel = false;
        _stop = null;
        _run.TrySetResult();
    }

    // Whether progress is shown. After Cancel the bar says "Stopping…", unless it came too late.
    private bool GoesOn(PatchStage stage)
    {
        if (stage == PatchStage.Saving)
        {
            CanCancel = false;
            return true;
        }
        return !Stopping.IsCancellationRequested;
    }

    [RelayCommand]
    private void CancelRun()
    {
        if (System.Environment.TickCount64 - _runBegan >= CancelDelay.TotalMilliseconds)
            Stop();
    }

    private void Stop()
    {
        if (!CanCancel)
            return;
        CanCancel = false;
        Stage = T("Stopping…");
        ProgressIsIndeterminate = true;
        _stop?.Cancel();
    }

    /// <summary>Stops the run, if it still can be, and waits for its end.</summary>
    public Task StopRunAsync()
    {
        if (!IsBusy)
            return Task.CompletedTask;
        var run = _run.Task;
        Stop();
        return run;
    }

    /// <summary>Tells a player who closes the window why it stays open.</summary>
    public void SayWait()
    {
        if (IsBusy)
            Stage = BusyText;
    }
}
