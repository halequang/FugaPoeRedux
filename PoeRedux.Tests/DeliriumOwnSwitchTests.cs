using PoeRedux.Models;
using PoeRedux.Patches;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Only the Delirium switch decides about the fog. The DO rules are in docs/product/requirements.md.</summary>
public class DeliriumOwnSwitchTests
{
    private const string OtherObject = "metadata/effects/test/x.ao", OtherEmitter = "metadata/effects/test/x.pet";

    // Written out here, so that a path lost from Delirium.cs fails a test.
    private static readonly string[] Fog =
    [
        "metadata/effects/environment/league_affliction/fogattachment.ao",
        "metadata/effects/environment/league_affliction/fogattachment_debug.ao",
        "metadata/effects/environment/league_affliction/ashes.ao",
        "metadata/effects/weather_attachments/league_delirium/guidingfog.ao",
        "metadata/effects/spells/monsters_effects/league_delirium/fog_origin.ao",
        "metadata/effects/spells/monsters_effects/league_delirium/fog_origin/fx/fog_start_01/line.pet",
    ];

    // Has blocks that only Delirium empties (SoundEvents, the attached objects) and blocks that only Effects does (DecalEvents).
    private const string Object = """
        AttachedAnimatedObject
        {
            attached_object = "a"
        }
        client
        {
            AnimatedRender { a = 1 }
            FixedMesh { a = 1 }
            ParticleEffects { a = 1 }
            WindEvents { a = 1 }
            DecalEvents { a = 1 }
            Lights { a = 1 }
            SoundEvents { a = 1 }
        }
        """;

    private static Dictionary<string, byte[]> Files() => Fog.Append(OtherObject).Append(OtherEmitter).ToDictionary(p => p,
        p => (byte[])[0xFF, 0xFE, .. Encoding.Unicode.GetBytes(p.EndsWith(".ao", StringComparison.Ordinal) ? Object : "1 particle")]);

    private static IPatch[] Patches(PoeGame game, params string[] ids) =>
        [.. PatchCatalog.Create(game).Where(p => ids.Contains(p.Id))];

    private static Dictionary<string, byte[]?> FogOf(TestGame game) => Fog.ToDictionary(p => p, game.Read);

    private static void AssertFogIsOriginal(TestGame game)
    {
        var original = Files();
        Assert.All(FogOf(game), f => Assert.Equal(original[f.Key], f.Value));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Effects_and_particles_leave_the_fog(PoeGame which) // DO-1
    {
        using var game = new TestGame(Files());

        game.Apply(Patches(which, "effects", "particles"));

        AssertFogIsOriginal(game);
        Assert.All([OtherObject, OtherEmitter], p => Assert.NotEqual(Files()[p], game.Read(p)));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void They_leave_it_with_nothing_kept(PoeGame which) // DO-1
    {
        using var game = new TestGame(Files());
        var patches = Patches(which, "effects", "particles");
        foreach (var patch in patches.Cast<FolderSweepPatch>())
            patch.Kept.Clear();

        game.Apply(patches);

        AssertFogIsOriginal(game);
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void The_fog_is_the_same_with_and_without_the_others(PoeGame which) // DO-3
    {
        using var game = new TestGame(Files());
        game.Apply(Patches(which, "delirium"));
        var alone = FogOf(game);
        Assert.All(alone, f => Assert.NotEqual(Files()[f.Key], f.Value));

        game.Apply(Patches(which, "effects", "particles", "delirium"));

        Assert.Equal(alone, FogOf(game));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Applying_again_gives_back_what_an_older_version_stripped(PoeGame which) // DO-1
    {
        using var game = new TestGame(Files());
        game.Apply(Patches(which, "effects").Append(new OldEffects()).ToArray());
        Assert.All(Fog.Where(p => p.EndsWith(".ao", StringComparison.Ordinal)), p => Assert.NotEqual(Files()[p], game.Read(p)));

        game.Apply(Patches(which, "effects"));

        AssertFogIsOriginal(game);
        Assert.NotEqual(Files()[OtherObject], game.Read(OtherObject));
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public void Black_screen_still_changes_the_fog(PoeGame which) // DO-4
    {
        using var game = new TestGame(Files());

        game.Apply(Patches(which, "black-screen"));

        Assert.All(FogOf(game), f => Assert.NotEqual(Files()[f.Key], f.Value));
    }

    /// <summary>What Effects did to the fog objects up to 1.2.4.</summary>
    private sealed class OldEffects : IPatch
    {
        public string Id => "old-effects";
        public string Name => Id;
        public string Description => Id;

        public void Collect(LibBundle3.Nodes.DirectoryNode root, PatchPlan plan)
        {
            foreach (var path in Fog.Where(p => p.EndsWith(".ao", StringComparison.Ordinal)))
                plan.Add(Helpers.GameTree.FindFile(root, path)!, Effects.CleanObject);
        }
    }
}

public sealed class DeliriumOwnSwitchTestsInGgpk : DeliriumOwnSwitchTests, IDisposable
{
    public DeliriumOwnSwitchTestsInGgpk() => TestGame.AsArchive = true;
    public void Dispose() => TestGame.AsArchive = false;
}
