#:project ../PoeRedux.Core/PoeRedux.Core.csproj
#:property PublishAot=false

// Runs every patch on a real game without writing to it: dotnet run scripts/game-check.cs -- <game file> [--save]
// The game file is Content.ggpk or Bundles2/_.index.bin, and the game may be running. --save keeps the numbers in
// artifacts/game-check, and later runs say what changed since. It also writes the whole list of particles that kept effects
// lose to a file beside them. Run it on both games before a release.
// Exit code 1 when a patch or a switch fails, 2 when the check could not be done, or not for every file.

using PoeRedux.Services;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

var files = args.Where(a => a != "--save").ToArray();
if (files is not [var path] || path.StartsWith('-') || !GameIndex.IsSupported(path) || !File.Exists(path))
{
    Console.Error.WriteLine("Usage: dotnet run scripts/game-check.cs -- <Content.ggpk or _.index.bin> [--save]");
    return 2;
}

var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, ".."));
try
{
    // It comes with the app, not with the library that this script uses.
    if (OperatingSystem.IsWindows())
        NativeLibrary.Load(Path.Combine(root, "PoeRedux.Shell", "oo2core.dll"));

    var report = GameCheck.Run(path);
    var savedPath = Path.Combine(root, "artifacts", "game-check", report.Game.ToString().ToLowerInvariant() + ".json");
    var saved = File.Exists(savedPath) ? JsonNode.Parse(File.ReadAllText(savedPath)) as JsonObject : null;
    Console.WriteLine(report.Game);
    foreach (var line in report.Lines(saved))
        Console.WriteLine(line);
    if (args.Contains("--save"))
    {
        Directory.CreateDirectory(Path.GetDirectoryName(savedPath)!);
        File.WriteAllText(savedPath, report.ToJson().ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Saved the numbers: " + Path.GetRelativePath(root, savedPath));
        if (report.Kept is { } kept)
        {
            var listPath = Path.ChangeExtension(savedPath, ".kept.txt");
            File.WriteAllLines(listPath, kept.Lines(int.MaxValue, int.MaxValue).Prepend(kept.Numbers));
            Console.WriteLine("Saved the list of kept effects: " + Path.GetRelativePath(root, listPath));
        }
    }
    return report.ExitCode;
}
catch (Exception e)
{
    Console.Error.WriteLine("The check could not be done: " + e);
    return 2;
}

static string SourcePath([CallerFilePath] string path = "") => path;
