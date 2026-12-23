using PoeRedux.Services;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Which patches are tried next, without a game. The FB rules are in docs/product/requirements.md.</summary>
public class PatchSearchTests
{
    private static string[] Ids(int count) => [.. Enumerable.Range(1, count).Select(i => "p" + i)];

    /// <summary>Plays the search with a game that has the problem when <paramref name="broken"/> says so.</summary>
    private static (SearchEnd? End, string? Named, int Halves, int Rounds) Play(string[] chosen, Func<HashSet<string>, bool> broken, Func<PatchSearch, PatchSearch>? between = null)
    {
        var search = PatchSearch.Start("game", chosen);
        var halves = 0;
        for (var round = 1; round < 50; round++)
        {
            Assert.Equal(round, search.Round);
            if (search.Step == SearchStep.Half)
                halves++;
            Assert.True(search.Applied(search.Testing.ToList(), "v1"));
            if (between is not null)
                search = between(search);
            if (search.Answer(broken([.. search.Testing])) is { } end)
                return (end, null, halves, round);
            if (search.Step == SearchStep.Found)
                return (null, search.Suspects.Single(), halves, round);
        }
        throw new InvalidOperationException("The search does not end.");
    }

    public static TheoryData<int> Places => [.. Enumerable.Range(1, 18)];

    [Theory, MemberData(nameof(Places))]
    public void One_bad_patch_of_18_is_named(int place) // FB-3, FB-4
    {
        var (end, named, halves, _) = Play(Ids(18), game => game.Contains("p" + place));
        Assert.Equal((null, "p" + place), (end, named));
        Assert.InRange(halves, 1, 5);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Few_patches_work_too(int count)
    {
        foreach (var bad in Ids(count))
            Assert.Equal(bad, Play(Ids(count), game => game.Contains(bad)).Named);
    }

    [Fact]
    public void Two_that_only_break_together_are_never_named() // FB-5
    {
        foreach (var a in Ids(7))
        {
            foreach (var b in Ids(7).Where(b => b != a))
                Assert.Equal((SearchEnd.Several, null), Play(Ids(7), game => game.Contains(a) && game.Contains(b)) is var r ? (r.End, r.Named) : default);
        }
    }

    [Fact]
    public void Two_that_break_alone_are_never_named() // FB-5
    {
        foreach (var a in Ids(7))
        {
            foreach (var b in Ids(7).Where(b => b != a))
                Assert.Equal(SearchEnd.Several, Play(Ids(7), game => game.Contains(a) || game.Contains(b)).End);
        }
    }

    [Fact]
    public void Verified_files_may_be_enough() => // FB-1
        Assert.Equal((SearchEnd.Fixed, null, 0, 1), Play(Ids(18), _ => false));

    [Fact]
    public void A_problem_without_patches_is_not_ours() => // FB-2
        Assert.Equal((SearchEnd.NotPatches, null, 0, 2), Play(Ids(18), _ => true));

    [Fact]
    public void It_goes_on_from_the_settings_file() // FB-7
    {
        var (_, named, _, _) = Play(Ids(18), game => game.Contains("p7"),
            search => PatchSearch.FromJson(JsonNode.Parse(search.ToJson().ToJsonString()))!);
        Assert.Equal("p7", named);
    }

    [Fact]
    public void A_patch_that_finds_nothing_is_no_suspect()
    {
        var search = PatchSearch.Start("game", Ids(4));
        Assert.True(search.Applied(["p1", "p3"], "v1"));
        Assert.Equal(["p1", "p3"], search.Suspects);
    }

    [Fact]
    public void A_patch_that_fails_later_is_not_cleared()
    {
        var search = PatchSearch.Start("game", Ids(4));
        search.Applied(Ids(4), "v1");
        search.Answer(true);
        search.Applied([], "v1");
        search.Answer(false);
        Assert.Equal(["p1", "p2"], search.Testing);
        Assert.False(search.Applied(["p1"], "v1"));
        Assert.False(search.InGame);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"install":"g","step":"Half","round":3,"chosen":["a"],"patches":["a"],"suspects":[],"testing":[]}""")]
    [InlineData("""{"install":"g","step":"Half","round":3,"chosen":["a"],"patches":["b"],"suspects":["b"],"testing":["b"]}""")]
    [InlineData("""{"install":"g","step":"17","round":3,"chosen":["a"],"patches":["a"],"suspects":["a"],"testing":["a"]}""")]
    [InlineData("""{"install":"g","step":"Found","round":"x","chosen":["a"],"patches":["a"],"suspects":["a"],"testing":["a"]}""")]
    [InlineData("""{"install":7,"step":"Again","round":1,"chosen":[1],"patches":[],"suspects":[],"testing":[]}""")]
    [InlineData("""[1]""")]
    public void A_damaged_search_is_none(string json) => Assert.Null(PatchSearch.FromJson(JsonNode.Parse(json)));
}
