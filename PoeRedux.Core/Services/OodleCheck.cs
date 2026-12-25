using System.Runtime.InteropServices;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <param name="Text">What is wrong, for the user.</param>
/// <param name="NeedsRuntime">The Visual C++ runtime is what is missing, and <see cref="OodleCheck.RuntimePage"/> has it.</param>
/// <param name="Error">The error of the loader, for the log.</param>
/// <param name="Denied">Windows does not let the app load the file that is there, so downloading it again would not help.</param>
public sealed record OodleProblem(Phrase Text, bool NeedsRuntime, Exception Error, bool Denied = false);

/// <summary>
/// Whether Oodle can be loaded, which unpacks and packs every game file. oo2core.dll comes with the app, but imports
/// VCRUNTIME140.dll, which a fresh Windows may not have. Windows then says only that a DLL was not found.
/// </summary>
public static class OodleCheck
{
    /// <summary>Microsoft's page with the runtime. The app never downloads it by itself.</summary>
    public const string RuntimePage = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";

    /// <summary>Loads Oodle the way the bundle library does. It stays loaded, so a good check is also the first use.</summary>
    /// <returns>Null when it works.</returns>
    public static OodleProblem? Run() =>
        // There is no Oodle for other systems. Development there goes on without it.
        OperatingSystem.IsWindows() ? Run(Load, () => NativeLibrary.TryLoad("VCRUNTIME140.dll", out _)) : null;

    /// <summary>Where Windows looks for the file, for the log. The release unpacks it to a folder of its own.</summary>
    public static string Folders => AppContext.BaseDirectory + ";" + AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES");

    internal static void Load() => NativeLibrary.Load("oo2core", typeof(LibBundle3.Index).Assembly, null);

    internal static OodleProblem? Run(Action loadOodle, Func<bool> hasRuntime)
    {
        try
        {
            loadOodle();
            return null;
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
        {
            // The loader's exception has the error of Windows only in its text, but always as this number.
            bool Is(int error) => e.Message.Contains($"0x{0x80070000 | (uint)error:X8}", StringComparison.OrdinalIgnoreCase);
            if (Is(225) || Is(226)) // ERROR_VIRUS_INFECTED, ERROR_VIRUS_DELETED
                return new OodleProblem(ErrorAdvice.Blocked, false, e, Denied: true);
            if (Is(5)) // ERROR_ACCESS_DENIED
                return new OodleProblem(ErrorAdvice.MayBeBlocked("oo2core.dll"), false, e, Denied: true);
            return hasRuntime()
                ? new OodleProblem(T("oo2core.dll, a part of PoeRedux, cannot be loaded. Download PoeRedux again."), false, e)
                : new OodleProblem(T("The Visual C++ runtime that PoeRedux needs is missing."), true, e);
        }
    }
}
