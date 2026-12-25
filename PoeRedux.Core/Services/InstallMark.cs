using LibBundle3.Records;
using PoeRedux.Patches;
using System.Text;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>What the mark in a game says, or what its absence means.</summary>
public enum InstallState
{
    /// <summary>Clean, restored, or patched with a backup that this Windows account has.</summary>
    Known,

    /// <summary>Patched, and the backup is not in this Windows account.</summary>
    PatchedElsewhere,

    /// <summary>The game uses PoE Redux's bundles, and neither a mark nor a backup tells if it was restored.</summary>
    MaybePatched,

    /// <summary>The last run stopped while it wrote to Content.ggpk. See <see cref="UnfinishedRun"/>.</summary>
    Unfinished,
}

/// <summary>The game is patched, and its originals are not in this Windows account. Nothing was written.</summary>
public sealed class PatchedElsewhereException() : SaidException(Text)
{
    public static readonly Phrase Text = T("This game is patched, but its backup is not in this Windows account. "
        + "Restore it from the account that patched it, or verify the game files in your launcher.");
}

/// <summary>The game may be patched without a backup, and only the user can know. Nothing was written.</summary>
public sealed class MaybePatchedException() : SaidException(Text)
{
    public static readonly Phrase Text = T("This game may still be patched. If you are not sure, verify the game files first.");
}

/// <summary>
/// A small file PoE Redux adds to the game's index. It says whether the install is patched, and by which backup, so that
/// another Windows account, or a new Windows, does not take patched files for originals. The bundles alone do not tell:
/// originals that were put back stay in PoE Redux's bundles too. Nothing in the game refers to the file, and it goes
/// away when an update or the launcher replaces the index.
/// </summary>
/// <param name="Backup">The number of the backup that holds the originals, or null when they were put back.</param>
internal sealed record InstallMark(string? Backup)
{
    /// <summary>Version 1.2.4 accepts this name in its backup list, and removes the file when it restores.</summary>
    public const string Path = PatchPlan.ObjectPrefix + "install.ot";

    private const string Patched = "PoeRedux patched ", Restored = "PoeRedux restored";

    public byte[] Bytes => Encoding.ASCII.GetBytes(Backup is null ? Restored : Patched + Backup);

    /// <summary>The mark of the game that <paramref name="index"/> belongs to, or null when it has none.</summary>
    public static InstallMark? Read(LibBundle3.Index index)
    {
        if (!index.TryGetFile(Path, out var record) || !PatchIndex.IsReduxFile(record))
            return null;
        var text = Encoding.ASCII.GetString(record.Read().Span);
        // An unknown text is from a later version: patched, as far as this one can tell.
        return new(text == Restored ? null : text.StartsWith(Patched, StringComparison.Ordinal) ? text[Patched.Length..] : "?");
    }
}
