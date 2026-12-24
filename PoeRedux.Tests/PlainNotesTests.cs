using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Each patch says what the player gets and gives up. The PN rules are in docs/product/requirements.md.</summary>
public class PlainNotesTests
{
    public static TheoryData<string> Ids() => [.. Enum.GetValues<PoeGame>().SelectMany(PatchCatalog.Create).Select(p => p.Id).Distinct()];

    [Theory]
    [MemberData(nameof(Ids))]
    public void Every_patch_says_what_changes_on_the_screen_and_in_the_files(string id) // PN-1, PN-2, PN-5
    {
        var note = PatchNotes.For(id);

        Assert.False(string.IsNullOrWhiteSpace(note.Plain));
        Assert.False(string.IsNullOrWhiteSpace(note.Details));
        Assert.NotEqual(note.Plain, note.Details);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void The_plain_text_names_no_files_and_promises_no_speed(string id) // PN-2, PN-4
    {
        var plain = PatchNotes.For(id).Plain;

        Assert.DoesNotMatch(@"\.(ot|env|hlsl|fxgraph|pet|trl|epk|ao)\b|metadata/|shader", plain);
        Assert.DoesNotMatch(@"(?i)faster|speed|fps|frames|performance|lag", plain);
    }

    [Fact]
    public void The_details_part_starts_closed() // PN-2
    {
        var window = File.ReadAllText(Path.Combine(Root(), "PoeRedux.Shell", "Views", "MainWindow.axaml"));

        Assert.Contains("<ToggleButton Name=\"DetailsToggle\" Classes=\"details\" Content=\"{l:T 'Details'}\" IsChecked=\"False\"", window, StringComparison.Ordinal);
        Assert.Contains("""IsVisible="{Binding #DetailsToggle.IsChecked}" """, window, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_loss_names_its_source() // PN-3
    {
        // A sentence about what may be missed sits under a comment that names an issue or the play check.
        var lines = File.ReadAllLines(Path.Combine(Root(), "PoeRedux.Shell", "ViewModels", "PatchNotes.cs"));
        for (var i = 0; i < lines.Length; i++)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(lines[i], @"=> new\(.*(miss|missing|gone|stays|cannot)"))
                continue;
            Assert.True(i > 0 && lines[i - 1].TrimStart().StartsWith("//", StringComparison.Ordinal)
                && System.Text.RegularExpressions.Regex.IsMatch(lines[i - 1], @"#\d+|play-check"), $"No source above: {lines[i].Trim()}");
        }
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "PoeRedux.Shell", "Views", "MainWindow.axaml")))
            folder = folder.Parent!;
        return folder.FullName;
    }
}
