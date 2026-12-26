using PoeRedux.Models;
using PoeRedux.Services;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Clicks in the window of the release exe as a player does. The UC rules are in docs/product/parts.</summary>
public sealed class ReleaseWindowTests : ReleaseExe
{
    private const string Monster = "metadata/monsters/monster.ot";
    private const string Text = "Stats\r\n{\r\n\titem_drop_slots = 1\r\n}\r\n";

    private Process? _clicker;

    public override void Dispose()
    {
        EndClicker();
        base.Dispose();
    }

    private void EndClicker()
    {
        if (_clicker is null)
            return;
        _clicker.Kill();
        _clicker.WaitForExit();
        _clicker.Dispose();
        _clicker = null;
    }

    private static TestGame Game() =>
        new(new Dictionary<string, byte[]> { [Monster] = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Text)] });

    private static void Save(TestGame game, Action<GameSettings> choose)
    {
        AppSettings.FilePath = Path.Combine(Path.GetDirectoryName(BackupStore.BackupDirectory)!, "settings.json");
        var settings = new AppSettings { Game = PoeGame.PoE1, Mode = UiMode.Advanced, Language = Language.English };
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        choose(settings.For(PoeGame.PoE1));
        settings.Save();
        File.Copy(AppSettings.FilePath, Settings);
    }

    private Process Open()
    {
        var process = Start();
        WaitForWindow(process);
        EndClicker();
        // Windows PowerShell and not pwsh: UI Automation comes with it.
        _clicker = Process.Start(new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(AppContext.BaseDirectory, "Clicker.ps1"), "-Of", $"{process.Id}"])
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
        })!;
        return process;
    }

    /// <summary>Does one step of Clicker.ps1. It waits until there is such a control and it can be used.</summary>
    private void Do(string step, string name)
    {
        _clicker!.StandardInput.WriteLine($"{step} {name}");
        _clicker.StandardInput.Flush();
        var answer = _clicker.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask();
        Assert.True(answer.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken), $"No answer to: {step} {name}. " + Said());
        Assert.True(answer.Result == "ok", answer.Result + "\n" + Said());
    }

    private static void WaitFor(Func<bool> done, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"Not after 30 seconds: {what}. " + Said());
            Thread.Sleep(100);
        }
    }

    private static JsonNode? Saved(string name) => JsonNode.Parse(ReadOpen(Settings))!["games"]!["PoE1"]![name];

    // The log ends only after the game is closed again.
    private static void WaitForRun(string action) =>
        WaitFor(() => LogFiles().Any(f => Path.GetFileName(f).Contains($" {action} ", StringComparison.Ordinal) && ReadOpen(f).TrimEnd().EndsWith("ended: Done", StringComparison.Ordinal)), $"the {action} is done");

    [Fact]
    public void Apply_and_Restore_with_the_mouse() // UC-1
    {
        Prepare();
        using var game = Game();
        Save(game, _ => { });
        var original = game.Read(Monster)!;
        var process = Open();

        Do("on", "Use Monster Life Bars");
        Do("click", "Apply 1 patch");
        WaitForRun("apply");
        Assert.Contains("\tbase_maximum_life = 1\r\n", Encoding.Unicode.GetString(game.Read(Monster)!));

        Do("click", "Restore original");
        WaitForRun("restore");
        Assert.Equal(original, game.Read(Monster)!);

        Close(process);
        NoCrash();
    }

    [Fact]
    public void A_choice_survives_the_end_of_the_process() // UC-2
    {
        Prepare();
        using var game = Game();
        Save(game, _ => { });
        var process = Open();

        Do("on", "Use Monster Life Bars");
        Thread.Sleep(3000);
        process.Kill();
        process.WaitForExit();

        Assert.Equal("[\"monster-hp\"]", Saved("selected")?.ToJsonString()); // null when the choice was not saved in time
        process = Open();
        Do("wait", "Apply 1 patch");
        Close(process);
        NoCrash();
    }

    [Fact]
    public void Reset_can_be_undone() // UC-3
    {
        Prepare();
        using var game = Game();
        Save(game, s => s.PatchSettings["camera"] = new JsonObject { ["zoom"] = 2.0 });
        var process = Open();
        double? Zoom() => (double?)Saved("patches")?["camera"]?["zoom"];

        Do("click", "Camera");
        Do("click", "Reset");
        WaitFor(() => Zoom() is null, "the default zoom is saved");
        Do("click", "Undo reset");
        WaitFor(() => Zoom() == 2.0, "the zoom from before is saved");
        Do("wait", "Reset");

        Close(process);
        NoCrash();
    }

    [Fact]
    public void The_language_changes_at_once() // UC-4
    {
        Prepare();
        using var game = Game();
        Save(game, s => s.Selected = ["monster-hp"]);
        var process = Open();

        Do("wait", "Apply 1 patch");
        Do("click", "Tiếng Việt");
        Do("wait", "Áp dụng 1 mục");
        Do("click", "English");
        Do("wait", "Apply 1 patch");

        Close(process);
        NoCrash();
    }
}
