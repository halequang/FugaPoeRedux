using CommunityToolkit.Mvvm.Input;
using PoeRedux.Patches;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>A panel with a list that can be searched, and actions for all rows shown in it (bulk-select).</summary>
public abstract partial class BulkViewModel : SettingsViewModel
{
    private int _shown;
    private int _shownOn;
    private Action? _undo;
    private bool _working;

    protected BulkViewModel(IPatch patch) : base(patch) =>
        // Every other change ends the undo: it would take that change back too (BS-4).
        Changed += (_, _) => { if (!_working) SetUndo(null); };

    public string TurnOnText => _shown == 0 ? T("Turn on shown") : T($"Turn on {_shown:N0} shown");

    /// <summary>For a screen reader; the button itself stands next to <see cref="TurnOnText"/>.</summary>
    public string TurnOffName => T($"Turn off {_shown:N0} shown");

    public bool HasShown => _shown > 0;
    public bool CanUndoBulk => _undo is not null;

    private bool CanTurnOn() => _shownOn < _shown;
    private bool CanTurnOff() => _shownOn > 0;

    [RelayCommand(CanExecute = nameof(CanTurnOn))]
    private void TurnOnShown() => Bulk(() => SwitchShown(true));

    [RelayCommand(CanExecute = nameof(CanTurnOff))]
    private void TurnOffShown() => Bulk(() => SwitchShown(false));

    [RelayCommand(CanExecute = nameof(CanUndoBulk))]
    private void UndoBulk()
    {
        if (_undo is { } undo)
            Bulk(() => { undo(); return null; });
    }

    /// <summary>Switches the shown rows and tells the panel once.</summary>
    /// <returns>What brings back the choices from before.</returns>
    protected abstract Action SwitchShown(bool on);

    /// <summary>Runs an action for many rows as one change, and keeps the undo it returns.</summary>
    protected void Bulk(Func<Action?> action)
    {
        _working = true;
        try { SetUndo(action()); }
        finally { _working = false; }
    }

    /// <summary>Call when the shown rows or their switches changed.</summary>
    protected void CountShown(int shown, int on)
    {
        (_shown, _shownOn) = (shown, on);
        OnPropertyChanged(nameof(TurnOnText));
        OnPropertyChanged(nameof(TurnOffName));
        OnPropertyChanged(nameof(HasShown));
        TurnOnShownCommand.NotifyCanExecuteChanged();
        TurnOffShownCommand.NotifyCanExecuteChanged();
    }

    // Called after an Apply.
    public override void ShowGone() => SetUndo(null);

    private void SetUndo(Action? undo)
    {
        _undo = undo;
        OnPropertyChanged(nameof(CanUndoBulk));
        UndoBulkCommand.NotifyCanExecuteChanged();
    }
}
