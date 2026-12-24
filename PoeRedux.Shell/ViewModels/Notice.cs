using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

public enum NoticeKind
{
    Success,
    Warning,
    Error,
}

/// <summary>What the status bar says after a run or an error. The FR rules are in docs/product/requirements.md.</summary>
/// <param name="Text">All of it in one paragraph, with long lists cut. Shown when it fits.</param>
public sealed record Notice(NoticeKind Kind, Phrase Text)
{
    /// <summary>A result with <paramref name="things"/> that need attention.</summary>
    /// <param name="done">What was done, in a few words: the start of <see cref="Short"/>.</param>
    /// <param name="result">What was done, with all numbers.</param>
    /// <param name="things">Each with its text for the paragraph, empty when another one speaks for it, and the whole one for the details. Neither ends with a period.</param>
    public static Notice Of(NoticeKind kind, Phrase done, Phrase result, IReadOnlyList<(Phrase Text, Phrase Whole)> things) =>
        new(kind, Join(". ", things.Select(t => t.Text).Where(t => !t.IsEmpty).Prepend(result)))
        {
            Done = done,
            Result = result,
            Things = [.. things.Select(t => t.Whole)],
        };

    /// <summary>Whether a newer version may do what this one could not.</summary>
    public bool NeedsUpdate { get; init; }

    /// <summary>Whether an Apply or Restore did its work, so that the game can be started (LN-1).</summary>
    public bool GameIsReady { get; init; }

    private Phrase Done { get; init; } = Empty;
    private Phrase Result { get; init; } = Empty;

    /// <summary>What needs attention, one whole text each.</summary>
    public IReadOnlyList<Phrase> Things { get; private init; } = [];

    /// <summary>For when <see cref="Text"/> does not fit: what was done and how much needs attention (FR-2), or the first sentence.</summary>
    public Phrase Short => Things.Count == 0 ? Text.Edit(FirstSentence)
        : Things.Count == 1 ? T($"{Done}. 1 thing to look at.") : T($"{Done}. {Things.Count} things to look at.");

    /// <summary>Everything, with a line for each thing that needs attention (FR-1).</summary>
    public Phrase Details => Things.Count == 0 ? Text
        : Join(Environment.NewLine, Things.Select(t => "• " + t + ".").Prepend(Result + "."));

    public static string FirstSentence(string text)
    {
        var end = text.AsSpan().IndexOfAny('\r', '\n');
        var line = end < 0 ? text : text[..end];
        return line.IndexOf(". ", StringComparison.Ordinal) is > 0 and var stop ? line[..(stop + 1)] : line;
    }

    // The same words are the same notice, however they were put together.
    public bool Equals(Notice? other) => other is not null && Kind == other.Kind && Text.Equals(other.Text);
    public override int GetHashCode() => HashCode.Combine(Kind, Text);
}
