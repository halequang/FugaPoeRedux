using CommunityToolkit.Mvvm.Input;
using PoeRedux.Services;
using System.Runtime.InteropServices;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

// Applying the saved choices from a shortcut, and making that shortcut. The QA rules are in docs/product/requirements.md.
public partial class MainWindowViewModel
{
    /// <summary>Applies the saved choices as the button Apply does, with every check before it (QA-2), and says whether the run came to its end.</summary>
    /// <param name="stopped">Whether the player gave up while the game file was looked at.</param>
    internal async Task<bool> ApplySavedAsync(Func<bool> stopped)
    {
        await InstallCheck;
        return !stopped() && CanApply() && await ApplyPatchesAsync([.. Items.Where(i => i.IsSelected).Select(i => i.Patch)]);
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
        SaveSettings(); // it applies what is saved
        var name = QuickName(Game);
        try
        {
            Shortcut.Create(name, System.Environment.ProcessPath!, StartArguments.ApplyTo(Game));
            Notice = new Notice(NoticeKind.Success, T($"The shortcut \"{name}\" is on your desktop. After a game update, close the game and open it"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException)
        {
            Notice = new Notice(NoticeKind.Error, T($"The shortcut could not be made: {Of(e)}"));
        }
    }
}
