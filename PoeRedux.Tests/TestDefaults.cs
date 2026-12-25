using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Runtime.CompilerServices;

namespace PoeRedux.Tests;

internal static class TestDefaults
{
    /// <summary>
    /// Holds for every test that sets nothing else. A window model that a test leaves behind would save when its timer runs
    /// out, into the settings of a later test. And no test may use the settings, logs or backups of the person who runs it: once
    /// a test overwrote the settings there. The folder is new for each run, because two can run at the same time.
    /// </summary>
    [ModuleInitializer]
    internal static void Set()
    {
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        var folder = Directory.CreateTempSubdirectory("poeredux-tests-defaults-").FullName;
        AppFolder.StayOut(folder);
        OneWindow.LockPath = Path.Combine(folder, "running.lock");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* only a leftover in the temporary folder */ }
        };
    }
}
