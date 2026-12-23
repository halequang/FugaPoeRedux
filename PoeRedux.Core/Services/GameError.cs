using PoeRedux.Patches;

namespace PoeRedux.Services;

/// <summary>What the text of an error of the game says about the patches. The NF rules are in docs/product/logs-and-crashes.md.</summary>
/// <param name="File">The file that the text names, as the game's index writes it, or null when it names none.</param>
/// <param name="IsPatched">Whether PoE Redux changed that file.</param>
/// <param name="Patches">The ids of the patches that changed it. Empty when that is not known, as after an Apply of an older version.</param>
public sealed record GameError(string? File, bool IsPatched, IReadOnlyList<string> Patches)
{
    private static readonly char[] Quotes = ['"', '“', '”', '„', '«', '»'];

    /// <summary>
    /// Reads <paramref name="text"/>, in any language, and looks its file up in <paramref name="backup"/>. The game's files are
    /// not opened (NF-8). Of several files, a patched one goes first, and then the one that is named first.
    /// </summary>
    public static GameError Read(string text, BackupStore? backup)
    {
        text = text.ToLowerInvariant().Replace('\\', '/').Replace("//", "/");

        // Looking for each patched file also finds names with spaces, which have no clear end without quotes.
        var patched = (backup?.Entries ?? new Dictionary<string, BackupEntry>())
            .Where(e => e.Value.IsPatched)
            .Select(e => (Path: e.Key, At: IndexOf(text, e.Key.ToLowerInvariant())))
            .Where(f => f.At >= 0)
            .OrderBy(f => f.At).ThenByDescending(f => f.Path.Length)
            .Select(f => f.Path).FirstOrDefault();
        if (patched is not null)
            return new GameError(patched, true, backup!.PatchesOf(patched));

        var name = Names(text).FirstOrDefault();
        // The backup list leaves out the file that marks the install, but all files there are PoE Redux's.
        return new GameError(name, name?.StartsWith(PatchPlan.ObjectPrefix, StringComparison.Ordinal) == true, []);
    }

    // The whole name: not the end of a longer path, and not the start of a longer extension, as .dat is of .dat64.
    private static int IndexOf(string text, string path)
    {
        for (var at = text.IndexOf(path, StringComparison.Ordinal); at >= 0; at = text.IndexOf(path, at + 1, StringComparison.Ordinal))
        {
            var end = at + path.Length;
            if ((at == 0 || !IsOfName(text[at - 1])) && (end == text.Length || !IsOfName(text[end])))
                return at;
        }
        return -1;
    }

    private static bool IsOfName(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '/' or '-';

    // Only between quotes, which are the odd parts, may a name have spaces.
    private static IEnumerable<string> Names(string text) => text.Split('\n')
        .SelectMany(line => line.Split(Quotes).Select((part, i) => (Text: part.Trim(), Quoted: i % 2 == 1)))
        .SelectMany(part => part.Quoted && IsName(part.Text) ? [part.Text] : part.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        .Select(part => part.Trim(' ', '\t', '\'', '`', '‘', '’', '(', ')', '[', ']', '<', '>', ',', ';', ':', '.', '!', '?'))
        .Where(IsName);

    // A folder, a name and an extension, such as metadata/effects/fog.ao.
    private static bool IsName(string part)
    {
        var dot = part.LastIndexOf('.');
        return part.IndexOf('/') > 0 && dot > part.LastIndexOf('/') + 1 && part.Length - dot is > 2 and < 10
            && char.IsAsciiLetter(part[dot + 1]) && part[(dot + 1)..].All(char.IsAsciiLetterOrDigit);
    }
}
