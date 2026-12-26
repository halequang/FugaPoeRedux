using PoeRedux.Services;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

// The standalone client keeps the whole game in Content.ggpk. The same tests must pass there, so each class below runs
// all tests of its base class again, on an archive.

public sealed class PatchRunnerTestsInGgpk : PatchRunnerTests, IDisposable
{
    public PatchRunnerTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class ReplacedFilesTestsInGgpk : ReplacedFilesTests, IDisposable
{
    public ReplacedFilesTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class InstallTestsInGgpk : InstallTests, IDisposable
{
    public InstallTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class LostBackupTestsInGgpk : LostBackupTests, IDisposable
{
    public LostBackupTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class DamagedBackupTestsInGgpk : DamagedBackupTests, IDisposable
{
    public DamagedBackupTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class UnknownBytesTestsInGgpk : UnknownBytesTests, IDisposable
{
    public UnknownBytesTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class RecentInstallsTestsInGgpk : RecentInstallsTests
{
    public RecentInstallsTestsInGgpk() => AsArchive = true;
    // Not in a Dispose of its own: xunit calls only DisposeAsync when a class has both.
    public override async ValueTask DisposeAsync()
    {
        try { await base.DisposeAsync(); }
        finally { AsArchive = false; }
    }
}

public sealed class WrongGameTestsInGgpk : WrongGameTests, IDisposable
{
    public WrongGameTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class PatchedElsewhereTestsInGgpk : PatchedElsewhereTests, IDisposable
{
    public PatchedElsewhereTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class RightAdviceTestsInGgpk : RightAdviceTests, IDisposable
{
    public RightAdviceTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class SecurityBlockTestsInGgpk : SecurityBlockTests, IDisposable
{
    public SecurityBlockTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class GameCheckTestsInGgpk : GameCheckTests, IDisposable
{
    public GameCheckTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class OneBadPatchTestsInGgpk : OneBadPatchTests, IDisposable
{
    public OneBadPatchTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class BackupCheckTestsInGgpk : BackupCheckTests, IDisposable
{
    public BackupCheckTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class FindBadPatchTestsInGgpk : FindBadPatchTests, IDisposable
{
    public FindBadPatchTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class NamedFileTestsInGgpk : NamedFileTests, IDisposable
{
    public NamedFileTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class CancelTestsInGgpk : CancelTests, IDisposable
{
    public CancelTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class LastAppliedTestsInGgpk : LastAppliedTests
{
    public LastAppliedTestsInGgpk() => AsArchive = true;
    public override void Dispose()
    {
        AsArchive = false;
        base.Dispose();
    }
}

/// <summary>What only an archive can get wrong.</summary>
public sealed class ArchiveTests : IDisposable
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot";

    public ArchiveTests() => AsArchive = true;
    public void Dispose() => AsArchive = false;

    // xunit then calls only DisposeAsync. What Dispose resets, such as AsArchive, stays set for the tests that come after.
    [Fact]
    public void No_test_class_has_two_kinds_of_dispose() =>
        Assert.Empty(typeof(ArchiveTests).Assembly.GetTypes()
            .Where(t => t.IsClass && typeof(IDisposable).IsAssignableFrom(t) && typeof(IAsyncDisposable).IsAssignableFrom(t)
                && t.GetMethods().Any(m => m.IsDefined(typeof(FactAttribute), true)))
            .Select(t => t.Name));

    [Fact]
    public void The_archive_stays_well_formed_and_does_not_keep_growing()
    {
        // Text that does not compress, so that a bundle left behind would show.
        var random = new Random(1);
        string Noise() => string.Concat(Enumerable.Range(0, 20_000).Select(_ => (char)random.Next(33, 126)));
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text(Noise()), [B] = Text(Noise()) });
        var original = (game.ReadText(A), game.ReadText(B));
        var sizes = new List<long>();

        for (var i = 0; i < 12; i++)
        {
            game.Apply(Append(new string('x', 1 + i * 50), A, B));
            game.Apply(Append("1", A));
            game.Restore();
            Assert.NotEmpty(TestArchive.Files(game.IndexPath)); // throws when the archive is broken
            sizes.Add(new FileInfo(game.IndexPath).Length);
        }

        Assert.Equal(original, (game.ReadText(A), game.ReadText(B)));
        TestContext.Current.TestOutputHelper?.WriteLine("sizes: " + string.Join(" ", sizes));
        Assert.True(sizes[^1] <= sizes[2] * 1.1, "The archive grows with each run: " + string.Join(" ", sizes));
    }

    [Fact]
    public void Other_files_in_the_archive_stay_as_they_are()
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [A] = Text("a"), [B] = Text("b") });
        var extra = Directory.CreateTempSubdirectory("poeredux-extra-");
        File.WriteAllText(Path.Combine(extra.FullName, "other.txt"), "not PoE Redux's");
        TestArchive.Pack(game.IndexPath, extra.FullName);
        extra.Delete(true);
        var before = game.Snapshot();

        game.Apply(Append("1", A));
        game.Restore();

        Assert.Equal(before["other.txt"], game.Snapshot()["other.txt"]);
        Assert.Equal(BackupStore.Hash(Text("a")), BackupStore.Hash(game.Read(A)!));
    }
}

public sealed class BackupRepairTestsInGgpk : BackupRepairTests, IDisposable
{
    public BackupRepairTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class BackupRepairUpdateTestsInGgpk : BackupRepairUpdateTests, IDisposable
{
    public BackupRepairUpdateTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class UndoneOnPurposeTestsInGgpk : UndoneOnPurposeTests, IDisposable
{
    public UndoneOnPurposeTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class LauncherLoopTestsInGgpk : LauncherLoopTests, IDisposable
{
    public LauncherLoopTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class RemovalTestsInGgpk : RemovalTests, IDisposable
{
    public RemovalTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class ReadOnlyTestsInGgpk : ReadOnlyTests, IDisposable
{
    public ReadOnlyTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class TryFirstTestsInGgpk : TryFirstTests, IDisposable
{
    public TryFirstTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}

public sealed class QuickApplyTestsInGgpk : QuickApplyTests
{
    public QuickApplyTestsInGgpk() => AsArchive = true;
    public override void Dispose()
    {
        AsArchive = false;
        base.Dispose();
    }
}

public sealed class ProfileBytesTestsInGgpk : ProfileBytesTests, IDisposable
{
    public ProfileBytesTestsInGgpk() => AsArchive = true;
    public void Dispose() => AsArchive = false;
}
