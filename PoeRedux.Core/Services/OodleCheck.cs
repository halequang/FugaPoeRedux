using System.Runtime.InteropServices;

namespace PoeRedux.Services;

/// <param name="Text">What is wrong, for the user.</param>
/// <param name="NeedsRuntime">The Visual C++ runtime is what is missing, and <see cref="OodleCheck.RuntimePage"/> has it.</param>
/// <param name="Error">The error of the loader, for the log.</param>
public sealed record OodleProblem(string Text, bool NeedsRuntime, Exception Error);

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
            return hasRuntime()
                ? new OodleProblem("oo2core.dll, a part of PoeRedux, cannot be loaded. Download PoeRedux again.", false, e)
                : new OodleProblem("The Visual C++ runtime that PoeRedux needs is missing.", true, e);
        }
    }
}
