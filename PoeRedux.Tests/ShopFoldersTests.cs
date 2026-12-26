using PoeRedux.Models;
using PoeRedux.Patches;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Which files Microtransactions empties on a generated install. The MW rules are in docs/product/parts.</summary>
public class ShopFoldersTests
{
    private const string Shop = "metadata/effects/microtransactions", Aura = Shop + "/aura/angel", Wings = Shop + "/wings";
    private static readonly string[] Types = [".epk", ".ao", ".pet", ".trl"];

    public static TheoryData<PoeGame> Games => [PoeGame.PoE1, PoeGame.PoE2];

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    // One file of each type that the patch changes, and two that it must leave alone.
    private static Dictionary<string, byte[]> Files(params string[] folders) => folders
        .SelectMany(f => Types.Concat([".ot", ".mat"]).Select(t => f + "/x" + t))
        .ToDictionary(p => p, p => Utf16(p.EndsWith(".ao", StringComparison.Ordinal) ? "client\r\n{\r\n\tParticleEffects\r\n\t{\r\n\t\ta = 1\r\n\t}\r\n}\r\n" : "1 " + p));

    private static T Patch<T>(PoeGame game) where T : IPatch => PatchCatalog.Create(game).OfType<T>().Single();

    /// <summary>The files that differ from <paramref name="before"/>.</summary>
    private static string[] Changed(TestGame game, Dictionary<string, byte[]> before) =>
        [.. before.Where(f => !f.Value.SequenceEqual(game.Read(f.Key)!)).Select(f => f.Key).Order(StringComparer.Ordinal)];

    /// <summary>The files in <paramref name="folders"/> that the patch changes when it is allowed to.</summary>
    private static string[] All(params string[] folders) =>
        [.. folders.SelectMany(f => Types.Select(t => f + "/x" + t)).Order(StringComparer.Ordinal)];

    [Theory, MemberData(nameof(Games))]
    public void Only_shop_effects_are_emptied(PoeGame which) // MW-1
    {
        // The last two only look like the shop folder.
        var files = Files(Shop, Aura, Wings, "metadata/effects/spells/nova", Shop + "_old", "metadata/items/microtransactions");
        using var game = new TestGame(files);

        game.Apply(Patch<Mtx>(which));

        Assert.Equal(All(Shop, Aura, Wings), Changed(game, files));
        foreach (var path in All(Aura))
            Assert.DoesNotContain("1", Encoding.Unicode.GetString(game.Read(path)!));
        // An object is more than its effects, so the rest of it stays.
        Assert.Contains("client", Encoding.Unicode.GetString(game.Read(Aura + "/x.ao")!));
        game.Restore();
        Assert.Empty(Changed(game, files));
    }

    [Theory, MemberData(nameof(Games))]
    public void Portals_waypoints_and_map_devices_stay(PoeGame which) // MW-2
    {
        string[] kept = [Shop + "/town_portals/red", Shop + "/waypoint", Shop + "/waypoint_new", Shop + "/hideout/mapdevice/a", Shop + "/misc/mapdevice"];
        // Beside a kept folder, and with its name in another place.
        string[] others = [Shop + "/hideout/fountain", Shop + "/misc", Shop + "/wings/waypoint"];
        var files = Files([.. kept, .. others]);
        using var game = new TestGame(files);

        game.Apply(Patch<Mtx>(which));

        Assert.Equal(All(others), Changed(game, files));
    }

    [Theory, MemberData(nameof(Games))]
    public void The_list_of_the_player_decides(PoeGame which) // MW-3
    {
        var files = Files(Aura, Wings, Shop + "/waypoint");
        using var game = new TestGame(files);
        var mtx = Patch<Mtx>(which);
        mtx.Kept.Add(Aura);
        mtx.Kept.Add(Wings + "/x.pet");
        mtx.Kept.Remove(Shop + "/waypoint");

        game.Apply(mtx);
        Assert.Equal(All(Wings, Shop + "/waypoint").Except([Wings + "/x.pet"]), Changed(game, files));

        // Changed later: what is kept now gets its original back, and what is not kept any more is emptied.
        mtx.ResetSettings();
        game.Apply(mtx);
        Assert.Equal(All(Aura, Wings), Changed(game, files));
    }

    [Theory, MemberData(nameof(Games))]
    public void Other_patches_leave_a_kept_shop_folder_alone(PoeGame which) // MW-4
    {
        const string Boss = "metadata/effects/test_boss";
        var files = Files(Aura, Wings, Shop + "/waypoint", Boss);
        using var game = new TestGame(files);
        var mtx = Patch<Mtx>(which);
        mtx.Kept.Add(Aura);

        game.Apply(Patch<Effects>(which), Patch<Particles>(which), mtx);

        Assert.Equal(All(Wings, Boss), Changed(game, files));
    }
}
