using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Counting the particles that kept effects lose. The CK rules are in docs/product/parts.</summary>
public class KeptPartsTests
{
    // Kept by Effects in both games, and not by Particles.
    private const string Quest = "metadata/effects/quest", Hidden = "metadata/particles/quest_fire";

    private static byte[] Utf16(string text) => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

    private static Dictionary<string, byte[]> Files(params (string Path, string Text)[] files) => files.ToDictionary(f => f.Path, f => Utf16(f.Text));

    private static GameCheckReport Check(TestGame game) => GameCheck.Run(game.IndexPath, _ => [new Effects(), new Particles()]);

    private static Dictionary<string, byte[]> Example() => Files(
        ("data/stats.datc64", "table"),
        (Quest + "/altar.epk", "version 1\r\n\"Metadata/Particles/Quest_Fire/flame.pet\" 0 1\r\n\"Metadata/Effects/Quest/own.pet\"\r\n\"Metadata/Particles/gone.pet\""),
        (Quest + "/statue.ao", "client\r\n{\r\n\tParticleEffects\r\n\t{\r\n\t\tcontinuous_effect = \"bone Metadata/Particles/other.txt\"\r\n\t\tx = \"Metadata\\Particles\\Quest_Fire\\smoke.trl\"\r\n\t}\r\n\tEffectPack\r\n\t{\r\n\t\tpack = \"Metadata/Effects/shared/glow.epk\"\r\n\t}\r\n}\r\n"),
        (Quest + "/plain.epk", "nothing"),
        (Quest + "/own.pet", "1"),
        // Not kept, but used by the statue: it names one more file, and the statue again.
        ("metadata/effects/shared/glow.epk", "\"Metadata/Particles/Shared/glow.pet\" \"Metadata/Effects/Quest/statue.ao\""),
        // Not kept and not used by a kept one.
        ("metadata/effects/other/x.epk", "\"Metadata/Particles/Other/x.pet\""),
        // Kept by both.
        ("metadata/npc/a.ao", "\"Metadata/NPC/a.pet\""),
        ("metadata/npc/a.pet", "1"),
        (Hidden + "/flame.pet", "1"), (Hidden + "/smoke.trl", "1"), ("metadata/particles/shared/glow.pet", "1"), ("metadata/particles/other/x.pet", "1"));

    [Fact]
    public void It_counts_what_kept_effects_lose() // CK-1, CK-2, CK-3
    {
        using var game = new TestGame(Example());

        var kept = Check(game).Kept!;

        // own.pet too: Effects keeps the quest folder and Particles does not.
        Assert.Equal((2, 3, 4), (kept.Users, kept.Files, kept.FilesWithParts));
        Assert.Equal((5, 1, 0), (kept.Swept, kept.Unknown, kept.Unchecked));
        var folders = Assert.Single(kept.Folders);
        Assert.Equal(Quest, folders.Key);
        Assert.Equal([(Hidden, 2), (Quest, 1)], folders.Value.Select(f => (f.Key, f.Value)));
    }

    [Fact]
    public void The_report_says_it() // CK-4
    {
        using var game = new TestGame(Example());
        var report = Check(game);
        var lines = report.Lines().ToList();

        Assert.Contains("2 kept effects use 3 particle files that Particles hides, of 5. With the effects that they use, 4.", lines);
        Assert.Contains("  They also name 1 file that the game does not have.", lines);
        Assert.Contains($"  {Quest}: 3", lines);
        Assert.Contains($"    {Hidden}: 2", lines);
        Assert.Equal("Nothing changed since the saved run.", report.Lines(report.ToJson()).Single(l => l.Contains("since the saved run")));

        // Numbers from before this was counted say nothing about it.
        var older = report.ToJson();
        older.Remove("keptParts");
        Assert.DoesNotContain(report.Lines(older), l => l.Contains("kept effects: "));
        var other = report.ToJson();
        other["keptParts"] = "before";
        Assert.Contains(report.Lines(other), l => l.StartsWith("  kept effects: before -> 2 kept", StringComparison.Ordinal));
        Assert.Equal(["a: 5", "  x: 3", "  and 1 more", "and 1 more"], new KeptParts(0, 0, 0, 0, 0, 0,
            new Dictionary<string, IReadOnlyDictionary<string, int>> { ["b"] = new Dictionary<string, int> { ["z"] = 1 }, ["a"] = new Dictionary<string, int> { ["x"] = 3, ["y"] = 2 } }).Lines(1, 1));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void A_patched_game_is_read_from_its_originals(bool hasBackup) // CK-5
    {
        using var game = new TestGame(Example());
        var before = Check(game).Kept!.Numbers;
        var effects = new Effects();
        effects.Kept.Clear();
        game.Apply(effects, new Particles()); // the packs are empty now
        if (!hasBackup)
            BackupStore.BackupDirectory += " of another account";

        var kept = Check(game).Kept!;

        if (hasBackup)
            Assert.Equal((before, 0), (kept.Numbers, kept.Unchecked));
        else
            Assert.True(kept.Unchecked > 0);
    }

    [Theory]
    [InlineData("\"Metadata/A b/It's.pet\"", "metadata/a b/it's.pet")]
    [InlineData("x = Metadata/A/b.trl;", "metadata/a/b.trl")]
    [InlineData("on_start AddEffectPack( Metadata/A/b.epk, 3 )", "metadata/a/b.epk")]
    [InlineData("\"Metadata/A/b.pet\" \"Metadata/A/c.ao\"", "metadata/a/b.pet", "metadata/a/c.ao")]
    [InlineData("\"Metadata/A/b.aoc\" Metadata/A/b.petx \"Metadata/A/b.ot\"")]
    public void Names_are_found_in_the_text(string text, params string[] expected) // CK-1
    {
        Assert.Equal(expected, KeptParts.Named(text).Order(StringComparer.Ordinal));
    }
}
