using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Starting the game after an Apply or Restore. The LN rules are in docs/product/window-additions.md.
public partial class MainWindowViewModel
{
    /// <summary>What asks Steam to start this install, or null when it is not from Steam or was not looked at yet (LN-2).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersStart), nameof(OffersRoundStart))]
    public partial string? StartLink { get; set; }

    /// <summary>The look at whether Steam can start the game; tests wait for it.</summary>
    public Task StartCheck { get; private set; } = Task.CompletedTask;

    public string StartText => T($"Start {WrongGameException.ShortName(Game)}");

    /// <summary>Whether the status bar offers to start the game: after a run that worked, and only beside "Problem in the game?" (LN-1).</summary>
    public bool OffersStart => StartLink is not null && Notice is { GameIsReady: true } && !IsBusy && !IsSearching && !ShowsSetup
        && Offer is StatusOffer.None or StatusOffer.Search;

    /// <summary>Whether the search for a bad patch offers it: when a round is in the game and the player has to look (LN-4).</summary>
    public bool OffersRoundStart => StartLink is not null && SearchAsks && Notice is not { Kind: NoticeKind.Error };

    [RelayCommand]
    private void StartGame()
    {
        if (StartLink is { } link && (OffersStart || OffersRoundStart) && !IsBusy)
            Window?.Open(link);
    }

    // Reads Steam's files beside the game, in the background: the drive may be slow to answer.
    private void LookForStart()
    {
        StartLink = null;
        if (PathProblem is null)
            StartCheck = LookAsync(Game, GamePath.Trim());

        async Task LookAsync(Models.PoeGame game, string path)
        {
            var link = await Task.Run(() => GameFinder.SteamLink(game, path));
            if (game == Game && path == GamePath.Trim())
                StartLink = link;
        }
    }
}
