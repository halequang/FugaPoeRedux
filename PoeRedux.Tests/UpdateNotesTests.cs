using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using static PoeRedux.Services.GitHubUpdateChecker;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>What a new version brings. The UN rules are in docs/product/parts.</summary>
public sealed class UpdateNotesTests : IDisposable
{
    private const string A = "metadata/a.ot", Body = "## PoE Redux v1.2.6\n\n### Changelog\n- **Delirium**: Works again.\n\n### Installation\n1. Download it\n";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-notes-");

    public UpdateNotesTests()
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "Logs");
    }

    public void Dispose() => _folder.Delete(true);

    private static string N(string text) => text.ReplaceLineEndings();

    private static UpdateInfo Answer(string? body, string tag = "v1.2.6") => Read($$"""
        {"tag_name":"{{tag}}","html_url":"https://github.com/page","body":{{(body is null ? "null" : JsonValue.Create(body).ToJsonString())}},
         "assets":[{"name":"PoeRedux-{{tag}}-win-x64.exe","size":23000000,"digest":"sha256:{{new string('a', 64)}}",
         "browser_download_url":"https://github.com/o/r/releases/download/{{tag}}/PoeRedux-{{tag}}-win-x64.exe"}]}
        """, "v1.2.5", "o", "r")!;

    private sealed class Asked(UpdateAnswer answer) : IWindowServices
    {
        public List<UpdateQuestion> Questions { get; } = [];
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => throw new InvalidOperationException("the update has its own question");
        public void Open(string pathOrUrl) => throw new InvalidOperationException("no browser is needed");
        public Task<UpdateAnswer> AskUpdateAsync(UpdateQuestion question)
        {
            Questions.Add(question);
            return Task.FromResult(answer);
        }
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => throw new InvalidOperationException("no request");
    }

    private async Task<(MainWindowViewModel Window, Asked Asked)> Open(UpdateInfo update, UpdateAnswer answer = UpdateAnswer.NotNow)
    {
        var asked = new Asked(answer);
        var updater = new AppUpdater(Path.Combine(_folder.FullName, "PoeRedux.exe"), new HttpClient(new NoNetwork()), _ => { });
        var window = new MainWindowViewModel(checkForUpdate: true, checkOodle: () => null, updater: updater, update: () => Task.FromResult<UpdateInfo?>(update)) { Window = asked };
        await window.UpdateCheck;
        return (window, asked);
    }

    [Fact]
    public async Task The_question_has_the_text_of_the_release() // UN-1, UN-2, UN-4
    {
        var (window, asked) = await Open(Answer(Body));
        await window.UpdateCommand.ExecuteAsync(null);

        var question = Assert.Single(asked.Questions);
        Assert.Equal(("Update to 1.2.6?", "• Delirium: Works again."), (question.Title, question.Notes));
        Assert.Equal("PoeRedux downloads 23 MB from GitHub, closes and starts again. Your choices and backups stay, and the game is not touched. You do not have to restore first.", question.Message);
        Assert.Equal("Update 1.2.6", window.UpdateText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n ")]
    [InlineData("![only a picture](https://example.com/x.png)")]
    public async Task Without_a_text_it_asks_as_before(string? body) // UN-5
    {
        var (window, asked) = await Open(Answer(body));
        await window.UpdateCommand.ExecuteAsync(null);
        Assert.Null(Assert.Single(asked.Questions).Notes);
    }

    [Theory]
    [InlineData("### Changelog\r\n- one\r\n  - two\r\n\r\n### Installation\r\n1. x", "• one\n  • two")]
    [InlineData("Just words", "Just words")] // a text that was written by hand
    [InlineData("### Changelog\n\n### Installation\nRun it", "Changelog\n\nInstallation\nRun it")]
    [InlineData("See [the page](https://example.com/a) and `Content.ggpk`", "See the page and Content.ggpk")]
    [InlineData("a<img src=\"https://example.com/x.png\">b <b>c</b><!-- d\ne --> ![f](https://example.com/g.png)", "ab c")]
    [InlineData("# Title\n\n\n\n* 2 < 3 and 5 * 4 * 3", "Title\n\n• 2 < 3 and 5 * 4 * 3")]
    public void It_is_plain_text(string markdown, string text) => Assert.Equal(N(text), ReleaseNotes.Of(markdown)); // UN-3

    [Fact]
    public void A_text_of_any_size_is_cut() // UN-3
    {
        var text = ReleaseNotes.Of(string.Concat(Enumerable.Repeat("[<**`", 100_000)))!;
        Assert.InRange(text.Length, 1, 20_001);
    }

    [Fact]
    public void The_changelog_of_this_repository_reads_well()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "CHANGELOG.md")))
            folder = folder.Parent!;
        var next = "next\n" + string.Concat(Directory.GetFiles(Path.Combine(folder.FullName, "docs/changes"), "*.md")
            .Where(f => Path.GetFileName(f) != "README.md").Order(StringComparer.Ordinal).Select(File.ReadAllText));
        foreach (var version in File.ReadAllText(Path.Combine(folder.FullName, "CHANGELOG.md")).ReplaceLineEndings("\n").Split("\n## ").Skip(1).Append(next))
        {
            var changes = version[(version.IndexOf('\n') + 1)..];
            var text = ReleaseNotes.Of($"### Changelog\n{changes}\n### Installation\nx")!;
            Assert.DoesNotContain("**", text);
            Assert.DoesNotContain("](", text);
            Assert.False(text.EndsWith('…'), "The changelog is longer than the window shows.");
        }
    }

    [Fact]
    public async Task A_hidden_version_comes_back_with_the_next() // UN-6
    {
        var (window, _) = await Open(Answer(Body), UpdateAnswer.Hide);
        await window.UpdateCommand.ExecuteAsync(null);
        Assert.Null(window.UpdateText);
        Assert.StartsWith("The button for 1.2.6 is hidden.", window.StatusText);
        window.SaveSettings();
        Assert.Equal("1.2.6", AppSettings.Load().HiddenUpdate);

        (window, var asked) = await Open(Answer(Body));
        Assert.Null(window.UpdateText);
        Assert.Empty(asked.Questions);

        (window, _) = await Open(Answer(Body, "v1.2.7"));
        Assert.Equal("Update 1.2.7", window.UpdateText);
    }

    [Fact]
    public async Task Looking_for_a_new_version_shows_the_button_again() // UN-6
    {
        var (window, _) = await Open(Answer(Body), UpdateAnswer.Hide);
        await window.UpdateCommand.ExecuteAsync(null);
        await window.CheckVersionCommand.ExecuteAsync(null);
        Assert.Equal(("Version 1.2.6 is out", "Update 1.2.6"), (window.StatusText, window.UpdateText));
        window.SaveSettings();
        Assert.Null(AppSettings.Load().HiddenUpdate);
    }

    [Fact]
    public void A_wrong_hidden_version_is_ignored()
    {
        File.WriteAllText(AppSettings.FilePath, """{"version":1,"hiddenUpdate":"all"}""");
        var settings = AppSettings.Load();
        Assert.Null(settings.HiddenUpdate);
        Assert.Contains(settings.Ignored, i => i.StartsWith("hiddenUpdate", StringComparison.Ordinal));
    }

    /// <summary>
    /// The proof for "You do not have to restore first": a game that the version before patched is applied again and restored
    /// here. When the format of the backup changes, write the one of the last release here.
    /// </summary>
    [Fact]
    public void A_game_patched_by_the_version_before_needs_no_restore() // UN-4
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a") });
        game.Apply(Append("1", A));
        // Version 1.2.4 left no mark in the game, and wrote only these two into its list.
        game.RemoveMark();
        var file = Path.Combine(BackupStore.BackupDirectory, "poe1.backup.json");
        var list = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        foreach (var name in list.Select(p => p.Key).Except(["version", "files"]).ToList())
            list.Remove(name);
        Assert.Equal(["version", "files"], list.Select(p => p.Key).Order(StringComparer.Ordinal).Reverse());
        File.WriteAllText(file, list.ToJsonString());
        File.Delete(file + ".previous");

        game.Apply(Append("2", A));
        Assert.Equal("a2", game.ReadText(A));
        game.Restore();
        Assert.Equal("a", game.ReadText(A));
    }
}
