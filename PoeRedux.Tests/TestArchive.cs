using LibGGPK3;
using LibGGPK3.Records;
using System.Text;

namespace PoeRedux.Tests;

/// <summary>A small Content.ggpk, the one file that holds the whole game of the standalone client.</summary>
internal static class TestArchive
{
    /// <summary>
    /// Puts the files of <paramref name="folder"/> under Bundles2 in the archive. An archive that exists keeps its other
    /// files, as with an update of the game.
    /// </summary>
    public static void Pack(string path, string folder)
    {
        if (!File.Exists(path))
            File.WriteAllBytes(path, Empty());
        using var archive = new GGPK(path);
        foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            archive.Root.FindOrAddFile("Bundles2/" + Path.GetRelativePath(folder, file).Replace('\\', '/'), out var record);
            record.Write(File.ReadAllBytes(file));
        }
    }

    /// <summary>The bytes of every file, by its path in the archive.</summary>
    public static Dictionary<string, byte[]> Files(string path)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (name, offset, length) in Records(path))
        {
            using var stream = File.OpenRead(path);
            stream.Position = offset;
            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            files.Add(name, bytes);
        }
        return files;
    }

    /// <summary>
    /// Reads the archive by its format and not through LibGGPK3, which wrote it. Throws when the records do not fill the
    /// file from start to end, when a folder points to something that is not a record, or when one is in no folder.
    /// </summary>
    private static List<(string Path, long Offset, int Length)> Records(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path), Encoding.Unicode);
        var stream = reader.BaseStream;
        var unused = new Dictionary<long, string>();
        for (long at = 0; at < stream.Length;)
        {
            stream.Position = at;
            var length = reader.ReadUInt32();
            var tag = Encoding.ASCII.GetString(reader.ReadBytes(4));
            if (length < 8 || at + length > stream.Length || tag is not ("GGPK" or "PDIR" or "FILE" or "FREE"))
                throw new InvalidDataException($"No record at {at}: {tag}, {length} bytes.");
            unused.Add(at, tag);
            at += length;
        }

        stream.Position = 12;
        var root = reader.ReadInt64();
        var free = reader.ReadInt64();
        unused.Remove(0);
        var files = new List<(string, long, int)>();
        Read(root, "");
        while (free != 0)
        {
            Take(free, "FREE");
            stream.Position = free + 8;
            free = reader.ReadInt64();
        }
        return unused.Count == 0 ? files : throw new InvalidDataException("In no folder: " + string.Join(", ", unused));

        void Take(long at, string expected)
        {
            if (!unused.Remove(at, out var tag) || (expected != "" && tag != expected))
                throw new InvalidDataException($"Expected {expected} at {at}, found {tag ?? "nothing, or one used twice"}.");
        }

        void Read(long at, string parent)
        {
            Take(at, "");
            stream.Position = at;
            var length = reader.ReadUInt32();
            var isFolder = reader.ReadUInt32() == 0x52494450; // PDIR
            var nameLength = reader.ReadInt32();
            var count = isFolder ? reader.ReadInt32() : 0;
            stream.Position += 32; // hash
            var name = parent + Encoding.Unicode.GetString(reader.ReadBytes(nameLength * 2)).TrimEnd('\0');
            if (!isFolder)
            {
                files.Add((name, stream.Position, (int)(at + length - stream.Position)));
                return;
            }
            var children = new long[count];
            for (var i = 0; i < count; i++)
            {
                stream.Position += 4; // name hash
                children[i] = reader.ReadInt64();
            }
            foreach (var child in children)
                Read(child, name.Length == 0 ? "" : name + "/");
        }
    }

    // The first record and a root folder with nothing in it.
    private static byte[] Empty()
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(28);
        writer.Write("GGPK"u8);
        writer.Write(3); // the version for Windows, with names in UTF-16
        writer.Write(28L); // the root folder
        writer.Write(0L); // no free space
        writer.Write(50);
        writer.Write("PDIR"u8);
        writer.Write(1); // the length of its name: only the final zero
        writer.Write(0); // no files
        writer.Write(new byte[32]);
        writer.Write((short)0);
        return stream.ToArray();
    }
}
