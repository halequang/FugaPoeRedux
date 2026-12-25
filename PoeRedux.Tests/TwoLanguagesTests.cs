using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;
using static PoeRedux.Tests.TestGame;

namespace PoeRedux.Tests;

/// <summary>The window in English and Vietnamese. The LG rules are in docs/product/requirements.md.</summary>
public sealed partial class TwoLanguagesTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");
    private readonly (string Settings, string Logs) _before = (AppSettings.FilePath, RunLog.LogDirectory);

    public TwoLanguagesTests()
    {
        AppSettings.FilePath = Path.Combine(_folder.FullName, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder.FullName, "Logs");
    }

    public void Dispose()
    {
        (Phrase.Language, Phrase.SystemLanguage) = (Language.English, Language.English);
        (AppSettings.FilePath, RunLog.LogDirectory) = _before;
        _folder.Delete(true);
    }

    private static TestGame Game() => new(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });

    private static async Task<MainWindowViewModel> Open(TestGame game, params IPatch[] patches)
    {
        var settings = AppSettings.Load();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = [.. patches.Select(p => p.Id)];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false, catalog: _ => [.. patches]);
        await window.InstallCheck;
        return window;
    }

    [Fact]
    public async Task A_click_changes_every_text_with_the_last_result() // LG-1
    {
        using var game = Game();
        var window = await Open(game, TextPatch.Append("1", A, B), new LoadingScreen());
        await window.ApplyCommand.ExecuteAsync(null);
        var item = window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "loading-screen");
        Assert.Equal("Applied 1 of 2 patches, 2 files changed. Nothing found for Loading Screen: wrong game or outdated PoE Redux", window.StatusText);
        Assert.Equal(("Loading Screen", "Apply 2 patches"), (item.Name, window.ApplyText));

        window.IsVietnamese = true;

        Assert.Equal("Đã áp dụng 1 trong 2 mục, thay đổi 2 tệp. Không tìm thấy gì cho Màn hình tải: sai game hoặc PoE Redux đã cũ", window.StatusText);
        Assert.Equal(("Màn hình tải", "Áp dụng 2 mục"), (item.Name, window.ApplyText));

        window.IsEnglish = true;
        Assert.StartsWith("Applied 1 of 2 patches", window.StatusText);
    }

    [Fact]
    public async Task The_window_and_each_panel_say_that_their_texts_changed() // LG-1
    {
        using var game = Game();
        var window = await Open(game, [.. PatchCatalog.Create(PoeGame.PoE1)]);
        var told = new HashSet<object?>();
        window.PropertyChanged += (sender, e) => { if (e.PropertyName == "") told.Add(sender); };
        var parts = window.Groups.Cast<System.ComponentModel.INotifyPropertyChanged>()
            .Concat(window.Groups.SelectMany(g => g.Items)).Concat(window.Groups.SelectMany(g => g.Items).Select(i => i.Settings)).ToList();
        parts.ForEach(p => p.PropertyChanged += (sender, e) => { if (e.PropertyName == "") told.Add(sender); });

        window.IsVietnamese = true;

        Assert.Contains(window, told);
        Assert.All(parts, p => Assert.Contains(p, told));
    }

    [Theory]
    [InlineData(Language.English)]
    [InlineData(Language.Vietnamese)]
    public void The_language_of_Windows_counts_until_the_player_chooses(Language system) // LG-2
    {
        Phrase.SystemLanguage = system;
        var other = system == Language.English ? Language.Vietnamese : Language.English;

        var window = new MainWindowViewModel(checkForUpdate: false);
        Assert.Equal(system, Phrase.Language);
        window.SaveSettings();
        Assert.Null(AppSettings.Load().Language);

        if (other == Language.Vietnamese) window.IsVietnamese = true;
        else window.IsEnglish = true;
        Assert.True(window.SavePending);
        window.SavePendingNow();

        Assert.Equal((other, other), (AppSettings.Load().Language, AppSettings.SavedLanguage()));
        Phrase.Language = system;
        _ = new MainWindowViewModel(checkForUpdate: false);
        Assert.Equal(other, Phrase.Language);
    }

    [Theory]
    [InlineData("\"fr\"")]
    [InlineData("7")]
    [InlineData("null")]
    public void An_unknown_language_in_the_settings_costs_nothing(string value) // LG-2
    {
        File.WriteAllText(AppSettings.FilePath, $$"""{ "version": 1, "game": "PoE2", "language": {{value}} }""");

        var settings = AppSettings.Load();

        Assert.Equal((null, PoeGame.PoE2, false), (settings.Language, settings.Game, settings.WasUnreadable));
    }

    [Fact]
    public async Task A_change_during_a_run_does_not_stop_or_repeat_it() // LG-3
    {
        using var game = Game();
        MainWindowViewModel? window = null;
        var runs = 0;
        var patch = new TextPatch("slow", text =>
        {
            Interlocked.Increment(ref runs);
            window!.IsVietnamese = true;
            return text + "1";
        }, A);
        window = await Open(game, patch);

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal((1, "a1"), (runs, game.ReadText(A)));
        Assert.Equal("Đã áp dụng 1 mục, thay đổi 1 tệp", window.StatusText);
    }

    [Fact]
    public void An_unknown_error_has_a_translated_start_and_the_text_of_the_program() // LG-4
    {
        var notice = MainWindowViewModel.ErrorNotice(new InvalidOperationException("Index 7 is odd."), "_.index.bin");

        Assert.Equal("Error: Index 7 is odd. The log has the details.", notice.Text.In(Language.English));
        Assert.Equal("Lỗi: Index 7 is odd. Xem chi tiết trong nhật ký.", notice.Text.In(Language.Vietnamese));
    }

    [Fact]
    public async Task Game_files_settings_and_log_are_the_same_in_both_languages() // LG-5
    {
        var results = new List<(byte[] Camera, string Settings, string[] Log)>();
        foreach (var language in Enum.GetValues<Language>())
        {
            File.Delete(AppSettings.FilePath);
            Phrase.SystemLanguage = language;
            const string character = "metadata/characters/character.ot";
            using var game = new TestGame(new Dictionary<string, byte[]>
            {
                [character] = [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("version 2\r\nPositioned\r\n{\r\n\tteam = 1\r\n}\r\n")],
            });
            var window = await Open(game, new Camera());
            window.Groups.SelectMany(g => g.Items).Select(i => i.Settings).OfType<CameraViewModel>().Single().Zoom = 2.3;
            Assert.Equal(language, Phrase.Language);
            await window.ApplyCommand.ExecuteAsync(null);
            Assert.Equal(NoticeKind.Success, window.Notice!.Kind);
            var log = File.ReadAllLines(Directory.GetFiles(RunLog.LogDirectory, "* apply *.log").Single());
            var saved = JsonNode.Parse(File.ReadAllText(AppSettings.FilePath))!["games"]!["PoE1"]!.AsObject();
            foreach (var place in (string[])["path", "recent", "applied"]) // each game of a test has its own folder
                saved.Remove(place);
            results.Add((game.Read(character)!, saved.ToJsonString(),
                [.. log.Select(l => Times().Replace(l.Replace(game.IndexPath, "", StringComparison.Ordinal), ""))]));
            Directory.Delete(RunLog.LogDirectory, true);
        }

        Assert.Equal(results[0].Camera, results[1].Camera);
        Assert.Contains("2.3", System.Text.Encoding.Unicode.GetString(results[0].Camera), StringComparison.Ordinal);
        Assert.Contains("2.3", results[0].Settings, StringComparison.Ordinal);
        Assert.Equal(results[0].Settings, results[1].Settings);
        Assert.Equal(results[0].Log, results[1].Log);
    }

    [GeneratedRegex(@"\d+([:.,]\d+)*")]
    private static partial Regex Times();

    [Fact]
    public async Task The_report_is_in_English() // LG-6
    {
        using var game = Game();
        var window = await Open(game, TextPatch.Append("1", A));
        window.Notice = MainWindowViewModel.ErrorNotice(new UnauthorizedAccessException(), game.IndexPath);
        var english = window.MakeReport();

        window.IsVietnamese = true;

        Assert.StartsWith("Windows không cho", window.StatusText);
        Assert.Contains("Windows does not let PoeRedux change this folder", english);
        Assert.Equal(english, window.MakeReport());
    }

    [Fact]
    public void Numbers_follow_the_language() // VI-2
    {
        var phrase = Phrase.T($"{1480:N0} files patched, backed up");
        Assert.Equal(("1,480 files patched, backed up", "Đã vá 1.480 tệp, đã sao lưu"), (phrase.In(Language.English), phrase.In(Language.Vietnamese)));
        Assert.Equal(("1.5 GB", "1,5 GB"), (Preflight.Size(3L << 29).In(Language.English), Preflight.Size(3L << 29).In(Language.Vietnamese)));
    }

    [Fact]
    public void Phrases_with_the_same_words_are_equal_and_can_be_put_together()
    {
        var files = Phrase.T("1 file");
        var whole = Phrase.T($"Restored {files}") + ". " + Phrase.Join(", ", [files, Phrase.Raw("x {0}")]);

        Assert.Equal(Phrase.Raw("Restored 1 file. 1 file, x {0}"), whole);
        Assert.Equal("Đã khôi phục 1 tệp. 1 tệp, x {0}", whole.In(Language.Vietnamese));
    }

    // LG-7: the words of the window, as the source has them.

    [Fact]
    public void Every_text_has_a_Vietnamese_one_with_the_same_values() // LG-7
    {
        var used = Marked().Concat(FromPatches()).ToHashSet(StringComparer.Ordinal);
        Assert.True(used.Count > 400, $"Only {used.Count} texts were found: does the search still work?");

        Assert.Empty(used.Except(Vietnamese.Texts.Keys).Except(Vietnamese.SameWords));
        Assert.Empty(Vietnamese.Texts.Keys.Concat(Vietnamese.SameWords).Except(used)); // what nothing uses any more
        Assert.Empty(Vietnamese.Texts.Where(t => !Values(t.Key).SequenceEqual(Values(t.Value))).Select(t => t.Key));
        Assert.Empty(Vietnamese.Texts.Keys.Intersect(Vietnamese.SameWords));

        static IEnumerable<string> Values(string text) => Placeholder().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal);
    }

    [Fact]
    public void No_text_is_translated_twice() // LG-7: the later one would win without a word
    {
        var lines = File.ReadLines(Path.Combine(Root(), "PoeRedux.Core", "Services", "Vietnamese.cs"));
        Assert.Equal(Vietnamese.Texts.Count, lines.Count(l => l.StartsWith("        [\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_views_hold_no_text_that_cannot_be_translated() // LG-7
    {
        string[] names = ["PoE Redux", "PoE Redux · FunGaming VN", "POE REDUX", "FUN", "GAMING", "PoE 1", "PoE 2", "Path of Exile", "Path of Exile 1", "Path of Exile 2", "EN", "VI", "English", "Tiếng Việt"];
        var bare = Sources("*.axaml").SelectMany(f => BareText().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).Except(names);
        Assert.Empty(bare);
        Assert.All(Sources("*.axaml"), f => Assert.DoesNotContain("StringFormat", File.ReadAllText(f), StringComparison.Ordinal));
    }

    [GeneratedRegex(@"\{\d+(:[^}]*)?\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"(?<![\w.:])(?<!<l:T )(?:Text|Content|Header|ToolTip\.Tip|PlaceholderText|Title|AutomationProperties\.(?:Name|HelpText))=""([^""{][^""]*)""")]
    private static partial Regex BareText();

    [GeneratedRegex(@"\{l:T (?:'([^']*)'|&quot;(.*?)&quot;)\}|<l:T Text=""([^""]*)""")]
    private static partial Regex MarkedInXaml();

    [GeneratedRegex(@"(?<![\w.<])T\((?=[$""])")]
    private static partial Regex MarkedInCode();

    // Texts that come from a variable: what the patches of both games call themselves and their parts.
    private static IEnumerable<string> FromPatches()
    {
        foreach (var patch in Enum.GetValues<PoeGame>().SelectMany(PatchCatalog.Create))
        {
            var note = PatchNotes.For(patch.Id);
            foreach (var text in (string[])[patch.Name, patch.Description, note.Plain, note.Details])
                yield return text;
            if (patch is SwitchPatch switches)
            {
                var icons = patch as MonsterIcons;
                if (icons is null)
                    yield return switches.SwitchHeader;
                foreach (var one in switches.Switches)
                {
                    var section = icons?.SectionOf(one.Id);
                    if (section is not null)
                        yield return section;
                    if (section != MonsterIcons.BeastsSection) // their names are the game's (VI-3)
                        yield return one.Name;
                }
            }
        }
        foreach (var part in (string[])["Whole minimap", "Boundary and tint", "Floor", "Edges"])
            yield return part;
        foreach (var group in ModColorGroup.CreateDefaults())
            yield return group.Id;
        foreach (var name in FolderNames.Names.Concat(Enum.GetNames<FolderGroup>().Where(g => g != nameof(FolderGroup.Portals))))
            yield return name;
        foreach (var category in (string[])["Monsters", "Players", "Area", "Rewards", ModColorDefaults.Strongbox, ModColorDefaults.Expedition, ModColorDefaults.Altar])
            yield return category;
    }

    private static IEnumerable<string> Marked()
    {
        foreach (var match in Sources("*.axaml").SelectMany(f => MarkedInXaml().Matches(File.ReadAllText(f))))
            yield return WebUtility.HtmlDecode(match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value);
        foreach (var file in Sources("*.cs").Where(f => !f.Contains("Debugging", StringComparison.Ordinal) && Path.GetFileName(f) is not ("Phrase.cs" or "Vietnamese.cs")))
        {
            var source = File.ReadAllText(file);
            foreach (Match match in MarkedInCode().Matches(source))
            {
                var at = match.Index + match.Length;
                var key = Literal(source, ref at);
                while (Plus().Match(source, at) is { Success: true } plus)
                {
                    at += plus.Length;
                    key += Literal(source, ref at);
                }
                yield return key;
            }
        }
    }

    [GeneratedRegex(@"\G\s*\+\s*(?=[$""])")]
    private static partial Regex Plus();

    // Reads one string of the source and gives it as Phrase keeps it: with a number for each value.
    private static string Literal(string source, ref int at)
    {
        var holes = source[at] == '$';
        at += holes ? 2 : 1;
        var (key, count) = (new System.Text.StringBuilder(), 0);
        while (source[at] != '"')
        {
            if (source[at] == '\\')
            {
                key.Append(source[at + 1] switch { 'n' => '\n', var c => c });
                at += 2;
            }
            else if (holes && source[at] == '{')
            {
                key.Append('{').Append(count++).Append(Hole(source, ref at)).Append('}');
            }
            else
            {
                key.Append(source[at++]);
            }
        }
        at++;
        return key.ToString();
    }

    // Skips a value with the strings and brackets in it, and gives its format, such as ":N0".
    private static string Hole(string source, ref int at)
    {
        var (depth, format) = (0, -1);
        for (at++; ; at++)
        {
            switch (source[at])
            {
                case '"' or '$':
                    Literal(source, ref at);
                    at--;
                    break;
                case '(' or '[' or '{':
                    depth++;
                    break;
                case '}' when depth == 0:
                    var end = at++;
                    return format < 0 ? "" : source[format..end];
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ':' when depth == 0:
                    format = at;
                    break;
            }
        }
    }

    private static IEnumerable<string> Sources(string pattern) =>
        new[] { "PoeRedux.Core", "PoeRedux.Shell" }.SelectMany(p => Directory.EnumerateFiles(Path.Combine(Root(), p), pattern, SearchOption.AllDirectories))
            .Where(f => !Path.GetRelativePath(Root(), f).Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin"));

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml")))
            folder = folder.Parent!;
        return folder.FullName;
    }
}
