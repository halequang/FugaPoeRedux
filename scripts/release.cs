#:property PublishAot=false

// Release check: dotnet run scripts/release.cs -- v1.2.5 notes.md
//                dotnet run scripts/release.cs -- --collect 1.2.5
// The second one moves the changes of docs/changes into a section of CHANGELOG.md. Do it before the first.
// The first stops when the tag is not the version of the app, CHANGELOG.md has no text for it, or a change was not collected. Otherwise writes the
// text of the release. The release workflow runs it; before a tag, run it by hand. It publishes nothing.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

if (args.Length != 2)
    return Fail("Usage: dotnet run scripts/release.cs -- <tag> <file for the text>, or -- --collect <version>");

var (tag, output) = (args[0], args[1]);
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, ".."));
var changelog = Path.Combine(root, "CHANGELOG.md");
var waiting = Directory.GetFiles(Path.Combine(root, "docs/changes"), "*.md")
    .Where(f => Path.GetFileName(f) != "README.md").Order(StringComparer.Ordinal).ToList();

if (args[0] == "--collect")
    return Collect(args[1]);

if (!Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"))
    return Fail($"The tag {tag} is not like v1.2.5.");

const string project = "PoeRedux.Shell/PoeRedux.Shell.csproj";
var version = XDocument.Load(Path.Combine(root, project)).Descendants("Version").Single().Value.Trim();
if (tag != "v" + version)
    return Fail($"The tag is {tag}, but Version in {project} is {version}.");

if (waiting.Count > 0)
    return Fail($"docs/changes still has {waiting.Count} change(s). Run: dotnet run scripts/release.cs -- --collect {version}");

var lines = File.ReadAllLines(changelog);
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

int Collect(string number)
{
    if (!Regex.IsMatch(number, @"\A[0-9]+\.[0-9]+\.[0-9]+\z"))
        return Fail($"The version {number} is not like 1.2.5.");
    if (waiting.Count == 0)
        return Fail("docs/changes has no changes.");
    var text = File.ReadAllText(changelog).ReplaceLineEndings("\n");
    if (text.Split('\n').Contains("## " + number))
        return Fail($"CHANGELOG.md already has a section \"## {number}\".");
    var first = text.IndexOf("\n## ", StringComparison.Ordinal);
    if (first < 0)
        return Fail("CHANGELOG.md has no section of an earlier version.");
    var section = $"\n## {number}\n\n{string.Join('\n', waiting.Select(f => File.ReadAllText(f).Trim()))}\n";
    File.WriteAllText(changelog, text.Insert(first, section));
    foreach (var file in waiting) // only once the text is in the changelog
        File.Delete(file);
    Console.WriteLine($"ok   {waiting.Count} change(s) are in CHANGELOG.md under \"## {number}\".");
    return 0;
}

static int Fail(string reason)
{
    Console.Error.WriteLine("FAIL " + reason);
    return 1;
}

static string SourcePath([CallerFilePath] string path = "") => path;
