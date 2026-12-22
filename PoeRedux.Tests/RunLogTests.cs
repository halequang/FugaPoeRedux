using PoeRedux.Services;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>What a log says. The TL rules are in docs/product/requirements.md.</summary>
public sealed class RunLogTests : IDisposable
{
    private readonly string _before = RunLog.LogDirectory;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");

    public RunLogTests() => RunLog.LogDirectory = _folder.FullName;

    public void Dispose()
    {
        RunLog.LogDirectory = _before;
        _folder.Delete(true);
    }

    [Fact]
    public void The_first_line_names_the_version_of_the_app_and_of_Windows() // TL-1
    {
        RunLog.Start("apply", "PoE1").Dispose();

        var log = Assert.Single(_folder.GetFiles("*.log"));
        // The tests run as the app here, with the version in PoeRedux.Tests.csproj. The library has none and says 1.0.0.
        Assert.EndsWith($" PoE Redux v9.8.7, {Environment.OSVersion.VersionString}, apply, PoE1", File.ReadLines(log.FullName).First());
    }
}
