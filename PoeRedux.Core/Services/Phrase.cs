using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace PoeRedux.Services;

public enum Language
{
    English,
    Vietnamese,
}

/// <summary>
/// A text for the window. It keeps its English words and the values in them, and becomes a string in the language that is
/// chosen when it is shown, so that a click on the language also changes the last result. The LG rules are in
/// docs/product/requirements.md.
/// </summary>
/// <remarks>
/// Write <c>T("Close")</c> or <c>T($"Found {count} installs")</c>: a test finds each of these in the source and fails when
/// <see cref="Vietnamese"/> lacks it. A value in the braces must not be a constant: C# would join it with the text first. What is stored must stay a Phrase; a string is in one language for good.
/// </remarks>
[InterpolatedStringHandler]
public sealed class Phrase : IEquatable<Phrase>
{
    // Only grouping and decimals differ. The culture of the program stays English, because patches write numbers with it (LG-5).
    private static readonly CultureInfo VietnameseNumbers = MakeVietnameseNumbers();

    private readonly StringBuilder? _template;
    private readonly List<object?> _values = [];
    private readonly Func<Language, string>? _render;

    /// <summary>For the compiler: it builds an interpolated string that is used as a Phrase.</summary>
    public Phrase(int literalLength, int formattedCount) => _template = new StringBuilder(literalLength + formattedCount * 3);

    private Phrase(Func<Language, string> render) => _render = render;

    public void AppendLiteral(string text) => _template!.Append(text.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));

    public void AppendFormatted<TValue>(TValue value, string? format = null)
    {
        _template!.Append('{').Append(_values.Count);
        if (format is not null)
            _template.Append(':').Append(format);
        _template.Append('}');
        _values.Add(value);
    }

    /// <summary>The language of the window.</summary>
    public static Language Language
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>The language for a player who has not chosen one (LG-2). The program sets it from Windows at its start.</summary>
    public static Language SystemLanguage { get; set; }

    /// <summary>Raised after <see cref="Language"/> changed. Static: a listener that should not live forever must be weak.</summary>
    public static event Action? LanguageChanged;

    /// <summary>Marks a text of the app that has a translation.</summary>
    public static Phrase T(string text) => Known(text);

    /// <inheritdoc cref="T(string)"/>
    public static Phrase T(Phrase text) => text;

    /// <summary>A text that comes from a variable, such as the name of a patch. Without a translation it stays as it is.</summary>
    public static Phrase Known(string text) => new(language => Translate(text, language));

    /// <summary>A text that is the same in every language: a path, a name from the game or the message of an error.</summary>
    public static Phrase Raw(string text) => new(_ => text);

    /// <summary>A day as the language writes it: 23 Dec 2026, or 23/12/2026.</summary>
    public static Phrase Day(DateTime day) => new(language => day.ToString(language == Language.Vietnamese ? "dd'/'MM'/'yyyy" : "d MMM yyyy", CultureInfo.InvariantCulture));

    public static Phrase Empty { get; } = Raw("");

    public static Phrase Join(string separator, IEnumerable<Phrase> phrases)
    {
        var all = phrases.ToArray();
        return new(language => string.Join(separator, all.Select(p => p.In(language))));
    }

    public static Phrase Join(string separator, IEnumerable<string> texts) => Raw(string.Join(separator, texts));

    /// <summary>The message of an error: translated when the app wrote it for the player, else as the program gave it (LG-4).</summary>
    public static Phrase Of(Exception error) => error is SaidException said ? said.Said : Known(error.Message);

    /// <summary>The same text with a change made after the translation, such as to lowercase.</summary>
    public Phrase Edit(Func<string, string> edit) => new(language => edit(In(language)));

    public Phrase TrimPeriod() => Edit(text => text.TrimEnd().TrimEnd('.'));

    /// <summary>For the log and for reports, which stay English (LG-5, LG-6).</summary>
    public string English => In(Language.English);

    public bool IsEmpty => English.Length == 0;

    public string In(Language language)
    {
        if (_render is not null)
            return _render(language);
        var template = Translate(_template!.ToString(), language);
        var values = _values.Select(v => v is Phrase phrase ? phrase.In(language) : v).ToArray();
        return string.Format(language == Language.Vietnamese ? VietnameseNumbers : CultureInfo.InvariantCulture, template, values);
    }

    public override string ToString() => In(Language);

    [return: NotNullIfNotNull(nameof(phrase))]
    public static implicit operator string?(Phrase? phrase) => phrase?.ToString();

    public static Phrase operator +(Phrase a, Phrase b) => new(language => a.In(language) + b.In(language));
    public static Phrase operator +(Phrase a, string b) => a + Raw(b);
    public static Phrase operator +(string a, Phrase b) => Raw(a) + b;

    // The same words are the same phrase, however they were put together.
    public bool Equals(Phrase? other) => other is not null && English == other.English;
    public override bool Equals(object? obj) => Equals(obj as Phrase);
    public override int GetHashCode() => English.GetHashCode(StringComparison.Ordinal);

    private static string Translate(string text, Language language) =>
        language == Language.Vietnamese ? Vietnamese.Texts.GetValueOrDefault(text, text) : text;

    private static CultureInfo MakeVietnameseNumbers()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        return culture;
    }
}

/// <summary>An error with a text for the player. Its <see cref="Exception.Message"/> is English, for the log.</summary>
public class SaidException(Phrase said, Exception? cause = null) : InvalidOperationException(said.English, cause)
{
    public Phrase Said => said;
}
