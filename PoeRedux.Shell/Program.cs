using Avalonia;

namespace PoeRedux;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Before the next lines hide it. Any other language of Windows gets English (LG-2).
        if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi")
            Services.Phrase.SystemLanguage = Services.Language.Vietnamese;
        // Patches write numbers with this culture, whatever the Windows language. A Phrase has its own for what the window shows (LG-5).
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");

#if DEBUG
        // Debug builds only: render the window to a PNG and exit, with settings and backups in a temporary folder.
        if (args.Length > 0 && args[0] == "--render")
        {
            Debugging.RenderMode.Start(args);
            return;
        }
        if (args.Length > 1 && args[0] == "--data")
            Debugging.DataFolder.Use(args[1]);
#endif
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Services.RunLog.Crash(e.ExceptionObject);
        // Before anything reads the settings or the game: two copies would work against each other.
        var updated = args.Contains(Services.AppUpdater.UpdatedArgument);
        switch (OneWindow.Open(TimeSpan.FromSeconds(updated ? 15 : 3), out var window, updated))
        {
            case OneWindow.Start.Shown:
                return;
            case OneWindow.Start.NoAnswer:
                Services.Phrase.Language = Services.AppSettings.SavedLanguage() ?? Services.Phrase.SystemLanguage;
                OneWindow.SayNoAnswer();
                return;
        }
        using (Window = window)
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        if (App.WasRemoved)
            Services.Removal.Finish(OneWindow.LockPath);
    }

    /// <summary>What answers a second start. Null in the previewer and in render mode.</summary>
    internal static OneWindow? Window { get; private set; }

    // Also used by the XAML previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
