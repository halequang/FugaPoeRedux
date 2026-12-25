namespace PoeRedux.Services;

/// <summary>
/// The folder where PoeRedux keeps the user's settings, logs and backups. Tests and scripts call <see cref="StayOut"/> first:
/// the backups in it can be the only way to undo a patch.
/// </summary>
public static class AppFolder
{
    /// <summary>The folder of the person who runs this, in %LOCALAPPDATA%.</summary>
    public static string Real { get; } = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PoeRedux");

    private static bool _closed;

    /// <summary>Moves settings, logs and backups to <paramref name="folder"/>. Until the process ends, none can be set back to <see cref="Real"/>.</summary>
    public static void StayOut(string folder)
    {
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        BackupStore.BackupDirectory = Path.Combine(folder, "Backups");
        GameGraphics.Documents = Path.Combine(folder, "Documents"); // the games' settings, which are only read
        _closed = true;
    }

    /// <summary>Returns <paramref name="path"/>, for a property that says where files go.</summary>
    /// <exception cref="InvalidOperationException">It is <see cref="Real"/> or in it, after <see cref="StayOut"/>.</exception>
    public static string Check(string path)
    {
        if (_closed && (Path.GetFullPath(path) + Path.DirectorySeparatorChar)
            .StartsWith(Path.GetFullPath(Real) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A test or script must not use the user's own PoeRedux folder: " + path);
        return path;
    }
}
