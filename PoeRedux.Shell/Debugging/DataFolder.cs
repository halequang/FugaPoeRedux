#if DEBUG
using PoeRedux.Services;

namespace PoeRedux.Debugging;

/// <summary>
/// <c>--data folder</c>: the real window with its settings, backups and logs in another folder, to try things by hand or
/// from a script without touching the user's own. It does not look for installed games.
/// With <c>--apply poe1</c> after the folder it is the small window of a shortcut.
/// With <c>--crash</c> after the folder the app ends with an error as soon as the window is open.
/// With <c>--hang</c> or <c>--stay</c> the process stays after the window was closed, until <see cref="LeftBehind"/> ends it.
/// </summary>
internal static class DataFolder
{
    public static void Use(string folder)
    {
        folder = StartArguments.DataFolder = Path.TrimEndingDirectorySeparator(Directory.CreateDirectory(folder).FullName);
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        BackupStore.BackupDirectory = Path.Combine(folder, "backups");
        RunLog.LogDirectory = Path.Combine(folder, "logs");
        OneWindow.LockPath = Path.Combine(folder, "running.lock");
        Shortcut.Folder = folder;
        GameFinder.Current = null;
    }
}
#endif
