using PoeRedux.Models;
using System.Text.Json;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>An install to choose from. The RI rules are in docs/product/requirements.md.</summary>
/// <param name="Path">Its game file.</param>
/// <param name="HasBackup">PoeRedux has a backup of it, so it is patched.</param>
/// <param name="Exists">False when the game file is not there now, as with a drive that is unplugged.</param>
/// <param name="InUse">It is the chosen game file.</param>
/// <param name="CanForget">It can be taken off the list (RI-3, RI-4).</param>
/// <param name="IsNew">It was found on this PC, and no Apply used it yet.</param>
public sealed record KnownInstall(string Path, bool HasBackup, bool Exists, bool InUse, bool CanForget, bool IsNew)
{
    public string Folder => new FoundInstall(PoeGame.PoE1, "", Path).Folder;

    /// <summary>What the player should know about it, such as "in use, patched".</summary>
    public string Status => Join(", ", new[]
    {
        InUse ? T("in use") : null,
        HasBackup ? T("patched") : null,
        !Exists ? T("missing") : null,
        IsNew && !InUse ? T("found on this PC") : null,
    }.OfType<Phrase>());

    /// <summary>The name of the button that takes it off the list, for a screen reader.</summary>
    public string ForgetName => T($"Take {Folder} off this list");

    public bool HasStatus => Status.Length > 0;
}

/// <summary>The installs of one game that the app knows: used before, with a backup, or found on this PC.</summary>
public static class KnownInstalls
{
    /// <summary>
    /// The installs to offer, without reading a game file: those of <paramref name="recent"/> in their order, others that have
    /// a backup, then those of <paramref name="found"/>. It looks for each file, so it can wait for a sleeping drive.
    /// </summary>
    public static IReadOnlyList<KnownInstall> List(PoeGame game, IReadOnlyList<string> recent, string current, IEnumerable<FoundInstall> found)
    {
        var backups = Backups(game);
        var list = new List<KnownInstall>();
        foreach (var path in recent)
            Add(path, isRecent: true, isNew: false);
        // A missing one is left out here: it could not be taken off the list.
        foreach (var path in (backups ?? []).Where(File.Exists))
            Add(path, isRecent: false, isNew: false);
        foreach (var install in found.Where(f => f.Game == game))
            Add(install.Path, isRecent: false, isNew: true);
        return list;

        void Add(string path, bool isRecent, bool isNew)
        {
            if (list.Exists(i => BackupStore.SameFile(i.Path, path)))
                return;
            var exists = File.Exists(path);
            var patched = backups?.Exists(b => BackupStore.SameFile(b, path)) == true;
            list.Add(new KnownInstall(path, patched, exists, current.Length > 0 && BackupStore.SameFile(current, path),
                CanForget: isRecent && !(exists && (patched || backups is null)), isNew));
        }
    }

    /// <summary>Whether <paramref name="path"/> has to stay on the list: it is there, and patched or not known to be clean (RI-4).</summary>
    public static bool MustStay(PoeGame game, string path) =>
        File.Exists(path) && Backups(game)?.Exists(b => BackupStore.SameFile(b, path)) != false;

    // The game files that have a backup, or null when a backup cannot be read.
    private static List<string>? Backups(PoeGame game)
    {
        try { return BackupStore.All(game).Select(s => s.Install).OfType<string>().ToList(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
