using PoeRedux.Helpers;
using PoeRedux.Models;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>An install that PoeRedux has a backup of.</summary>
/// <param name="Path">Its game file, or null when nothing says where it is.</param>
/// <param name="Files">Patched files, as far as the backup knows.</param>
/// <param name="Rebuilt">The backup list was made again from the archives, so that a restore may put back older files (BR-3).</param>
public sealed record PatchedInstall(PoeGame Game, string? Path, int Files, bool Rebuilt)
{
    public string Name => WrongGameException.ShortName(Game) + (Path is null ? "" : ", " + System.IO.Path.GetDirectoryName(Path));
}

/// <summary>An install that could not be restored, so that nothing of it may be deleted.</summary>
public sealed class NotRestoredException(Phrase said) : SaidException(said);

/// <summary>Takes PoeRedux off the PC: every install is restored, then its own files go. The LC rules are in docs/product/requirements.md.</summary>
public static class Removal
{
    /// <summary>The app's own folder, with the settings.</summary>
    public static string Folder => Path.GetDirectoryName(Path.GetFullPath(AppSettings.FilePath))!;

    /// <summary>Every install with a backup (LC-2). It only reads.</summary>
    /// <exception cref="Exception">A backup cannot be read, so it is not known what depends on it.</exception>
    public static IReadOnlyList<PatchedInstall> Installs(AppSettings settings)
    {
        var installs = new List<PatchedInstall>();
        foreach (var game in Enum.GetValues<PoeGame>())
        {
            var stores = BackupStore.All(game);
            foreach (var store in stores)
            {
                var path = store.Install;
                // A backup of an old version does not name its game, and a moved game is not where the backup says.
                if (path is null || !File.Exists(path))
                {
                    var chosen = settings.For(game).Path;
                    if (File.Exists(chosen) && !stores.Any(s => s.Install is not null && BackupStore.SameFile(s.Install, chosen)))
                        path = Path.GetFullPath(chosen);
                }
                installs.Add(new PatchedInstall(game, path, store.Entries.Count(e => e.Value.IsPatched), store.Repair == BackupRepair.Rebuilt));
            }
        }
        return installs;
    }

    /// <summary>Restores one install, which also deletes its backup when all of it could be put back (LC-3).</summary>
    /// <exception cref="Exception">It is not restored, or not all of it. What the backup still needs is kept.</exception>
    public static PatchResult Restore(PatchedInstall install, IProgress<PatchProgress>? progress = null, Action<string>? log = null)
    {
        if (install.Path is not { } path || !File.Exists(path))
            throw new NotRestoredException(T("Its game file was not found. If you deleted this game, delete PoeRedux's folder yourself"));
        var preflight = new Preflight(path, install.Game, restoring: true, log);
        preflight.BeforeOpening();
        return GameIndex.Use(path, parsePaths: false, index =>
        {
            var store = BackupStore.Open(install.Game, path, index);
            if (store.Entries.Count == 0)
                throw new NotRestoredException(T("The chosen game file is not the one this backup is from"));
            var result = PatchRunner.Restore(index, store, progress, preflight);
            if (result.UnknownFiles is { Count: > 0 })
                throw new NotRestoredException(T("The game's files were damaged: verify them in your launcher"));
            if (store.LostCount > 0)
                throw new NotRestoredException(T("Some files are still patched and have no backup: verify the game files in your launcher"));
            return result;
        });
    }

    /// <summary>
    /// Deletes the backups' leftovers, the logs and the settings, in that order (LC-4). Only files that PoeRedux makes: anything
    /// else stays, and its folder with it. Returns the files that could not be deleted.
    /// </summary>
    /// <exception cref="InvalidOperationException">An install still needs its backup. Nothing was deleted.</exception>
    public static IReadOnlyList<string> DeleteFiles()
    {
        var games = Enum.GetValues<PoeGame>();
        if (games.Any(g => BackupStore.All(g).Count > 0))
            throw new InvalidOperationException("A game still needs its backup.");

        var left = new List<string>();
        foreach (var game in games)
        {
            foreach (var folder in BackupStore.Folders(game))
            {
                Delete(folder, BackupStore.Prefix(game) + ".*", left);
                if (!Same(folder, BackupStore.BackupDirectory))
                    DeleteIfEmpty(folder);
            }
        }
        DeleteIfEmpty(BackupStore.BackupDirectory);
        Delete(RunLog.LogDirectory, "*.log", left);
        Delete(RunLog.LogDirectory, "crash.unread", left);
        DeleteIfEmpty(RunLog.LogDirectory);
        // With its copies: settings.json.tmp and the one of a file that could not be read.
        Delete(Folder, Path.GetFileName(AppSettings.FilePath) + "*", left);
        return left;
    }

    /// <summary>The last step, when the window is closed and <paramref name="lockFile"/> is let go of: that file and the empty folder.</summary>
    public static void Finish(string lockFile)
    {
        BusyFile.TryDelete(lockFile);
        DeleteIfEmpty(Folder);
    }

    private static bool Same(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static void Delete(string folder, string pattern, List<string> left)
    {
        if (Directory.Exists(folder))
            left.AddRange(Directory.GetFiles(folder, pattern).Where(f => !BusyFile.TryDelete(f)));
    }

    private static void DeleteIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* an empty folder does no harm */ }
    }
}
