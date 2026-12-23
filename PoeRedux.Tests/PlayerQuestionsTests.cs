using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The answers in the README and the link to them. The PQ rules are in docs/product/requirements.md.</summary>
public class PlayerQuestionsTests
{
    private sealed class Opened : IWindowServices
    {
        public List<string> Pages { get; } = [];
        public void Open(string pathOrUrl) => Pages.Add(pathOrUrl);
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(false);
    }

    [Fact]
    public void The_menu_opens_the_answers() // PQ-1
    {
        AppSettings.FilePath = Path.Combine(Path.GetTempPath(), "PoeRedux.Tests", Guid.NewGuid().ToString("N"), "settings.json");
        var opened = new Opened();
        var window = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null) { Window = opened };
        window.OpenQuestionsCommand.Execute(null);
        Assert.Equal(["https://github.com/runninghorseq/FugaPoeRedux#questions"], opened.Pages);
    }

    [Fact]
    public void Every_answer_is_short() // PQ-2, PQ-3
    {
        var readme = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "README.md")).ReplaceLineEndings("\n");
        var section = Regex.Match(readme, @"^## Questions\n(.*?)^## ", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        var answers = Regex.Matches(section, @"^\*\*(.+?)\*\* (.+)$", RegexOptions.Multiline);
        Assert.InRange(answers.Count, 5, 20);
        foreach (Match answer in answers)
        {
            // A short "No." answers a yes-or-no question and is no sentence of its own.
            var text = Regex.Replace(answer.Groups[2].Value, @"^(Yes|No)\. ", "");
            Assert.True(Regex.Count(text, @"[.!?](\s|$)") <= 3, answer.Groups[1].Value);
        }
    }

    private static string Here([CallerFilePath] string path = "") => path;
}
