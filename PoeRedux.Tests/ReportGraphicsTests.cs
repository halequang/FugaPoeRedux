using PoeRedux.Models;
using PoeRedux.Services;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The graphics lines of a report. RP-7 to RP-10 are in docs/product/window-additions.md.</summary>
public sealed class ReportGraphicsTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-graphics-");
    private readonly string _documentsBefore = GameGraphics.Documents;
    private readonly string _logsBefore = RunLog.LogDirectory;

    public ReportGraphicsTests()
    {
        GameGraphics.Documents = _folder.FullName;
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "Logs");
    }

    public void Dispose()
    {
        GameGraphics.Documents = _documentsBefore;
        RunLog.LogDirectory = _logsBefore;
        _folder.Delete(true);
    }

    private static string Settings(PoeGame game, params string[] lines)
    {
        var path = GameGraphics.SettingsFile(game);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(true)); // the games write a byte order mark
        return path;
    }

    private static string Report(PoeGame game = PoeGame.PoE2, string path = "") => new ProblemReport(game, path, [], 0, 0, "").ToString(["Ann"]);

    [Theory]
    [InlineData("renderer_type=DirectX11", "DirectX 11")]
    [InlineData("renderer_type=DirectX12", "DirectX 12")]
    [InlineData(" Renderer_Type = vulkan ", "Vulkan")]
    [InlineData("renderer_type=", "not known")]
    [InlineData("old_renderer_type=Vulkan", "not known")]
    public void It_names_the_renderer(string line, string expected) // RP-7
    {
        foreach (var game in new[] { PoeGame.PoE1, PoeGame.PoE2 })
        {
            Settings(game, "[DISPLAY]", line, "vsync=true");
            Assert.Contains("Renderer: " + expected + Environment.NewLine, Report(game));
        }
    }

    [Fact]
    public void Each_game_has_its_own_settings() // RP-7
    {
        Settings(PoeGame.PoE1, "renderer_type=Vulkan");
        Assert.Contains("Renderer: Vulkan", Report(PoeGame.PoE1));
        Assert.Contains("Renderer: not known", Report(PoeGame.PoE2));
    }

    [Theory]
    [InlineData("renderer_type=DirectX12")]
    [InlineData("renderer_type=secret-value")]
    public void Nothing_else_of_the_settings_is_in_the_report_or_a_log(string line) // RP-8, RP-10
    {
        var path = Settings(PoeGame.PoE2, "[LOGIN]", "account_name=secret-account", "session=secret-session", line, "last=secret-end");
        var before = File.ReadAllBytes(path);

        Assert.DoesNotContain("secret", Report(), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.False(Directory.Exists(RunLog.LogDirectory) && Directory.EnumerateFiles(RunLog.LogDirectory).Any());
    }

    [Fact]
    public void The_game_may_have_the_file_open() // RP-10
    {
        var path = Settings(PoeGame.PoE2, "renderer_type=Vulkan");
        using var game = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Contains("Renderer: Vulkan", Report());
    }

    [Fact]
    public void Without_the_file_or_when_it_is_locked_the_report_is_made() // RP-10
    {
        Assert.Contains("Renderer: not known", Report());
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a locked file");
        using var locked = new FileStream(Settings(PoeGame.PoE2, "renderer_type=Vulkan"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Contains("Renderer: not known", Report());
    }

    [Fact]
    public void It_names_the_card_and_the_room_without_the_drive() // RP-9
    {
        var report = Report(path: Path.Combine(_folder.FullName, "Path of Exile 2", "Content.ggpk"));
        Assert.Matches(@"(?m)^Graphics card: \S.*$", report);
        Assert.Matches(@"(?m)^Free space on the drive of the game: \d+\.\d GB\r?$", report);
        if (OperatingSystem.IsWindows())
            Assert.DoesNotContain(Path.GetPathRoot(_folder.FullName)!, report, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"\\no-such-pc\share\Path of Exile 2\Content.ggpk")]
    public void Room_that_cannot_be_read_is_not_known(string path) // RP-9
    {
        Assert.SkipUnless(path.Length == 0 || OperatingSystem.IsWindows(), "A path of Windows");
        Assert.Contains("Free space on the drive of the game: not known", Report(path: path));
    }

    [Fact]
    public void Tests_do_not_read_the_settings_of_the_person_who_runs_them() =>
        Assert.NotEqual(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), _documentsBefore);
}
