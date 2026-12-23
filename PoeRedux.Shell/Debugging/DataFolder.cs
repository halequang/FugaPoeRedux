#if DEBUG
using PoeRedux.Services;

namespace PoeRedux.Debugging;

/// <summary>
/// <c>--data folder</c>: the real window with its settings, backups and logs in another folder, to try things by hand or
/// from a script without touching the user's own. It does not look for installed games.
/// With <c>--crash</c> after the folder the app ends with an error as soon as the window is open.
/// </summary>
internal static class DataFolder
{
    public static void Use(string folder)
    {
        folder = Directory.CreateDirectory(folder).FullName;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        BackupStore.BackupDirectory = Path.Combine(folder, "backups");
        RunLog.LogDirectory = Path.Combine(folder, "logs");
        OneWindow.LockPath = Path.Combine(folder, "running.lock");
        GameFinder.Current = null;
    }
}
#endif
