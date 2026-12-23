using System.Diagnostics;

namespace PoeRedux.Services;

/// <summary>
/// Writes PoE Redux's own files, and waits a moment when another program holds one. Windows lets virus scanners, search and backup
/// programs open a file as soon as it is written, and renaming or writing it fails until they are done, mostly within milliseconds.
/// Not for the game's files: a game that is open stays open, and the player must close it.
/// </summary>
internal static class PatientFile
{
    /// <summary>For the backup, on a worker thread: a run that fails here costs the player much more than the wait.</summary>
    public static readonly TimeSpan Backup = TimeSpan.FromSeconds(2);

    /// <summary>For the settings: they are saved on the window's thread, which must not seem stuck.</summary>
    public static readonly TimeSpan Settings = TimeSpan.FromMilliseconds(300);

    /// <summary>Puts <paramref name="text"/> in place of the file at once: a crash leaves the old file or the new one.</summary>
    public static void Replace(string path, string text, TimeSpan patience)
    {
        var temp = path + ".tmp";
        Try(() => File.WriteAllText(temp, text), patience);
        Move(temp, path, overwrite: true, patience);
    }

    public static void Move(string from, string to, bool overwrite, TimeSpan patience) =>
        Try(() => File.Move(from, to, overwrite), patience);

    /// <summary>Runs <paramref name="step"/> again while a file is held, for <paramref name="patience"/>. Then its last error is thrown.</summary>
    internal static void Try(Action step, TimeSpan patience)
    {
        var start = Stopwatch.GetTimestamp();
        for (var wait = 10; ; wait = Math.Min(wait * 2, 200))
        {
            try
            {
                step();
                return;
            }
            catch (Exception e) when (MayBeHeld(e) && Stopwatch.GetElapsedTime(start).TotalMilliseconds + wait <= patience.TotalMilliseconds)
            {
                Thread.Sleep(wait);
            }
        }
    }

    // Replacing a file that is open says "access denied", as a missing right does, so that is tried again too.
    private static bool MayBeHeld(Exception e) => OperatingSystem.IsWindows()
        && (e is UnauthorizedAccessException || (e is IOException && (e.HResult & 0xFFFF) is 32 or 33)); // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
}
