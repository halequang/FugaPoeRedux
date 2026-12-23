using LibGGPK3;

namespace PoeRedux.Services;

/// <summary>
/// What a player can do about an error that stopped an Apply or a Restore. The RA rules are in docs/product/requirements.md.
/// Only causes that are certain are here: wrong advice is worse than none.
/// </summary>
public static class ErrorAdvice
{
    public const string InUse = "Another program is using a file that PoeRedux needs. Close the game and retry.";
    public const string NoRight = "Windows does not let PoeRedux change this folder. Check that it is not read-only.";
    public const string Damaged = "A game file is missing or damaged. Verify the game files in your launcher, then retry.";

    public static string DriveFull(string drive) => $"Free some space on drive {drive}, then retry.";

    /// <summary>The next step for <paramref name="error"/>, or null when the cause is not known.</summary>
    /// <param name="gamePath">The game file of the run.</param>
    public static string? For(Exception error, string gamePath)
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
        }
        // The rest of the advice is about the game's folder. An error in the backup's needs another step.
        if (error.Message.Contains(BackupStore.BackupDirectory, StringComparison.OrdinalIgnoreCase))
            return null;
        if (error is UnauthorizedAccessException || (error is IOException && (error.HResult & 0xFFFF) == 19)) // ERROR_WRITE_PROTECT
            return NoRight;
        return IsDamage(error) ? Damaged : null;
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
