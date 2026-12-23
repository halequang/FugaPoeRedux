namespace PoeRedux.ViewModels;

public enum NoticeKind
{
    Success,
    Warning,
    Error,
}

/// <summary>What the status bar says after a run or an error. The FR rules are in docs/product/requirements.md.</summary>
/// <param name="Text">All of it in one paragraph, with long lists cut. Shown when it fits.</param>
public sealed record Notice(NoticeKind Kind, string Text)
{
    /// <summary>A result with <paramref name="things"/> that need attention.</summary>
    /// <param name="done">What was done, in a few words: the start of <see cref="Short"/>.</param>
    /// <param name="result">What was done, with all numbers.</param>
    /// <param name="things">Each with its text for the paragraph, empty when another one speaks for it, and the whole one for the details. Neither ends with a period.</param>
    public static Notice Of(NoticeKind kind, string done, string result, IReadOnlyList<(string Text, string Whole)> things) =>
        new(kind, string.Join(". ", things.Select(t => t.Text).Where(t => t.Length > 0).Prepend(result)))
        {
            Done = done,
            Result = result,
            Things = [.. things.Select(t => t.Whole)],
        };

    /// <summary>Whether a newer version may do what this one could not.</summary>
    public bool NeedsUpdate { get; init; }

    private string Done { get; init; } = "";
    private string Result { get; init; } = "";

    /// <summary>What needs attention, one whole text each.</summary>
    public IReadOnlyList<string> Things { get; private init; } = [];

    /// <summary>For when <see cref="Text"/> does not fit: what was done and how much needs attention (FR-2), or the first sentence.</summary>
    public string Short => Things.Count == 0 ? FirstSentence(Text)
        : $"{Done}. {(Things.Count == 1 ? "1 thing" : $"{Things.Count} things")} to look at.";

    /// <summary>Everything, with a line for each thing that needs attention (FR-1).</summary>
    public string Details => Things.Count == 0 ? Text
        : string.Join(Environment.NewLine, Things.Select(t => $"• {t}.").Prepend(Result + "."));

    public static string FirstSentence(string text)
    {
        var end = text.AsSpan().IndexOfAny('\r', '\n');
        var line = end < 0 ? text : text[..end];
        return line.IndexOf(". ", StringComparison.Ordinal) is > 0 and var stop ? line[..(stop + 1)] : line;
    }

    // The same words are the same notice, however they were put together.
    public bool Equals(Notice? other) => other is not null && Kind == other.Kind && Text == other.Text;
    public override int GetHashCode() => HashCode.Combine(Kind, Text);
}
