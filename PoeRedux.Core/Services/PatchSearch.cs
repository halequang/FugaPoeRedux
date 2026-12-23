using System.Text.Json.Nodes;

namespace PoeRedux.Services;

/// <summary>What the game is tried with. The FB rules are in docs/product/requirements.md.</summary>
public enum SearchStep
{
    /// <summary>All patches, after the game files were verified (FB-1).</summary>
    Again,
    /// <summary>No patch at all (FB-2).</summary>
    Without,
    /// <summary>Half of the patches that are still suspected (FB-3).</summary>
    Half,
    /// <summary>Only the last suspect: a problem that needs two patches must not be blamed on one.</summary>
    Alone,
    /// <summary>All patches but the last suspect (FB-4).</summary>
    Others,
    /// <summary>The patch is known.</summary>
    Found,
}

/// <summary>How a search ended without a name.</summary>
public enum SearchEnd
{
    /// <summary>Verifying the game files and applying again was enough.</summary>
    Fixed,
    /// <summary>The problem is there without patches too.</summary>
    NotPatches,
    /// <summary>More than one patch is involved (FB-5).</summary>
    Several,
}

/// <summary>
/// Finds the patch that breaks the game by trying it with fewer and fewer patches. It only decides what to try next; the
/// player's choices are never changed by it (FB-6). It is saved with the settings, so it goes on after a restart (FB-7).
/// </summary>
public sealed class PatchSearch
{
    private readonly List<string> _chosen;
    private List<string> _patches;
    private List<string> _suspects;
    private bool _shownAlone;

    private PatchSearch(string install, List<string> chosen)
    {
        Install = install;
        _chosen = _patches = _suspects = chosen;
        Testing = chosen;
    }

    /// <param name="install">The game file.</param>
    /// <param name="chosen">Ids of the chosen patches that have something to do (FB-10).</param>
    public static PatchSearch Start(string install, IEnumerable<string> chosen) => new(Path.GetFullPath(install), [.. chosen]);

    public string Install { get; }

    public SearchStep Step { get; private set; }

    /// <summary>Counts every state of the game that is tried, from 1.</summary>
    public int Round { get; private set; } = 1;

    /// <summary>Ids of the patches that this round has in the game.</summary>
    public IReadOnlyList<string> Testing { get; private set; }

    /// <summary>Whether <see cref="Testing"/> is in the game, so that the player can answer.</summary>
    public bool InGame { get; private set; }

    public IReadOnlyList<string> Suspects => _suspects;

    /// <summary>Ids the search began with.</summary>
    public IReadOnlyList<string> Chosen => _chosen;

    /// <summary>The bundles of the game the search is about, as <see cref="InstallCheck.GameBundles"/>.</summary>
    public string? GameBundles { get; private set; }

    public bool IsFor(string install)
    {
        try { return string.Equals(Path.GetFullPath(install).Replace('\\', '/'), Install.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; } // no path yet
    }

    /// <summary>
    /// The round was written. Says whether the game has what is to be tried: a patch that failed now and worked in the
    /// first round would be cleared by mistake.
    /// </summary>
    /// <param name="inGame">Ids of the patches that changed something.</param>
    public bool Applied(IEnumerable<string> inGame, string? gameBundles)
    {
        var ids = inGame.ToHashSet(StringComparer.Ordinal);
        if (Step == SearchStep.Again)
        {
            // Patches that find nothing in this game cannot be the cause.
            _patches = _suspects = [.. _chosen.Where(ids.Contains)];
            Testing = _patches;
            GameBundles = gameBundles;
        }
        return InGame = Testing.All(ids.Contains);
    }

    /// <summary>What was in the game is not there any more, so the round has to be written again.</summary>
    public void Repeat() => InGame = false;

    /// <summary>Begins again, because the game is another one now (FB-9).</summary>
    public void Restart()
    {
        (Step, Round, InGame, _shownAlone, GameBundles) = (SearchStep.Again, 1, false, false, null);
        _patches = _suspects = _chosen;
        Testing = _chosen;
    }

    /// <summary>Takes the player's answer and chooses the next round, or returns how the search ended.</summary>
    /// <param name="there">Whether the problem is there with <see cref="Testing"/>.</param>
    public SearchEnd? Answer(bool there)
    {
        switch (Step)
        {
            case SearchStep.Again:
                if (!there)
                    return SearchEnd.Fixed;
                if (_patches.Count == 0)
                    return SearchEnd.NotPatches;
                Try(SearchStep.Without, []);
                return null;
            case SearchStep.Without when there:
                return SearchEnd.NotPatches;
            case SearchStep.Without:
                // The first round showed the problem with this patch and nothing else.
                _shownAlone = _patches.Count == 1;
                break;
            case SearchStep.Half when there:
                _suspects = [.. Testing];
                _shownAlone = _suspects.Count == 1;
                break;
            case SearchStep.Half:
                _suspects = [.. _suspects.Except(Testing)];
                break;
            case SearchStep.Alone when there:
                _shownAlone = true;
                break;
            case SearchStep.Alone:
                return SearchEnd.Several;
            case SearchStep.Others when there:
                return SearchEnd.Several;
            case SearchStep.Others:
                Step = SearchStep.Found;
                return null;
            default:
                return null;
        }

        if (_suspects.Count > 1)
            Try(SearchStep.Half, [.. _suspects.Take(_suspects.Count / 2)]);
        else if (!_shownAlone)
            Try(SearchStep.Alone, [.. _suspects]);
        else if (_patches.Count > 1)
            Try(SearchStep.Others, [.. _patches.Except(_suspects)]);
        else
            Step = SearchStep.Found;
        return null;
    }

    private void Try(SearchStep step, List<string> testing)
    {
        (Step, Testing, InGame) = (step, testing, false);
        Round++;
    }

    internal JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["install"] = Install,
            ["step"] = Step.ToString(),
            ["round"] = Round,
            ["inGame"] = InGame,
            ["alone"] = _shownAlone,
            ["chosen"] = List(_chosen),
            ["patches"] = List(_patches),
            ["suspects"] = List(_suspects),
            ["testing"] = List(Testing),
        };
        if (GameBundles is not null)
            json["game"] = GameBundles;
        return json;

        static JsonArray List(IEnumerable<string> ids) => new(ids.Select(i => (JsonNode?)i).ToArray());
    }

    /// <summary>The search saved by <see cref="ToJson"/>, or null when it is missing or invalid.</summary>
    internal static PatchSearch? FromJson(JsonNode? node)
    {
        if (node is not JsonObject json || Text(json["install"]) is not { Length: > 0 } install
            || !Enum.TryParse<SearchStep>(Text(json["step"]), out var step) || !Enum.IsDefined(step)
            || json["round"] is not JsonValue r || !r.TryGetValue<int>(out var round) || round < 1
            || List("chosen") is not { Count: > 0 } chosen || List("patches") is not { } patches
            || List("suspects") is not { } suspects || List("testing") is not { } testing
            || patches.Except(chosen).Any() || suspects.Except(patches).Any() || testing.Except(patches).Any()
            || (step > SearchStep.Without && suspects.Count == 0) || (step == SearchStep.Found && suspects.Count != 1))
            return null;
        return new PatchSearch(install, chosen)
        {
            Step = step, Round = round, InGame = Flag("inGame"), _shownAlone = Flag("alone"),
            _patches = patches, _suspects = suspects, Testing = testing, GameBundles = Text(json["game"]),
        };

        static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
        bool Flag(string name) => json[name] is JsonValue v && v.TryGetValue<bool>(out var flag) && flag;
        List<string>? List(string name) => json[name] is JsonArray a ? [.. a.Select(Text).OfType<string>()] : null;
    }
}
