using PoeRedux.Patches;
using PoeRedux.Patches.Black;
using System.Text;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Bodies vanish, and whoever returns is drawn. The CB rules are in docs/product/requirements.md.</summary>
public class CorpseTests
{
    private const string Monster = "metadata/monsters/monster.ot";

    // The blocks as each game writes them, with a Life inside client that is not the monster's own.
    private static string File(string life) => "version 3\r\n\r\n" + life
        + "\r\n\r\nActor\r\n{\r\n\tbasic_action = \"Move\"\r\n}\r\n\r\nclient\r\n{\r\n\tLife\r\n\t{\r\n\t}\r\n}\r\n";

    public static TheoryData<string> Lives => ["Life\r\n{\r\n}", "Life {}"];

    private static string Patched(IPatch patch, string life)
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { [Monster] = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(File(life))] });
        game.Apply(patch);
        return Encoding.Unicode.GetString(game.Read(Monster)!).TrimStart('\uFEFF');
    }

    [Theory, MemberData(nameof(Lives))]
    public void Every_return_is_drawn_and_bodies_vanish(string life) // CB-1, CB-2
    {
        var text = Patched(new Corpse(), life);

        Assert.Equal(File("Life\r\n{\r\n"
            + "\ton_spawned_dead = {RemoveEffects(); DisableRendering();}\r\n"
            + "\ton_death = {Delay( 1.0, { DisableRendering(); } );}\r\n"
            + "\ton_revive = {EnableRendering(); Delay( 1.0, { EnableRendering(); } );}\r\n}")
            .Replace("\"Move\"\r\n", "\"Move\"\r\n\ton_start_Revive = {RemoveEffects(); EnableRendering();}\r\n"), text);
    }

    [Theory, MemberData(nameof(Lives))]
    public void Black_Screen_draws_every_return_too(string life) // CB-4
    {
        var text = Patched(new NoCorpse(), life);

        Assert.Contains("\ton_death = { DisableRendering(); }\r\n\ton_revive = { EnableRendering(); }\r\n}", text);
        Assert.Contains("on_start_Revive = {RemoveEffects(); EnableRendering();}", text);
    }

    [Fact]
    public void Without_a_place_for_the_return_no_body_is_hidden()
    {
        Assert.Null(Corpse.Edit("Life {}\r\n", Corpse.OnDeath, Corpse.OnRevive));
        Assert.Null(Corpse.Edit("Life\r\n{\r\n\tnew = 1\r\n}\r\nActor\r\n{\r\n\ta = 1\r\n}\r\n", Corpse.OnDeath, Corpse.OnRevive));
    }
}
