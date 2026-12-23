using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Runtime.CompilerServices;

namespace PoeRedux.Tests;

internal static class TestDefaults
{
    /// <summary>
    /// Holds for every test that sets nothing else. A window model that a test leaves behind would save when its timer runs
    /// out, into the settings of a later test. And no test may read or write the settings of the person who runs it.
    /// </summary>
    [ModuleInitializer]
    internal static void Set()
    {
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
        AppSettings.FilePath = Path.Combine(Path.GetTempPath(), "poeredux-tests-defaults", "settings.json");
        RunLog.LogDirectory = Path.Combine(Path.GetTempPath(), "poeredux-tests-defaults", "Logs");
    }
}
