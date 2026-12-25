using LibGGPK3;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>
/// What a player can do about an error that stopped an Apply or a Restore. The RA and SB rules are in docs/product/requirements.md.
/// Only causes that are certain are here: wrong advice is worse than none.
/// </summary>
public static class ErrorAdvice
{
    public static readonly Phrase InUse = T("Another program is using a file that PoeRedux needs. Close the game and retry.");
    public static readonly Phrase NoRight = T("Windows does not let PoeRedux change this folder. Check that it is not read-only.");
    public static readonly Phrase Damaged = T("A game file is missing or damaged. Verify the game files in your launcher, then retry.");

    // The app never says to turn protection off.
    private static readonly Phrase BeforeAllowing = " " + T("Before you allow a file, compare the checksum as the README says.");
    public static readonly Phrase Blocked = T("A security program blocked PoeRedux. Look at its list of blocked files.") + BeforeAllowing;

    /// <summary>For access that is denied without a reason the app can see. It cannot know that a security program did it.</summary>
    public static Phrase MayBeBlocked(string file) =>
        T($"Windows denied access to {file}. A security program may be the cause: look at its list of blocked files.") + BeforeAllowing;

    public static Phrase DriveFull(string drive) => T($"Free some space on drive {drive}, then retry.");

    /// <summary>The next step for <paramref name="error"/>, or null when the cause is not known.</summary>
    /// <param name="gamePath">The game file of the run.</param>
    public static Phrase? For(Exception error, string gamePath)
    {
        while (error is AggregateException { InnerException: { } inner })
            error = inner;
        // The low half of an HResult is the Windows error.
        switch (error is IOException ? error.HResult & 0xFFFF : 0)
        {
            case 32 or 33: // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
                return InUse;
            case 39 or 112: // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
                return DriveFull(FullDrive(error, gamePath));
            case 225 or 226: // ERROR_VIRUS_INFECTED, ERROR_VIRUS_DELETED
                return Blocked;
        }
        // The rest of the advice is about the game's folder. An error in the backup's needs another step.
        if (error.Message.Contains(BackupStore.BackupDirectory, StringComparison.OrdinalIgnoreCase))
            return null;
        if (error is UnauthorizedAccessException && DeniedFile(error.Message) is { } file)
        {
            if (IsHeld(file))
                return InUse;
            if (CanWriteBeside(file))
                return MayBeBlocked(Path.GetFileName(file));
        }
        if (error is UnauthorizedAccessException || (error is IOException && (error.HResult & 0xFFFF) == 19)) // ERROR_WRITE_PROTECT
            return NoRight;
        return IsDamage(error) ? Damaged : null;
    }

    /// <summary>
    /// Whether a patch that ends with <paramref name="error"/> while it plans is at fault itself, so that the others can go on (OB-1).
    /// Trouble with a drive, the game's files or the memory would hit them too, and stops the run (OB-5).
    /// </summary>
    internal static bool IsOfPatch(Exception error) =>
        error is not (OperationCanceledException or IOException or UnauthorizedAccessException or OutOfMemoryException or DamagedOriginalException) && !IsDamage(error);

    // The file in "Access to the path '...' is denied.", if it is there and not read-only. The text is always English: the
    // release has no other language of .NET.
    private static string? DeniedFile(string message)
    {
        var (start, end) = (message.IndexOf('\''), message.LastIndexOf('\''));
        return end > start && message[(start + 1)..end] is var path && File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)
            ? path : null;
    }

    private static bool IsHeld(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException e) { return (e.HResult & 0xFFFF) is 32 or 33; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static bool CanWriteBeside(string file)
    {
        try
        {
            using var test = new FileStream(Path.Combine(Path.GetDirectoryName(file)!, $"PoeRedux-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // InvalidDataException is not here: the app's own readers throw it, also for a table that is whole but has a new layout,
    // and verifying the files would not help then.
    private static bool IsDamage(Exception e) =>
        e is FileNotFoundException or DirectoryNotFoundException or GGPKBrokenException
        || (e is not InvalidDataException && BackupStore.IsDamage(e))
        // LibBundle3 has no type of its own for a chunk that Oodle refuses.
        || (e.GetType() == typeof(Exception) && e.Message.StartsWith("Failed to decompress", StringComparison.Ordinal));

    // Windows names the file in most of these errors. Otherwise the drive with less room is the likely one.
    private static string FullDrive(Exception error, string gamePath)
    {
        string[] drives = [Drive(gamePath), Drive(BackupStore.BackupDirectory)];
        return Array.Find(drives, d => d.Length > 1 && error.Message.Contains(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            ?? drives.MinBy(Room)!;
    }

    private static string Drive(string path) =>
        Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 1 } root ? root.TrimEnd(Path.DirectorySeparatorChar) : "/";

    private static long Room(string drive)
    {
        try { return new DriveInfo(drive).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return long.MaxValue; } // such as a network folder
    }
}
