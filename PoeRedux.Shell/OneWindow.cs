using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux;

/// <summary>
/// Keeps PoeRedux to one window for each Windows user. The first copy holds a file open that nobody else can open; Windows
/// lets go of it when the process ends, also after a crash. A later copy asks the first through a pipe to come to the front.
/// </summary>
public sealed class OneWindow : IDisposable
{
    public enum Start
    {
        /// <summary>No other copy runs: open the window.</summary>
        First,
        /// <summary>The window of the other copy came to the front.</summary>
        Shown,
        /// <summary>Another copy runs, but it did not answer in time.</summary>
        NoAnswer,
    }

    public static readonly Phrase NoAnswerText = T("PoeRedux is already open but does not answer. Wait a moment, then try again. "
        + "If that does not help, sign out of Windows and in again.");

    // In the user's own folder, so that the place of the exe does not matter.
    public static string LockPath { get; set => field = Services.AppFolder.Check(value); } = Path.Combine(Services.AppFolder.Real, "running.lock");

    private readonly FileStream? _lock;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();

    private OneWindow(FileStream? held, string pipe) => (_lock, _pipe) = (held, pipe);

    /// <summary>Becomes the first copy, or asks the one that runs to show its window.</summary>
    /// <param name="window">Set for <see cref="Start.First"/>. Keep it until the process ends.</param>
    /// <param name="takesOver">An update started this copy, and the one that runs is about to close: wait for that instead of asking it.</param>
    public static Start Open(TimeSpan patience, out OneWindow? window, bool takesOver = false)
    {
        using var timeout = new CancellationTokenSource(patience);
        var path = Path.GetFullPath(LockPath);
        var pipe = "PoeRedux-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
        while (true)
        {
            // Tried again each time: the first copy may be closing, or a scanner may have the file open for a moment.
            if (TryLock(path, out var held))
            {
                window = new OneWindow(held, pipe);
                return Start.First;
            }
            window = null;
            // Its window would come to the front, this copy would end, and then that one closes too (SU-8).
            if (takesOver && !timeout.IsCancellationRequested)
            {
                Thread.Sleep(50);
                continue;
            }
            if (Task.Run(() => AskAsync(pipe, timeout.Token)).GetAwaiter().GetResult())
                return Start.Shown;
            if (timeout.IsCancellationRequested)
                return Start.NoAnswer;
        }
    }

    // False only when another process holds the file. Any other fault must not keep the app from starting.
    private static bool TryLock(string path, out FileStream? held)
    {
        held = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException e) when (IsInUse(e)) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return true;
    }

    // ERROR_SHARING_VIOLATION, or EWOULDBLOCK on Linux and macOS.
    private static bool IsInUse(IOException e) =>
        OperatingSystem.IsWindows() ? (e.HResult & 0xFFFF) == 32 : e.HResult is 11 or 35;

    // First copy: its process id. Second copy: one byte, once the first may take the foreground. First copy: one byte when its window is in front.
    private static async Task<bool> AskAsync(string name, CancellationToken timeout)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(200, timeout);
            var id = new byte[4];
            await pipe.ReadExactlyAsync(id, timeout);
            // Windows lets only the program the user just started pass on the right to come to the front.
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(BinaryPrimitives.ReadInt32LittleEndian(id));
            await pipe.WriteAsync(new byte[1], timeout);
            await pipe.ReadExactlyAsync(new byte[1], timeout);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            try { await Task.Delay(50, timeout); } catch (OperationCanceledException) { }
            return false;
        }
    }

    /// <summary>Answers later copies from now on. <paramref name="show"/> brings the window to the front.</summary>
    public void Listen(Func<Task> show) => Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                var id = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(id, System.Environment.ProcessId);
                await pipe.WriteAsync(id, limit.Token);
                await pipe.ReadExactlyAsync(new byte[1], limit.Token);
                // A window that is slow to come to the front must not keep this loop from answering the next start.
                await show().WaitAsync(limit.Token);
                await pipe.WriteAsync(new byte[1], limit.Token);
                _ = await pipe.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, limit.Token); // until the other copy has read the answer and hung up
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                try { await Task.Delay(50, _stop.Token); } catch (OperationCanceledException) { }
            }
        }
    });

    /// <summary>Tells the user why no window opens, without one of PoeRedux's own.</summary>
    public static void SayNoAnswer() => Say(NoAnswerText);

    /// <summary>Shows a warning without one of PoeRedux's own windows.</summary>
    internal static void Say(Phrase text)
    {
        if (OperatingSystem.IsWindows())
            MessageBox(0, text, "PoeRedux", 0x10030); // a warning, in front
        else
            Console.Error.WriteLine(text);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _lock?.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern int AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint owner, string text, string caption, uint type);
}
