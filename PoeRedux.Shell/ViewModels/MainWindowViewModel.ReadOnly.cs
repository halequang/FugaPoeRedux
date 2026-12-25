using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;

namespace PoeRedux.ViewModels;

// Read-only game files: the run stopped before it wrote, and one click removes the attribute and runs again (RO-2).
public partial class MainWindowViewModel
{
    private sealed record ReadOnlyStop(Notice Notice, string Path, IReadOnlyList<string> Files, Func<Task> Again);

    private ReadOnlyStop? _readOnly;

    // What the button would do again. A round of a search is not the same as Apply.
    private Func<Task>? _again;

    // Only while its notice shows, and for the file it is about: the button must never change another install.
    private bool OffersClearReadOnly => !IsBusy && _readOnly is { } stop && ReferenceEquals(Notice, stop.Notice) && stop.Path == GamePath.Trim();

    [RelayCommand]
    private async Task ClearReadOnlyAsync()
    {
        if (Offer != StatusOffer.ReadOnly || _readOnly is not { } stop)
            return;
        using (var log = RunLog.Start("clear-read-only", Game.ToString()))
        {
            foreach (var file in stop.Files)
                log.Line("file: " + file);
            try
            {
                Preflight.ClearReadOnly(stop.Files);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Line($"error: 0x{e.HResult:X8} {e}");
                Notice = ErrorNotice(e, stop.Path);
                return;
            }
        }
        Notice = null; // it is no longer true, also when nothing runs because the choices changed since
        await stop.Again();
    }

#if DEBUG
    // For RenderMode, which has no game: the longer text, with three files.
    internal void ShowReadOnly()
    {
        var file = Phrase.Raw("_.index.bin");
        var notice = new Notice(NoticeKind.Error, Phrase.T($"{file} and {2:N0} more are read-only. Clear that in their properties, {Phrase.T("then apply again.")}"));
        _readOnly = new ReadOnlyStop(notice, GamePath.Trim(), [], () => Task.CompletedTask);
        Notice = notice;
    }
#endif
}
