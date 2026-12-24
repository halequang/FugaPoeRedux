using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// The list of installs beside the path. The RI rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    /// <summary>The installs of this game to choose from, filled when the list opens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKnownInstalls))]
    public partial IReadOnlyList<KnownInstall> KnownInstalls { get; set; } = [];

    public bool HasKnownInstalls => KnownInstalls.Count > 0;

    /// <summary>What stands in the list before there is one, or when it is empty.</summary>
    [ObservableProperty]
    public partial Phrase InstallsNote { get; set; } = Phrase.Empty;

    // Only the answer for the last opening counts.
    private int _listing;

    /// <summary>Fills the list: first what the app remembers, then with what the launchers say.</summary>
    public async Task ListInstallsAsync()
    {
        var (turn, game, current) = (++_listing, Game, GamePath.Trim());
        var recent = _settings.For(game).Recent.ToList();
        KnownInstalls = [];
        InstallsNote = T("Looking for installs…");
        await Show([]);
        if (_finder is not null)
            await Show((await _finder.FindAsync()).Installs);
        if (turn == _listing)
            InstallsNote = T("No install of this game was found. Click Change to choose its file.");

        async Task Show(IReadOnlyList<FoundInstall> found)
        {
            if (turn != _listing)
                return;
            var list = await Task.Run(() => Services.KnownInstalls.List(game, recent, current, found));
            if (turn == _listing)
                KnownInstalls = list;
        }
    }

    [RelayCommand]
    private void UseInstall(KnownInstall install)
    {
        if (CanChoose && install.Exists)
            GamePath = install.Path;
    }

    /// <summary>Takes an install off the list. Its game and its backup are not touched (RI-3).</summary>
    [RelayCommand]
    private async Task ForgetInstallAsync(KnownInstall install)
    {
        var game = Game;
        // The drive may be back, or the game patched, since the list was made.
        if (!install.CanForget || await Task.Run(() => Services.KnownInstalls.MustStay(game, install.Path)))
        {
            await ListInstallsAsync();
            return;
        }
        _settings.For(game).Recent.Remove(install.Path);
        _playerChanged = true;
        SaveSettings();
        if (game == Game)
            KnownInstalls = [.. KnownInstalls.Where(i => i.Path != install.Path)];
    }
}
