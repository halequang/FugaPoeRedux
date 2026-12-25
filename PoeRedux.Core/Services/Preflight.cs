using PoeRedux.Models;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>A check before Apply or Restore found what is in the way. Nothing was written.</summary>
/// <param name="cause">The error Windows gave, for the log: its number and path (SB-6).</param>
public class PreflightException(Phrase said, Exception? cause = null) : SaidException(said, cause);

/// <summary>Files that the run would change have the Read-only attribute, which the player can have removed (RO-2).</summary>
public sealed class ReadOnlyFilesException(Phrase said, IReadOnlyList<string> files) : PreflightException(said)
{
    /// <summary>Their full paths.</summary>
    public IReadOnlyList<string> Files => files;
}

/// <summary>
/// What is checked before a run writes anything, so that the player can fix it and go on. The AP rules are in
/// docs/product/requirements.md; the texts are those of <see cref="ErrorAdvice"/>, which covers what still fails during the run.
/// </summary>
/// <param name="gamePath">Content.ggpk or Bundles2\_.index.bin.</param>
/// <param name="restoring">Whether the run is a Restore, for the end of each message (AP-5).</param>
/// <param name="log">Where a check that cannot be made is noted (AP-6).</param>
public sealed class Preflight(string gamePath, PoeGame game, bool restoring, Action<string>? log = null)
{
    private Phrase Again => restoring ? T("then restore again.") : T("then apply again.");

    /// <summary>Free space by drive root; tests replace it. Null means the drive cannot tell.</summary>
    public Func<string, long?> FreeSpace { get; init; } = Free;

    /// <summary>From more bytes than this of new originals, the player is asked first (BW-1); tests lower it.</summary>
    public static long LargeBackup { get; set; } = 1L << 30;

    /// <summary>
    /// Asks whether the run may add this many bytes of originals to the backup, or null to go on without asking. It is called on the
    /// thread of the run, which waits for the answer.
    /// </summary>
    public Func<long, bool>? AskLargeBackup { get; init; }

    /// <summary>
    /// Asks about a large backup, once everything else is checked and before anything is written (BW-1). Originals that the backup has
    /// already are not in <paramref name="newOriginals"/> (BW-2). It is counted before compression, as in <see cref="Room"/>.
    /// </summary>
    /// <exception cref="OperationCanceledException">The player said no.</exception>
    public void ConfirmBackup(long newOriginals)
    {
        if (newOriginals > LargeBackup && AskLargeBackup is { } ask && !ask(newOriginals))
            throw new OperationCanceledException();
    }

    /// <summary>
    /// The checks before the game file is opened: no file is read-only (RO-1), then in the order of AP-1 the game is closed, and the folder can be written.
    /// They open the file and make one small file that deletes itself, so they take a few milliseconds (AP-8).
    /// </summary>
    /// <param name="trying">For Try, which writes nothing: the folder is not tested by making a file in it (TF-1).</param>
    /// <exception cref="PreflightException">The first check that failed.</exception>
    public void BeforeOpening(bool trying = false)
    {
        // First, because Windows would only say "access denied", without the reason.
        if (ReadOnlyFiles() is { Count: > 0 } files)
        {
            files.ForEach(f => log?.Invoke("read-only: " + f));
            var name = Path.GetFileName(files[0]);
            throw new ReadOnlyFilesException(files.Count == 1
                ? T($"{name} is read-only. Clear that in its properties, {Again}")
                : T($"{name} and {files.Count - 1:N0} more are read-only. Clear that in their properties, {Again}"), files);
        }

        // The file decides, not a list of program names (AP-2): the game keeps it open while it runs.
        try
        {
            using var _ = new FileStream(gamePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        }
        catch (IOException e) when ((e.HResult & 0xFFFF) is 32 or 33) // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
        {
            throw new PreflightException(T($"Close {(game == PoeGame.PoE2 ? "Path of Exile 2" : "Path of Exile")}, {Again}"), e);
        }
        catch (Exception e) when (e is UnauthorizedAccessException || (e is IOException && (e.HResult & 0xFFFF) == 19))
        {
            throw NoRight(e);
        }

        if (trying)
            return;
        try
        {
            using var _ = new FileStream(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gamePath))!, $"PoeRedux-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw NoRight(e);
        }
    }

    // The game file and PoeRedux's own bundles, which a run replaces. The game's bundles are only read.
    private List<string> ReadOnlyFiles()
    {
        List<string> files = [gamePath];
        if (gamePath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
            && Path.Combine(Path.GetDirectoryName(Path.GetFullPath(gamePath))!, PatchIndex.BundleFolder) is var folder && Directory.Exists(folder))
            files.AddRange(Directory.EnumerateFiles(folder, PatchIndex.BundlePattern).Order(StringComparer.Ordinal));
        return files.FindAll(IsReadOnly);
    }

    private static bool IsReadOnly(string file)
    {
        // What cannot be looked at is left to the checks that follow.
        try { return File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Removes the attribute from the files that the player was told about, and changes nothing else (RO-2).</summary>
    public static void ClearReadOnly(IEnumerable<string> files)
    {
        foreach (var file in files.Where(IsReadOnly))
            File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
    }

    private PreflightException NoRight(Exception cause) =>
        new(T($"Windows does not let PoeRedux change this folder. Check that it is not read-only, {Again}"), cause);

    /// <summary>The bundles that the run reads are there (AP-1). Bundles inside Content.ggpk are always there.</summary>
    /// <param name="bundles">Paths of bundles in the index, such as Folders/x.bundle.bin.</param>
    /// <exception cref="PreflightException">One is missing.</exception>
    public void BundlesExist(IEnumerable<string> bundles)
    {
        if (!gamePath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
            return;
        var root = Path.GetDirectoryName(Path.GetFullPath(gamePath))!;
        foreach (var bundle in bundles.Distinct(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(root, bundle)))
            {
                log?.Invoke("missing bundle: " + bundle);
                throw new PreflightException(T($"A game file is missing. Verify the game files in your launcher, {Again}"));
            }
        }
    }

    /// <summary>
    /// There is room for what the run will write (AP-3): <paramref name="gameBytes"/> on the game's drive and
    /// <paramref name="backupBytes"/> on the backup's, added up when they are one drive. Both are counted before compression,
    /// so the need is never too low (AP-4).
    /// </summary>
    /// <exception cref="PreflightException">A drive has too little free space.</exception>
    public void Room(long gameBytes, long backupBytes)
    {
        var needs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        void Need(string path, long bytes)
        {
            if (bytes <= 0)
                return;
            var drive = Path.GetPathRoot(Path.GetFullPath(path)) ?? "";
            needs[drive] = needs.GetValueOrDefault(drive) + bytes;
        }
        Need(gamePath, gameBytes);
        Need(BackupStore.BackupDirectory, backupBytes);

        foreach (var (drive, need) in needs)
        {
            if (FreeSpace(drive) is not { } free)
            {
                log?.Invoke($"preflight: free space on {drive} unknown, needs up to {need:N0} bytes");
                continue;
            }
            if (free < need)
            {
                var name = drive.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                throw new PreflightException(T($"Drive {(name.Length > 0 ? name : drive)} needs up to {Size(need - free)} more. Free some space, {Again}"));
            }
        }
    }

    // Rounded up, so that freeing what it says is always enough.
    public static Phrase Size(long bytes) => bytes >= 1L << 30
        ? T($"{Math.Ceiling(bytes / (double)(1L << 30) * 10) / 10:0.0} GB")
        : T($"{Math.Max(1, Math.Ceiling(bytes / (double)(1L << 20))):0} MB");

    private static long? Free(string drive)
    {
        try { return new DriveInfo(drive).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; } // such as a network folder
    }
}
