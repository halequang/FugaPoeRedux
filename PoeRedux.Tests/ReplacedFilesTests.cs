using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Finding out, without unpacking files, that the game replaced patched ones.</summary>
public class ReplacedFilesTests
{
    private const string A = "metadata/a.ot";
    private const string B = "metadata/b.ot";
    private static readonly ObjectPatch Marker = new("Metadata/PoeRedux/TestMarker", "marker");

    private static Dictionary<string, byte[]> Files(string a = "a") => new() { [A] = Text(a), [B] = Text("b") };

    [Fact]
    public void Nothing_is_replaced_before_or_after_our_own_changes()
    {
        using var game = new TestGame(Files());
        Assert.Equal(0, game.CountReplaced());

        game.Apply(Append("1", A, B), Marker);
        Assert.Equal(0, game.CountReplaced());

        game.Apply(Append("2", A)); // B and the object go back
        Assert.Equal(0, game.CountReplaced());

        game.Restore();
        Assert.Equal(0, game.CountReplaced());
    }

    [Theory]
    [InlineData("new a")] // an update
    [InlineData("a")] // Verify integrity of game files
    public void Files_the_game_put_back_count_until_the_next_apply(string a)
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B), Marker);

        game.Install(Files(a));
        Assert.Equal(3, game.CountReplaced());

        game.Apply(Append("1", A));
        Assert.Equal(0, game.CountReplaced());
    }

    [Fact]
    public void A_file_the_game_removed_does_not_count()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A, B));

        game.Install(new Dictionary<string, byte[]> { [A] = Text("a") });
        Assert.Equal(1, game.CountReplaced());

        // No patch can bring B back, so the notice must not stay forever.
        game.Apply(Append("1", A));
        Assert.Equal(0, game.CountReplaced());
    }

    [Fact]
    public void Files_patched_before_1_2_3_do_not_count()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        // Older versions wrote through LibBundle3, which puts files in LibGGPK3/.
        using (var archive = game.IndexPath.EndsWith(".ggpk", StringComparison.Ordinal) ? new LibBundledGGPK3.BundledGGPK(game.IndexPath, false) : null)
        using (var index = archive?.Index ?? new LibBundle3.Index(game.IndexPath, false))
        {
            Assert.True(index.TryGetFile(A, out var file));
            file.Write(Text("a1"));
            index.Save();
            Assert.StartsWith("LibGGPK3/", file.BundleRecord.Path);
        }

        Assert.Equal(0, game.CountReplaced());
    }

    [Fact]
    public void The_check_works_while_the_game_has_its_files_open_and_changes_nothing()
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        game.Install(Files("new a"));
        var before = game.Snapshot();

        using (new FileStream(game.IndexPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert.Equal(1, game.CountReplaced());

        Assert.Equal(before, game.Snapshot());
    }
}
