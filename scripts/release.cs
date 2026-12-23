#:property PublishAot=false

// Release check: dotnet run scripts/release.cs -- v1.2.5 notes.md
// Stops when the tag is not the version of the app, or CHANGELOG.md has no text for it. Otherwise writes the
// text of the release. The release workflow runs it; before a tag, run it by hand. It publishes nothing.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

if (args.Length != 2)
    return Fail("Usage: dotnet run scripts/release.cs -- <tag> <file for the text>");

var (tag, output) = (args[0], args[1]);
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, ".."));

if (!Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"))
    return Fail($"The tag {tag} is not like v1.2.5.");

const string project = "PoeRedux.Shell/PoeRedux.Shell.csproj";
var version = XDocument.Load(Path.Combine(root, project)).Descendants("Version").Single().Value.Trim();
if (tag != "v" + version)
    return Fail($"The tag is {tag}, but Version in {project} is {version}.");

var lines = File.ReadAllLines(Path.Combine(root, "CHANGELOG.md"));
var changes = string.Join('\n', lines
    .SkipWhile(l => l.TrimEnd() != "## " + version).Skip(1)
    .TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))).Trim();
if (changes.Length == 0)
    return Fail($"CHANGELOG.md has no text under \"## {version}\".");

File.WriteAllText(output, $"""
    ## PoE Redux {tag}

    ### Changelog
    {changes}

    ### Installation
    1. Download `PoeRedux-{tag}-win-x64.exe`
    2. Check that its SHA-256 is the one below
    3. Run the executable

    ### System Requirements
    - Windows 10 version 2004 or later
    - Microsoft Visual C++ runtime (X64). PoeRedux says so if it is missing
    - .NET 10.0 Runtime (included in self-contained build)

    """.ReplaceLineEndings("\n"));
Console.WriteLine($"ok   {tag} is the version of the app and has a changelog.");
return 0;

static int Fail(string reason)
{
    Console.Error.WriteLine("FAIL " + reason);
    return 1;
}

static string SourcePath([CallerFilePath] string path = "") => path;
