using LibBundle3;
using LibBundle3.Records;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Text;
using System.Text.Json.Nodes;

// BackupStore.BackupDirectory is static, so tests that use it cannot run side by side.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace PoeRedux.Tests;

/// <summary>
/// A small game install in a temporary folder, in the game's format: Bundles2/_.index.bin and its bundles, or with
/// <see cref="AsArchive"/> a Content.ggpk that holds them. It opens through <see cref="GameIndex"/> as a real one does, and keeps its backups in the same folder.
/// </summary>
internal sealed class TestGame : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");
    private string _install = "Game";

    /// <summary>Makes new installs as the standalone client has them: everything in one Content.ggpk. See ArchiveTests.cs.</summary>
    public static bool AsArchive { get; set; }

    private readonly bool _archived = AsArchive;
    private string ArchivePath => Path.Combine(_folder.FullName, _install, "Content.ggpk");

    /// <param name="bundles">The files of each bundle, by path. Paths are lowercase, as in PoE's own index.</param>
    public TestGame(params Dictionary<string, byte[]>[] bundles)
    {
        BackupStore.BackupDirectory = Path.Combine(_folder.FullName, "Backups");
        Install(bundles);
    }

    private TestGame(string backups, Dictionary<string, byte[]>[] bundles) : this(bundles) => BackupStore.BackupDirectory = backups;

    /// <summary>Another install of the same game on this PC: its own folder, the same place for backups.</summary>
    public static TestGame Beside(TestGame other, params Dictionary<string, byte[]>[] bundles) =>
        new(Path.Combine(other._folder.FullName, "Backups"), bundles);

    public string BundleFolder => Path.Combine(_folder.FullName, _install, "Bundles2");

    /// <summary>Moves the game to another folder, as a player does to free a drive.</summary>
    public void Move()
    {
        var from = Path.Combine(_folder.FullName, _install);
        _install += " moved";
        MoveFolder(from, Path.Combine(_folder.FullName, _install));
    }

    /// <summary>
    /// Renames a folder. Windows refuses that while another program, such as a virus scanner, has a file in it open, and
    /// these files were just written. So it is tried again for a short time.
    /// </summary>
    public static void MoveFolder(string from, string to)
    {
        for (var tries = 1; ; tries++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && tries < 40 && Directory.Exists(from) && !Directory.Exists(to)) { }
            Thread.Sleep(50);
        }
    }

    /// <summary>Moves the game into a Steam library, with the file in which Steam lists it.</summary>
    /// <param name="listed">The folder that Steam lists, or null for the one the game is in.</param>
    public void MoveToSteam(string appId, string? listed = null)
    {
        const string folder = "Path of Exile";
        var from = Path.Combine(_folder.FullName, _install);
        _install = Path.Combine("Steam", "steamapps", "common", folder);
        Directory.CreateDirectory(Path.Combine(_folder.FullName, "Steam", "steamapps", "common"));
        MoveFolder(from, Path.Combine(_folder.FullName, _install));
        File.WriteAllText(Path.Combine(_folder.FullName, "Steam", "steamapps", $"appmanifest_{appId}.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{appId}\"\n\t\"installdir\"\t\t\"{listed ?? folder}\"\n}}\n");
    }

    /// <summary>Copies the game over this one, patched files included.</summary>
    public void CopyFrom(TestGame other)
    {
        if (_archived)
        {
            File.Copy(other.ArchivePath, ArchivePath, true);
            return;
        }
        Directory.Delete(BundleFolder, true);
        foreach (var file in Directory.GetFiles(other.BundleFolder, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(BundleFolder, Path.GetRelativePath(other.BundleFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>The backup the app shows for this install before it reads the game.</summary>
    public BackupStore? Backup => BackupStore.Find(PoeGame.PoE1, IndexPath);
    /// <summary>The file a player chooses: _.index.bin, or Content.ggpk.</summary>
    public string IndexPath => _archived ? ArchivePath : Path.Combine(BundleFolder, "_.index.bin");

    /// <summary>Bundles PoE Redux made, by file name.</summary>
    public string[] OurBundles => _archived
        ? Snapshot().Keys.Where(f => f.StartsWith("Folders/", StringComparison.Ordinal)).Select(f => f["Folders/".Length..]).Order().ToArray()
        : Files(Path.Combine(BundleFolder, "Folders"));

    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Writes the game's files, as an install or an update does: the index then points only to the game's bundles.</summary>
    public void Install(params Dictionary<string, byte[]>[] bundles)
    {
        var content = new MemoryStream();
        using var writer = new BinaryWriter(content);
        var files = new List<(string Path, int Bundle, int Offset, int Size)>();

        writer.Write(bundles.Length);
        for (var i = 0; i < bundles.Length; i++)
        {
            var data = new MemoryStream();
            foreach (var (path, bytes) in bundles[i])
            {
                files.Add((path, i, (int)data.Length, bytes.Length));
                data.Write(bytes);
            }
            var name = "Data/" + i;
            NewBundle.Write(Path.Combine(BundleFolder, name + ".bundle.bin"), data.ToArray());
            writer.Write(name.Length);
            writer.Write(Encoding.UTF8.GetBytes(name));
            writer.Write((int)data.Length);
        }

        writer.Write(files.Count);
        foreach (var (path, bundle, offset, size) in files)
        {
            writer.Write(PathHash.Of(path));
            writer.Write(bundle);
            writer.Write(offset);
            writer.Write(size);
        }

        // One directory that lists every path in full. An empty name hashes to the value that marks this hash.
        var paths = new MemoryStream();
        foreach (var (path, _, _, _) in files)
        {
            paths.Write(BitConverter.GetBytes(1));
            paths.Write(Encoding.UTF8.GetBytes(path + "\0"));
        }
        writer.Write(1);
        writer.Write(PathHash.Of(""));
        writer.Write(0);
        writer.Write((int)paths.Length);
        writer.Write((int)paths.Length);
        writer.Write(NewBundle.Bytes(paths.ToArray()));

        NewBundle.Write(Path.Combine(BundleFolder, "_.index.bin"), content.ToArray());
        if (_archived)
        {
            TestArchive.Pack(ArchivePath, BundleFolder);
            Directory.Delete(BundleFolder, true);
        }
    }

    public PatchResult Apply(params IPatch[] patches) => Apply(null, patches);

    public PatchResult Apply(IProgress<PatchProgress>? progress, params IPatch[] patches) =>
        GameIndex.Use(IndexPath, parsePaths: true, index => PatchRunner.Run(index, patches, BackupStore.Open(PoeGame.PoE1, IndexPath, index), progress));

    /// <summary>What an Apply of <paramref name="patches"/> would do, as the window's Try runs it.</summary>
    public PatchResult Try(params IPatch[] patches) =>
        GameIndex.Use(IndexPath, parsePaths: true, index => PatchRunner.Try(index, patches, BackupStore.OpenToTry(PoeGame.PoE1, IndexPath, index)));

    // The app restores without parsing paths, so the tests do too.
    public PatchResult Restore() =>
        GameIndex.Use(IndexPath, parsePaths: false, index => PatchRunner.Restore(index, BackupStore.Open(PoeGame.PoE1, IndexPath, index)));

    /// <summary>What the app checks when it opens: patched files the game has replaced.</summary>
    public int CountReplaced() => GameIndex.Check(IndexPath, PoeGame.PoE1).Replaced;

    /// <summary>The bytes the game would load for <paramref name="path"/>, or null when it has no such file.</summary>
    public byte[]? Read(string path) => GameIndex.ReadFiles(IndexPath, [path])[path];

    public string? ReadText(string path) => Read(path) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>Every file under Bundles2 with its bytes on disk.</summary>
    public Dictionary<string, string> Snapshot() => _archived
        ? TestArchive.Files(ArchivePath).ToDictionary(f => f.Key["Bundles2/".Length..], f => BackupStore.Hash(f.Value))
        : Directory.GetFiles(BundleFolder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(BundleFolder, f), f => BackupStore.Hash(File.ReadAllBytes(f)));

    /// <summary>Leaves the game and the backups as a version without <see cref="InstallMark"/> does.</summary>
    public void RemoveMark()
    {
        GameIndex.Use(IndexPath, false, index =>
        {
            if (index is PatchIndex own && index.TryGetFile(InstallMark.Path, out var record))
            {
                own.PrepareWrites([record]);
                own.RemoveObject(record);
                index.Save();
            }
            return true;
        });
        foreach (var path in Directory.Exists(BackupStore.BackupDirectory) ? Directory.GetFiles(BackupStore.BackupDirectory, "*.backup.json", SearchOption.AllDirectories) : [])
        {
            var list = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            list.Remove("id");
            list["files"]!.AsObject().Remove(InstallMark.Path);
            File.WriteAllText(path, list.ToJsonString());
        }
    }

    /// <summary>
    /// Makes the index one that opens but is half new and half old: from byte <paramref name="from"/> of its content on, it is as in
    /// <paramref name="old"/>, an earlier index file. Mixing the files would not do: the real Oodle refuses the result.
    /// </summary>
    public void MixIndex(byte[] old, int from)
    {
        static byte[] Content(byte[] file)
        {
            using var bundle = new Bundle(new MemoryStream(file), false, null);
            return bundle.ReadWithoutCache(0, bundle.UncompressedSize).ToArray();
        }
        var (before, now) = (Content(old), Content(File.ReadAllBytes(IndexPath)));
        Array.Copy(before, from, now, from, Math.Min(before.Length, now.Length) - from);
        NewBundle.Write(IndexPath, now);
    }

    public void Dispose() => _folder.Delete(true);

    private static string[] Files(string folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Order().ToArray() : [];

    private sealed class NewBundle(Stream stream) : Bundle(stream, (BundleRecord?)null)
    {
        public static byte[] Bytes(byte[] content)
        {
            var stream = new MemoryStream();
            using (var bundle = new NewBundle(stream))
                bundle.Save(content);
            return stream.ToArray();
        }

        public static void Write(string path, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Bytes(content));
        }
    }

    private abstract class PathHash : LibBundle3.Index
    {
        private PathHash() : base("") { }

        public static ulong Of(string path) => MurmurHash64A(Encoding.UTF8.GetBytes(path));
    }
}

/// <summary>A patch that edits the text of the listed files.</summary>
internal sealed class TextPatch(string id, Func<string, string?> edit, params string[] paths) : IPatch
{
    public string Id => id;
    public string Name => id;
    public string Description => id;

    public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan)
    {
        foreach (var path in paths)
        {
            if (Helpers.GameTree.FindFile(root, path) is { } file)
                plan.Add(file, bytes => edit(Encoding.UTF8.GetString(bytes)) is { } text ? TestGame.Text(text) : null);
        }
    }

    public static TextPatch Append(string suffix, params string[] paths) => new("append" + suffix, text => text + suffix, paths);
}

/// <summary>A patch that adds an object to the game.</summary>
internal sealed class ObjectPatch(string type, string content) : IPatch
{
    public string Id => "object";
    public string Name => Id;
    public string Description => Id;

    public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan) => plan.AddObject(type, TestGame.Text(content));
}

/// <summary>Runs an action when a run reaches a stage.</summary>
internal class RunAt(PatchStage stage, Action action) : IProgress<PatchProgress>
{
    public void Report(PatchProgress value)
    {
        if (value.Stage == stage)
            action();
    }
}

/// <summary>Stops a run when it reaches a stage, as a crash there would.</summary>
internal sealed class CrashAt(PatchStage stage) : RunAt(stage, () => throw new CrashException());

internal sealed class CrashException : Exception;
