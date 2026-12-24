using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Patches;

/// <summary>A patch with parts that can each find nothing while the others work, such as the switches of Environment.</summary>
public interface IPatchParts
{
    PartReport Parts { get; }
}

/// <summary>
/// Which parts of a patch found nothing in the last run, so that a game update that broke one of them is seen (partial-result).
/// Only parts that were on are in it.
/// </summary>
public sealed class PartReport
{
    private IReadOnlyList<(string Id, string Name)> _parts = [];
    private readonly Dictionary<string, Phrase> _details = new(StringComparer.Ordinal);
    private bool _shown;

    /// <summary>What the parts found. Looks of a plan add to it from several threads.</summary>
    internal ChoiceSearch Search { get; private set; } = new([]);

    /// <summary>Starts a run with the parts that are on.</summary>
    public void Begin(IEnumerable<(string Id, string Name)> on)
    {
        _parts = [.. on];
        Search = new ChoiceSearch(_parts.Select(p => p.Id));
        _details.Clear();
        _shown = false;
    }

    internal void Found(string id) => Search.Add(id);

    /// <summary>Notes what a part that works did not do as set, for its panel.</summary>
    internal void Detail(string id, Phrase text) => _details[id] = text;

    /// <summary>Names of the parts that found nothing. Complete once the run is.</summary>
    public IReadOnlyList<string> Missing => [.. _parts.Where(p => !Search.Found(p.Id)).Select(p => p.Name)];

    /// <summary>What the panel says at a part, or null for nothing.</summary>
    public Phrase? NoteOf(string id) => !_shown || !Search.Chosen.Contains(id) ? null
        : !Search.Found(id) ? T("Found nothing in the last Apply.")
        : _details.GetValueOrDefault(id);

    /// <summary>A copy of what the last run found, for a run that must not change it (Try).</summary>
    public PartReport Copy()
    {
        var copy = new PartReport();
        copy.SetFrom(this);
        return copy;
    }

    /// <summary>Takes back what <paramref name="other"/> holds. A run gives its parts a new search, so the old one stays as it was.</summary>
    public void SetFrom(PartReport other)
    {
        _parts = other._parts;
        Search = other.Search;
        _details.Clear();
        foreach (var (id, text) in other._details)
            _details[id] = text;
        _shown = other._shown;
    }

    /// <summary>Forgets the last run.</summary>
    public void Clear() => Begin([]);

    /// <summary>Lets the panels show what a run found. Only for a run that succeeded; a patch that failed in it did not finish looking.</summary>
    public static void Show(IEnumerable<IPatch> patches, Services.PatchResult result)
    {
        foreach (var patch in patches)
        {
            if (patch is IPatchParts { Parts: var parts })
                parts._shown = result.Failed?.Any(f => f.Patch == patch) != true;
        }
    }
}
