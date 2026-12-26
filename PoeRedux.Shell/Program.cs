using Avalonia;

namespace PoeRedux;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Before the next lines hide it. Any other language of Windows gets English (LG-2).
        if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi")
            Services.Phrase.SystemLanguage = Services.Language.Vietnamese;
        // Patches write numbers with this culture, whatever the Windows language. A Phrase has its own for what the window shows (LG-5).
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");

        IReadOnlyList<string> known = args;
#if DEBUG
        // Debug builds only: render the window to a PNG and exit, with settings and backups in a temporary folder.
        if (args.Length > 0 && args[0] == "--render")
        {
            Debugging.RenderMode.Start(args);
            return 0;
        }
        if (args.Length > 1 && args[0] == "--data")
        {
            Debugging.DataFolder.Use(args[1]);
            known = args[(args is [_, _, "--crash" or "--hang" or "--stay", ..] ? 3 : 2)..];
        }
#endif
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Services.RunLog.Crash(e.ExceptionObject);
        if (!StartArguments.TryRead(known, out var apply))
        {
            UseSavedLanguage();
            OneWindow.Say(StartArguments.Usage);
            return 1;
        }
        // Before anything reads the settings or the game: two copies would work against each other.
        var updated = args.Contains(Services.AppUpdater.UpdatedArgument);
        switch (OneWindow.Open(TimeSpan.FromSeconds(updated ? 15 : 3), out var window, updated))
        {
            case OneWindow.Start.Shown:
                return apply is null ? 0 : 1; // the open window may hold choices that are not saved yet (QA-5)
            case OneWindow.Start.NoAnswer:
                UseSavedLanguage();
                OneWindow.SayNoAnswer();
                return apply is null ? 0 : 1;
        }
        App.QuickGame = apply;
        using (Window = window)
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            LeftBehind.Reached("the window's thread went on");
        }
        if (App.WasRemoved)
            Services.Removal.Finish(OneWindow.LockPath);
        LeftBehind.Reached("the end of the program");
        return App.QuickExitCode ?? 0;
    }

    private static void UseSavedLanguage() =>
        Services.Phrase.Language = Services.AppSettings.SavedLanguage() ?? Services.Phrase.SystemLanguage;

    /// <summary>What answers a second start. Null in the previewer and in render mode.</summary>
    internal static OneWindow? Window { get; private set; }

    // Also used by the XAML previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
