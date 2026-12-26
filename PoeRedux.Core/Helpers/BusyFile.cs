using System.Diagnostics;
using System.Text;

namespace PoeRedux.Helpers;

/// <summary>
/// Changes to files that another program may hold for a moment. Windows then refuses a rename or a delete, mostly of a file
/// that was just written; a virus scanner or the search index can do that. The same step is tried again for a short time,
/// and an error that stays is thrown.
/// </summary>
internal static class BusyFile
{
    /// <summary>How long a run waits. It happens on a worker thread, and stopping an Apply costs the player more.</summary>
    public static readonly TimeSpan RunPatience = TimeSpan.FromSeconds(2);

    /// <summary>For the window's own thread, and for steps that may fail.</summary>
    public static readonly TimeSpan ShortPatience = TimeSpan.FromMilliseconds(300);

    /// <summary>Gives <paramref name="from"/> the name <paramref name="to"/>.</summary>
    public static void Move(string from, string to, bool overwrite, TimeSpan patience)
    {
        try { Try(() => File.Move(from, to, overwrite), patience); }
        catch (UnauthorizedAccessException e)
        {
            // Windows does not say which file it was, and the advice for the player depends on it.
            throw new UnauthorizedAccessException($"Access to the path '{to}' is denied.", e);
        }
    }

    /// <summary>Writes <paramref name="text"/> beside <paramref name="path"/> and puts it in place in one step, so that a crash leaves the old file or the new one.</summary>
    public static void Write(string path, string text, TimeSpan patience)
    {
        var temp = path + ".tmp";
        Try(() => File.WriteAllText(temp, text), patience);
        Move(temp, path, overwrite: true, patience);
    }

    /// <summary>As <see cref="Write"/>, but the bytes are on the drive before they get the name: a power cut leaves the old file or the new one too.</summary>
    public static void WriteToDisk(string path, string text, TimeSpan patience)
    {
        var temp = path + ".tmp";
        Try(() =>
        {
            using var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None);
            file.Write(new UTF8Encoding(false).GetBytes(text));
            FlushToDisk(file);
        }, patience);
        Move(temp, path, overwrite: true, patience);
    }

    /// <summary>For tests: called with each file once its bytes, or its new name, are on the drive.</summary>
    internal static Action<string>? Flushed { get; set; }

    public static void FlushToDisk(FileStream file)
    {
        file.Flush(flushToDisk: true);
        Flushed?.Invoke(file.Name);
    }

    /// <summary>
    /// Brings the new name of a file to the drive after a <see cref="Move"/>. Windows does that when any handle of the file is
    /// flushed, and earlier changes of names on the same drive go with it. The bytes are there already, so a file that
    /// somebody holds is left to Windows.
    /// </summary>
    public static void FlushName(string path)
    {
        try
        {
            Try(() =>
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
                FlushToDisk(file);
            }, ShortPatience);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Deletes a file that the app can do without deleting. Returns whether it is gone.</summary>
    public static bool TryDelete(string path) => TryDelete(path, ShortPatience);

    /// <inheritdoc cref="TryDelete(string)"/>
    public static bool TryDelete(string path, TimeSpan patience)
    {
        try
        {
            Try(() => File.Delete(path), patience);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static void Try(Action step, TimeSpan patience)
    {
        var clock = Stopwatch.StartNew();
        for (var wait = 10; ; wait = Math.Min(wait * 2, 200))
        {
            try
            {
                step();
                return;
            }
            catch (Exception e) when (IsInUse(e) && clock.Elapsed < patience) { }
            Thread.Sleep(wait);
        }
    }

    // Access denied is what a rename onto an open file gives. A block by a security program (225, 226) is not tried again.
    private static bool IsInUse(Exception error) => error is UnauthorizedAccessException
        || (error is IOException && OperatingSystem.IsWindows() && (error.HResult & 0xFFFF) is 32 or 33);
}
