using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A security program that blocks a file. The SB rules are in docs/product/requirements.md.</summary>
public class SecurityBlockTests
{
    private const string A = "metadata/a.ot";
    // As .NET 10 says it on Windows 11 for a file without the right to read it.
    private const string LoaderDenied = "Unable to load DLL 'oo2core' or one of its dependencies: Access is denied. (0x80070005 (E_ACCESSDENIED))";

    private static TestGame Game() => new(new Dictionary<string, byte[]> { [A] = Text("a") });

    private static IOException Virus(int code, string path = "x") => new($"The file contains a virus. : '{path}'", unchecked((int)0x80070000) | code);

    // Denies this user the right to write or read the file, while its folder stays as it is.
    private static void Deny(string file, bool reading, Action whileDenied)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The permissions are those of Windows.");
        var allow = Deny(file, reading);
        try { whileDenied(); }
        finally { allow(); }
    }

    // The same until the returned action is called. Other systems have no such rule for one user: there the file can only be written.
    private static Action Deny(string file, bool reading)
    {
        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(file);
            File.SetUnixFileMode(file, UnixFileMode.UserWrite);
            return () =>
            {
                if (!OperatingSystem.IsWindows()) // again, for the analyzer
                    File.SetUnixFileMode(file, mode);
            };
        }
        var info = new FileInfo(file);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, reading ? FileSystemRights.ReadAndExecute : FileSystemRights.WriteData, AccessControlType.Deny);
        var access = info.GetAccessControl();
        access.AddAccessRule(rule);
        info.SetAccessControl(access);
        return () =>
        {
            if (!OperatingSystem.IsWindows())
                return; // for the analyzer
            access.RemoveAccessRule(rule);
            info.SetAccessControl(access);
        };
    }

    [Theory]
    [InlineData(225)]
    [InlineData(226)]
    public void A_file_blocked_as_harmful_names_a_security_program(int code) // SB-1
    {
        Assert.StartsWith("A security program blocked PoeRedux. Look at its list of blocked files.", ErrorAdvice.For(Virus(code), "_.index.bin"));
        // Also for the backup: which file it was does not matter.
        Assert.Equal(ErrorAdvice.Blocked, ErrorAdvice.For(Virus(code, BackupStore.BackupDirectory + "\\poe1.zip"), "_.index.bin"));
    }

    [Fact]
    public void Denied_access_without_a_reason_may_be_a_security_program() // SB-2
    {
        using var game = Game();
        var before = game.Snapshot();
        Deny(game.IndexPath, reading: false, () =>
        {
            var error = Record.Exception(() => { game.Apply(Append("1", A)); });
            Assert.Equal(ErrorAdvice.MayBeBlocked(Path.GetFileName(game.IndexPath)), ErrorAdvice.For(error!, game.IndexPath));
        });
        Assert.Equal(before, game.Snapshot());
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(game.IndexPath)!, "*.tmp"));
    }

    [Fact]
    public void A_file_the_game_holds_is_about_the_game() // SB-2
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that is open.");
        using var game = Game();
        using var held = new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.Equal(ErrorAdvice.InUse, ErrorAdvice.For(Record.Exception(() => { game.Apply(Append("1", A)); })!, game.IndexPath));
        // Windows also says "denied", for one, when a file that is open is to be deleted.
        Assert.Equal(ErrorAdvice.InUse, ErrorAdvice.For(new UnauthorizedAccessException($"Access to the path '{game.IndexPath}' is denied."), game.IndexPath));
    }

    [Fact]
    public void A_folder_or_a_path_that_is_not_known_is_no_reason_to_suspect_one() // SB-2
    {
        using var game = Game();
        foreach (var text in new[] { $"Access to the path '{Path.GetDirectoryName(game.IndexPath)}' is denied.", "Access is denied.", "'" })
            Assert.Equal(ErrorAdvice.NoRight, ErrorAdvice.For(new UnauthorizedAccessException(text), game.IndexPath));
    }

    [Theory]
    [InlineData(LoaderDenied, "Windows denied access to oo2core.dll. A security program may be the cause")]
    [InlineData("Unable to load DLL 'oo2core': The file contains a virus. (0x800700E1)", "A security program blocked PoeRedux.")]
    [InlineData("Unable to load DLL 'oo2core': The file contains a virus. (0x800700E2)", "A security program blocked PoeRedux.")]
    public void The_start_check_does_not_ask_for_another_download(string error, string text) // SB-1, SB-3
    {
        foreach (var hasRuntime in new[] { true, false })
        {
            var problem = OodleCheck.Run(() => throw new DllNotFoundException(error), () => hasRuntime)!;
            Assert.StartsWith(text, problem.Text);
            Assert.DoesNotContain("Download", problem.Text);
            Assert.Equal((false, true), (problem.NeedsRuntime, problem.Denied));
        }
    }

    [Fact]
    public void The_loader_still_gives_the_number_the_check_looks_for() // SB-3
    {
        var folder = Directory.CreateTempSubdirectory("poeredux-dll-");
        try
        {
            var dll = Path.Combine(folder.FullName, "oo2core.dll");
            File.Copy(typeof(SecurityBlockTests).Assembly.Location, dll);
            Deny(dll, reading: true, () =>
                Assert.True(OodleCheck.Run(() => System.Runtime.InteropServices.NativeLibrary.Load(dll), () => true)!.Denied));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void No_text_says_to_turn_protection_off() => // SB-4
        Assert.All([ErrorAdvice.Blocked, ErrorAdvice.MayBeBlocked("x")], t =>
        {
            Assert.Contains("compare the checksum as the README says", t);
            Assert.DoesNotContain("turn off", t, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("disable", t, StringComparison.OrdinalIgnoreCase);
        });

    [Fact]
    public async Task The_window_offers_to_try_again_and_logs_the_number() // SB-3, SB-6
    {
        using var game = Game();
        var problem = OodleCheck.Run(() => throw new DllNotFoundException(LoaderDenied), () => true);
        var window = Open(game, () => problem);
        Assert.Equal((true, false, "error"), (window.CanRetryOodle, window.NeedsRuntime, window.StatusKind));
        var log = File.ReadAllText(Assert.Single(Directory.GetFiles(RunLog.LogDirectory)));
        Assert.Contains("0x80070005", log);
        Assert.Contains(AppContext.BaseDirectory, log);

        window.RetryOodleCommand.Execute(null);
        Assert.StartsWith("Still blocked. Windows denied", window.StatusText);

        problem = null;
        window.RetryOodleCommand.Execute(null);
        await window.InstallCheck;
        Assert.False(window.CanRetryOodle);
        Assert.True(window.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_log_of_a_run_has_the_path_and_the_number() // SB-6
    {
        using var game = Game();
        var window = Open(game, () => null);
        await window.InstallCheck;
        var allow = Deny(game.IndexPath, reading: false);
        try { await window.ApplyCommand.ExecuteAsync(null); }
        finally { allow(); }

        var log = File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory, "* apply *").Single());
        Assert.Contains("error: 0x80070005", log);
        Assert.Contains($"'{game.IndexPath}'", log);
    }

    [Theory]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void A_block_during_a_run_leaves_the_originals(object stage) // SB-7
    {
        using var game = Game();
        game.Apply(Append("1", A));

        Assert.Throws<IOException>(() => game.Apply(new RunAt((PatchStage)stage, () => throw Virus(225)), Append("2", A)));
        Assert.Equal("a1", game.ReadText(A));

        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }

    private static MainWindowViewModel Open(TestGame game, Func<OodleProblem?> check)
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
        return new MainWindowViewModel(checkForUpdate: false, checkOodle: check);
    }
}
