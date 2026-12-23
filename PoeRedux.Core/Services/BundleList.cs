using System.Globalization;
using System.Text;

namespace PoeRedux.Services;

/// <summary>Why the patched files of an install are the game's own again. The LL rules are in docs/product/requirements.md.</summary>
public enum ReplacedBy
{
    /// <summary>The last Apply was by a version that did not remember the game's bundles.</summary>
    Unknown,

    /// <summary>The game has other bundles than at the last Apply (LL-2).</summary>
    Update,

    /// <summary>The game has the same bundles, so nothing was updated: the launcher put its files back, or the player had them verified (LL-3).</summary>
    Launcher,

    /// <summary>As <see cref="Launcher"/>, and it was so before the last Apply too (LL-4).</summary>
    LauncherAgain,
}

internal static class BundleList
{
    /// <summary>A hash of the names and sizes of the game's own bundles, which only an update changes (LL-1).</summary>
    public static string Fingerprint(LibBundle3.Index index)
    {
        var lines = new List<string>();
        foreach (var bundle in index.Bundles.Span)
        {
            if (!PatchIndex.IsPatchBundle(bundle.Path))
                lines.Add(bundle.Path + "|" + bundle.UncompressedSize.ToString(CultureInfo.InvariantCulture));
        }
        lines.Sort(StringComparer.Ordinal);
        return BackupStore.Hash(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
    }
}
