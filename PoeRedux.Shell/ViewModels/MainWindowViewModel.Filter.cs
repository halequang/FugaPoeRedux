using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>Which patches Advanced shows.</summary>
public enum PatchFilter { All, On, Off, Waiting }

// The filter above the columns. The FT rules are in docs/product/redesign-additions.md. It only hides tiles: what Apply
// writes and what is saved never look at it (FT-5, FT-6).
public partial class MainWindowViewModel
{
    private PatchFilter _filter;

    // The setters are for the arrow keys. A radio button also reports that it was switched off.
    public bool ShowsAll { get => _filter == PatchFilter.All; set { if (value) Filter(PatchFilter.All); } }
    public bool ShowsOn { get => _filter == PatchFilter.On; set { if (value) Filter(PatchFilter.On); } }
    public bool ShowsOff { get => _filter == PatchFilter.Off; set { if (value) Filter(PatchFilter.Off); } }
    public bool ShowsWaiting { get => _filter == PatchFilter.Waiting; set { if (value) Filter(PatchFilter.Waiting); } }

    private int WaitingCount => Items.Count(i => i.Waits);

    /// <summary>Only while something waits (FT-2), or while it is chosen: the button must not vanish under the pointer either.</summary>
    public bool OffersWaiting => WaitingCount > 0 || ShowsWaiting;

    public string WaitingText => T($"Not applied yet: {WaitingCount}");

    /// <summary>Shows the patches that match now. A click on the chosen filter does it again (FT-3).</summary>
    [RelayCommand]
    private void Filter(PatchFilter filter)
    {
        _filter = filter;
        foreach (var item in Items)
            item.IsShown = Matches(item);
        TellFilter();
    }

    private bool Matches(PatchItemViewModel item) => _filter switch
    {
        PatchFilter.On => item.IsSelected,
        PatchFilter.Off => !item.IsSelected,
        PatchFilter.Waiting => item.Waits,
        _ => true,
    };

    // A patch that matches now comes in, such as one that a preset turned on. None goes: the player may be about to
    // switch it back (FT-3).
    private void RefreshFilter()
    {
        if (_usingPreset) // the sets on the way to a preset are no choice
            return;
        foreach (var item in Items)
            item.IsShown |= Matches(item);
        TellFilter();
    }

    // At the end of a run, when it is known what still waits. The list of what waited is of no use then.
    private void EndWaitingFilter()
    {
        if (ShowsWaiting && WaitingCount == 0)
            Filter(PatchFilter.All);
    }

    private void TellFilter()
    {
        foreach (var name in (string[])[nameof(ShowsAll), nameof(ShowsOn), nameof(ShowsOff), nameof(ShowsWaiting), nameof(OffersWaiting), nameof(WaitingText)])
            OnPropertyChanged(name);
    }
}
