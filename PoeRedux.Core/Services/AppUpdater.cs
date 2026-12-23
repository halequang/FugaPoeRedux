using System.Diagnostics;
using System.Security.Cryptography;

namespace PoeRedux.Services;

/// <summary>The program file of a release, as GitHub describes it.</summary>
/// <param name="Sha256">The hash GitHub computed when the file was uploaded, in upper case.</param>
public sealed record UpdateFile(string Url, long Size, string Sha256);

/// <summary>
/// Replaces the running program with a newer one. Windows does not let a running exe be overwritten, but it can be renamed:
/// the old one steps aside as PoeRedux.exe.old, the new one takes its name, and deletes the old one when it has started.
/// </summary>
/// <param name="exe">The program file to replace. It keeps its name, so that shortcuts go on working.</param>
/// <param name="start">Replaces starting the program in tests.</param>
public sealed class AppUpdater(string exe, HttpClient http, Action<string>? start = null)
{
    /// <summary>Tells the new program that the old one is about to close, so that it waits for that.</summary>
    public const string UpdatedArgument = "--updated";

    // A server that stops sending must not keep the app waiting for ever.
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);

    private string New => exe + ".new";
    private string Old => exe + ".old";

    /// <summary>The updater for this program, or null where it cannot replace itself: in a debug build and outside Windows.</summary>
    public static AppUpdater? Current { get; } = Find();

    private static AppUpdater? Find()
    {
#if DEBUG
        return null;
#else
        return OperatingSystem.IsWindows() && System.Environment.ProcessPath is { } path
            && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(path).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
            ? new AppUpdater(path, GitHubUpdateChecker.Http) : null;
#endif
    }

    /// <summary>Downloads the new program next to this one and compares it with its hash. This one is not touched.</summary>
    /// <param name="progress">Gets the bytes that have arrived.</param>
    /// <exception cref="InvalidDataException">The file is not the one the release describes. It is deleted.</exception>
    public async Task DownloadAsync(UpdateFile file, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(Silence);
            using var response = await http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using (var target = new FileStream(New, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[128 * 1024];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    timeout.CancelAfter(Silence);
                    done += read;
                    if (done > file.Size)
                        throw new InvalidDataException("The download is larger than the release says.");
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                    progress?.Report(done);
                }
                target.Flush(true);
                if (done != file.Size || Convert.ToHexString(hash.GetHashAndReset()) != file.Sha256)
                    throw new InvalidDataException("The download is not the file of the release.");
            }
        }
        catch (Exception e)
        {
            TryDelete(New);
            if (e is OperationCanceledException && !cancel.IsCancellationRequested)
                throw new TimeoutException("The download stopped.", e);
            throw;
        }
    }

    /// <summary>Puts the downloaded program in the place of this one and starts it. If that fails, this one is back in its place.</summary>
    public void ReplaceAndStart()
    {
        File.Delete(Old);
        File.Move(exe, Old);
        try
        {
            File.Move(New, exe);
            (start ?? Start)(exe);
        }
        catch
        {
            TryDelete(exe);
            File.Move(Old, exe, overwrite: true);
            TryDelete(New);
            throw;
        }
    }

    /// <summary>
    /// Deletes what an update left behind. The program that was replaced may still be closing, so this tries for a few seconds.
    /// </summary>
    /// <returns>Whether this is the first start after an update.</returns>
    public async Task<bool> CleanUpAsync()
    {
        TryDelete(New);
        if (!File.Exists(Old))
            return false;
        for (var i = 0; i < 20 && !TryDelete(Old); i++)
            await Task.Delay(500);
        return true;
    }

    private static void Start(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path, UpdatedArgument) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) });
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
