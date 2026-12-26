using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using System.Runtime.InteropServices;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Applying the saved choices from a shortcut, and making that shortcut. The QA rules are in docs/product/parts.
public partial class MainWindowViewModel
{
    /// <summary>Applies the saved choices as the button Apply does, with every check before it (QA-2), and says whether the run came to its end, or null when it did not start.</summary>
    /// <param name="stopped">Whether the player gave up while the game file was looked at.</param>
    internal async Task<bool?> ApplySavedAsync(Func<bool> stopped)
    {
        await InstallCheck;
        if (stopped())
            return null;
        if (CanApply())
            return await ApplyPatchesAsync([.. Items.Where(i => i.IsSelected).Select(i => i.Patch)]);
        LogNotStarted();
        return null;
    }

    // A run that starts writes its own log. The reason in the window can be Vietnamese and logs are English, so this notes what it comes from.
    private void LogNotStarted()
    {
        using var log = RunLog.Start("apply", Game.ToString());
        var path = GamePath.Trim();
        log.Line($"from a shortcut, file: {path}");
        log.Line($"not started: {SelectedCount} patches chosen, file exists: {File.Exists(path)}, file is from: {FileGame?.ToString() ?? "unknown"}, "
            + $"state: {State}, settings unreadable: {ShowsSettingsLoss}, needs repair: {OffersRepair}");
        if (OodleProblem is { } problem)
            log.Line($"error: {problem.Error}");
        log.End(RunEnd.Failed);
    }

    /// <summary>
    /// The next start shows <paramref name="game"/>. It reads the file again: PoeRedux may have been open beside the small
    /// window since, with newer choices.
    /// </summary>
    internal static void OpenNextWith(Models.PoeGame game)
    {
        var settings = AppSettings.Load();
        if (settings.WasUnreadable || settings.Game == game)
            return;
        settings.Game = game;
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it opens with the game it showed last */ }
    }

    /// <summary>Why <see cref="ApplySavedAsync"/> did not start, or null when it could.</summary>
    internal string? NotAppliedReason => ShowsSettingsLoss ? SettingsLostText : ApplyTip;

    /// <summary>Shortcuts are a thing of Windows.</summary>
    public static bool OffersShortcut => OperatingSystem.IsWindows();

    public string ShortcutText => T($"Create a shortcut for {WrongGameException.ShortName(Game)}");

    /// <summary>The tooltip of Create a shortcut: what it does, or while it is off, why (MN-2).</summary>
    public string ShortcutTip => IsBusy ? BusyText : T("Puts a shortcut on your desktop that applies your saved choices with one click");

    /// <summary>The name of the shortcut and the title of its window.</summary>
    internal static Phrase QuickName(Models.PoeGame game) => game == Models.PoeGame.PoE1 ? T("Apply PoE 1 patches") : T("Apply PoE 2 patches");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void CreateShortcut()
    {
        // It applies what is saved.
        if (!SaveSettings())
        {
            Notice = new Notice(NoticeKind.Error, T("The shortcut was not made, because your choices could not be saved. Try again, or start PoeRedux again"));
            return;
        }
        // Windows gives no name for a desktop that is on a drive out of reach.
        if (!Directory.Exists(Shortcut.Folder))
        {
            Notice = new Notice(NoticeKind.Error, T("The shortcut could not be made: your desktop folder was not found"));
            return;
        }
        var name = QuickName(Game);
        try
        {
            Shortcut.Create(name, System.Environment.ProcessPath!, StartArguments.ApplyTo(Game));
            Notice = new Notice(NoticeKind.Success, T($"The shortcut \"{name}\" is on your desktop. After a game update, close the game and open it"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or COMException)
        {
            Notice = new Notice(NoticeKind.Error, T($"The shortcut could not be made: {Of(e)}"));
        }
    }
}
