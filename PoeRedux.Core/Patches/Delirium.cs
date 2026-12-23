using LibBundle3.Nodes;
using PoeRedux.Helpers;

namespace PoeRedux.Patches;

public class Delirium : IPatch
{
    public string Id => "delirium";
    public string Name => "Delirium";
    public string Description => "No Delirium fog or ash";

    private const string Environment = "metadata/effects/environment/league_affliction/";
    private const string Weather = "metadata/effects/weather_attachments/league_delirium/";
    private const string Spells = "metadata/effects/spells/monsters_effects/league_delirium/";

    private static readonly HashSet<string> Fog = ["AnimatedRender", "FixedMesh", "Lights", "SoundEvents"];
    private static readonly HashSet<string> Ash = ["ParticleEffects", "WindEvents", "Lights", "SoundEvents"];
    private static readonly HashSet<string> Emitter = ["ParticleEffects"];

    private static readonly FileTransform EmptyFog = Utf16.Edit(Edit);

    // Every file of the fog and ash, with what is done to it. The only place that names them.
    private static readonly (string Path, FileTransform Transform)[] Changes =
    [
        (Environment + "fogattachment.ao", EmptyFog),
        (Environment + "fogattachment_debug.ao", EmptyFog),
        (Environment + "ashes.ao", Utf16.Edit(text => AoFile.EmptyClientBlocks(text, Ash))),
        // Keep the wind_stream_01 attachment that draws the directional ribbons.
        (Weather + "guidingfog.ao", Utf16.Edit(text => AoFile.EmptyClientBlocks(text, Fog))),
        (Spells + "fog_origin.ao", Utf16.Edit(text => AoFile.EmptyClientBlocks(text, Emitter))),
        (Spells + "fog_origin/fx/fog_start_01/line.pet", Particles.Blank),
    ];

    /// <summary>The files that only this patch changes. Effects and Particles leave them out, so that its switch decides about the fog.</summary>
    internal static IReadOnlyList<string> Files { get; } = [.. Changes.Select(c => c.Path)];

    public void Collect(DirectoryNode root, PatchPlan plan)
    {
        foreach (var (path, transform) in Changes)
        {
            if (GameTree.FindFile(root, path) is { } file)
                plan.Add(file, transform);
        }
    }

    internal static string? Edit(string data)
    {
        // The regular fog spawns ashes outside the client block.
        var detached = AoFile.EmptyTopLevelBlock(data, "AttachedAnimatedObject");
        var result = AoFile.EmptyClientBlocks(detached, Fog);
        return result == data ? null : result;
    }
}
