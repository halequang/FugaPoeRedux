using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// The question before an Apply that adds a lot to the backup. The BW rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    public static Phrase LargeBackupTitle(long bytes) => T($"Back up {Preflight.Size(bytes)} first?");

    /// <param name="folder">Where the backup is, to name its drive.</param>
    public static Phrase LargeBackupText(long bytes, string folder)
    {
        var drive = (Path.GetPathRoot(Path.GetFullPath(folder)) ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return T($"This changes files that are not in your backup yet. PoeRedux copies their originals first, so that Restore original can put them back. That needs up to {Preflight.Size(bytes)} on drive {drive} and takes a while.");
    }

    /// <summary>
    /// For <see cref="Preflight.AskLargeBackup"/>. The run waits on its own thread while the window asks. "Cancel" stops it like the
    /// button Cancel, and closing the app ends the waiting (CA-4).
    /// </summary>
    private Func<long, bool> LargeBackupQuestion(RunLog log)
    {
        var ui = SynchronizationContext.Current;
        var stopping = Stopping;
        return bytes =>
        {
            log.Line($"asked: back up {bytes} bytes");
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            async void Ask()
            {
                try
                {
                    var yes = Window is not null && await Window.ConfirmAsync(LargeBackupTitle(bytes),
                        LargeBackupText(bytes, BackupStore.BackupDirectory), T("Back up and apply"), T("Cancel"));
                    if (!yes)
                        Stop();
                    answer.TrySetResult(yes);
                }
                catch (Exception e)
                {
                    answer.TrySetException(e);
                }
            }
            if (ui is null)
                Ask();
            else
                ui.Post(_ => Ask(), null);
            var confirmed = answer.Task.WaitAsync(stopping).GetAwaiter().GetResult();
            log.Line(confirmed ? "confirmed" : "canceled");
            return confirmed;
        };
    }
}
