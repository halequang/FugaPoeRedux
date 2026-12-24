using System.Text;

namespace PoeRedux.Services;

/// <summary>Finds known names in a list that a person wrote. The UL rules are in docs/product/window-additions.md.</summary>
/// <param name="Found">The known names in it, each once.</param>
/// <param name="Unknown">What is no known name, each once and as it was written.</param>
public sealed record NameList(IReadOnlyList<string> Found, IReadOnlyList<string> Unknown)
{
    /// <summary>More text than this is no list of names (UL-6).</summary>
    public const int MaxBytes = 1024 * 1024;

    public static bool IsTooLong(string text) => Encoding.UTF8.GetByteCount(text) > MaxBytes;

    /// <summary>One name on each line, or names between commas. Only whole names count (UL-1, UL-2).</summary>
    public static NameList Read(string text, IEnumerable<string> known)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in known)
            names.TryAdd(Plain(name), name);
        // No name has more commas than this, so a long line of them is still read quickly.
        var mostParts = names.Keys.Select(n => n.Count(c => c == ',') + 1).DefaultIfEmpty(1).Max();
        var found = new HashSet<string>(StringComparer.Ordinal);
        var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n', '\r'))
        {
            var parts = line.Split(',');
            for (var i = 0; i < parts.Length;)
            {
                // The longest first: a name can contain a comma.
                var take = Math.Min(mostParts, parts.Length - i);
                string? name = null;
                while (take > 0 && !names.TryGetValue(Plain(string.Join(',', parts, i, take)), out name))
                    take--;
                if (name is not null)
                    found.Add(name);
                else if (Trim(parts[i]) is { Length: > 0 } part)
                    unknown.Add(part);
                i += Math.Max(take, 1);
            }
        }
        return new([.. found], [.. unknown]);
    }

    // Some programs put a byte order mark before the text.
    private static string Trim(string text) => text.Trim().Trim('\uFEFF').Trim();

    private static string Plain(string name) => Trim(name).Normalize().Replace('\u2019', '\'').Replace('\u2018', '\'').Replace('\u02BC', '\'').Replace('`', '\'').Replace('\u00B4', '\'');
}
