using PoeRedux.Models;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PoeRedux.Services;

/// <summary>
/// What a report says about graphics: the renderer the game is set to, the graphics card, and the room on the drive of the
/// game. It only reads, and only when a report is made. RP-7 to RP-10 are in docs/product/window-additions.md.
/// </summary>
internal static class GameGraphics
{
    private const string NotKnown = "not known";

    /// <summary>The user's Documents, where both games keep their settings.</summary>
    public static string Documents { get; set; } = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);

    // PoE 2 was compared with a real file on 2026-12-25. The PoE 1 file on that PC had the name but not the line.
    internal static string SettingsFile(PoeGame game) => game == PoeGame.PoE1
        ? Path.Combine(Documents, "My Games", "Path of Exile", "production_Config.ini")
        : Path.Combine(Documents, "My Games", "Path of Exile 2", "poe2_production_Config.ini");

    /// <summary>
    /// The renderer in the settings of <paramref name="game"/>. The file may hold data about the account, so only known
    /// names are returned, never text from the file (RP-8).
    /// </summary>
    public static string Renderer(PoeGame game)
    {
        try
        {
            // Shared, because the game may be running and save its settings.
            using var stream = new FileStream(SettingsFile(game), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var at = line.IndexOf('=');
                if (at < 0 || !line.AsSpan(0, at).Trim().Equals("renderer_type", StringComparison.OrdinalIgnoreCase))
                    continue;
                return line[(at + 1)..].Trim().ToUpperInvariant() switch
                {
                    "DIRECTX11" => "DirectX 11",
                    "DIRECTX12" => "DirectX 12",
                    "VULKAN" => "Vulkan",
                    _ => NotKnown,
                };
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a report is made without it (RP-10) */ }
        return NotKnown;
    }

    /// <summary>The graphics cards by the names Windows gives them.</summary>
    public static string Cards()
    {
        if (!OperatingSystem.IsWindows())
            return NotKnown;
        var names = new List<string>();
        var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        // One entry for each output of a card, so the same name comes several times.
        for (var i = 0u; EnumDisplayDevices(null, i, ref device, 0); i++)
        {
            if (device.Name.Trim() is { Length: > 0 } name && !names.Contains(name))
                names.Add(name);
        }
        return names.Count > 0 ? string.Join(", ", names) : NotKnown;
    }

    /// <summary>The free space on the drive of <paramref name="gamePath"/>, without the name of the drive (RP-9).</summary>
    public static string Room(string gamePath)
    {
        if (gamePath.Length == 0)
            return NotKnown;
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(gamePath))!).AvailableFreeSpace;
            // Rounded down: a report must not promise room that is not there.
            return (Math.Floor(free / (double)(1L << 30) * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return NotKnown; // such as a network folder
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Output;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? output, uint index, ref DisplayDevice device, uint flags);
}
