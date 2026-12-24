using System.Text.RegularExpressions;

namespace PoeRedux.Services;

/// <summary>
/// The text of a release as plain text (UN-3). It comes from GitHub, so nothing of it is loaded, opened or run: a link
/// becomes its words, and a picture goes away. The UN rules are in docs/product/requirements.md.
/// </summary>
public static partial class ReleaseNotes
{
    // Longer than any changelog here. The window should not wait for a text of any size.
    private const int MaxLength = 20_000;

    [GeneratedRegex(@"!\[[^\]\n]*\]\([^)\n]*\)|<!--.*?-->|</?[A-Za-z][^>\n]*>", RegexOptions.Singleline)]
    private static partial Regex Dropped();

    [GeneratedRegex(@"\[([^\]\n]+)\]\([^)\n]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"\*\*(.+?)\*\*|__(.+?)__|`([^`\n]+)`")]
    private static partial Regex Marked();

    /// <summary>What the release says it changes, or null when it says nothing (UN-5).</summary>
    public static string? Of(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return null;
        if (markdown.Length > MaxLength)
            markdown = markdown[..MaxLength] + "…";
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        // scripts/release.cs puts the changes under this heading, and how to install by hand after it.
        var changes = lines.SkipWhile(l => l.Trim() != "### Changelog").Skip(1).TakeWhile(l => !l.StartsWith("### ", StringComparison.Ordinal)).ToList();
        IEnumerable<string> shown = changes.Exists(l => l.Trim().Length > 0) ? changes : lines;
        var text = Dropped().Replace(string.Join('\n', shown), "");
        text = Marked().Replace(Link().Replace(text, "$1"), "$1$2$3");
        var plain = text.Split('\n').Select(l => Plain(l.TrimEnd()));
        var result = string.Join('\n', plain).Trim();
        while (result.Contains("\n\n\n", StringComparison.Ordinal))
            result = result.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        return result.Length == 0 ? null : result.ReplaceLineEndings();
    }

    private static string Plain(string line)
    {
        var start = line.TrimStart();
        var indent = line[..^start.Length];
        if (start.StartsWith('#'))
            return start.TrimStart('#').Trim();
        return start.StartsWith("- ", StringComparison.Ordinal) || start.StartsWith("* ", StringComparison.Ordinal) ? $"{indent}• {start[2..]}" : line;
    }
}
