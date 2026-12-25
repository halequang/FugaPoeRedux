using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace PoeRedux;

/// <summary>Makes a Windows shortcut (QA-7). Its COM code is generated, because the release is trimmed and has no built-in COM.</summary>
public static partial class Shortcut
{
    /// <summary>Where shortcuts go. Tests set another folder.</summary>
    public static string Folder { get; set; } = System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory);

    /// <summary>Makes <paramref name="name"/>.lnk, or replaces it, and returns its path.</summary>
    public static string Create(string name, string exe, string arguments)
    {
        var path = Path.Combine(Folder, name + ".lnk");
        var shellLink = new Guid("00021401-0000-0000-C000-000000000046");
        var wanted = typeof(IShellLinkW).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(in shellLink, 0, 1, in wanted, out var link)); // CLSCTX_INPROC_SERVER
        link.SetPath(exe);
        link.SetArguments(arguments);
        link.SetWorkingDirectory(Path.GetDirectoryName(exe) ?? "");
        ((IPersistFile)link).Save(path, true);
        return path;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out IShellLinkW link);

    // The order of the methods is the interface. Those that are not used have no real parameters.
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("000214F9-0000-0000-C000-000000000046")]
    internal partial interface IShellLinkW
    {
        void GetPath(nint file, int length, nint data, uint flags);
        void GetIDList(nint list);
        void SetIDList(nint list);
        void GetDescription(nint text, int length);
        void SetDescription(string text);
        void GetWorkingDirectory(nint folder, int length);
        void SetWorkingDirectory(string folder);
        void GetArguments(nint arguments, int length);
        void SetArguments(string arguments);
        void GetHotkey(nint key);
        void SetHotkey(ushort key);
        void GetShowCmd(nint show);
        void SetShowCmd(int show);
        void GetIconLocation(nint file, int length, nint index);
        void SetIconLocation(string file, int index);
        void SetRelativePath(string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath(string file);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("0000010B-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassID(nint id);
        [PreserveSig] int IsDirty();
        void Load(string file, uint mode);
        void Save(string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
        void SaveCompleted(string file);
        void GetCurFile(nint file);
    }
}
