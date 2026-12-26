using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.ViewModels;
using System.Buffers.Binary;
using System.Text;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>Selected uniques the game does not have. The MU rules are in docs/product/parts.</summary>
public sealed class MissingUniquesTests
{
    private const string Other = "metadata/a.ot", World = "metadata/miscellaneousobjects/worlditem.ot";

    // Headhunter and Mageblood each have their own look. Twin A and Twin B share one, and Old Art has only alternate art.
    internal static Dictionary<string, byte[]> Files(bool withMageblood = true, string? magebloodModel = null)
    {
        string[] names = ["Headhunter", withMageblood ? "Mageblood" : "Renamed", "Twin A", "Twin B", "Old Art"];
        int[] looks = [0, 1, 2, 2, 0];
        var model = "Metadata/Items/Belt.ao";
        return new()
        {
            [Other] = Text("a"),
            [World] = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("version 2\r\nWorldItem { }\r\nlabel_position\r\n")],
            [model.ToLowerInvariant()] = Text("model"),
            ["data/words.datc64"] = Table(64, names.Select(n => new Row().String(4, n))),
            ["data/uniquestashlayout.datc64"] = Table(83, names.Select((n, i) => new Row().Key(0, i).Key(16, looks[i]).Flag(82, n == "Old Art"))),
            ["data/itemvisualidentity.datc64"] = Table(620, Enumerable.Range(0, 3).Select(i => new Row().String(16, i == 1 && magebloodModel is not null ? magebloodModel : model))),
            ["data/minimapicons.datc64"] = Table(8, [new Row().String(0, "QuestObject")]),
            ["data/clientstrings.datc64"] = Table(52, [new Row().String(0, "Key").String(8, "Text")]),
            ["data/clientstrings2.datc64"] = Table(52, [new Row().String(0, "Key2").String(8, "Text")]),
        };
    }

    private static UniqueItems Select(params string[] names)
    {
        var patch = new UniqueItems(PoeGame.PoE1);
        patch.Selected.UnionWith(names);
        return patch;
    }

    [Fact]
    public void A_missing_unique_does_not_stop_the_others() // MU-3, MU-4
    {
        using var game = new TestGame(Files());
        var uniques = Select("Headhunter", "Gone");
        IPatch[] patches = [uniques, Append("1", Other)];

        var result = game.Apply(patches);

        Assert.Equal("a1", game.ReadText(Other));
        Assert.Contains("// PoE Redux: unique items", Encoding.Unicode.GetString(game.Read(World)!));
        var notice = MainWindowViewModel.AppliedNotice(patches, result);
        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.StartsWith("Applied 2 patches, ", notice.Text);
        Assert.EndsWith(". 1 selected unique is not available in this game version: Gone", notice.Text);
        Assert.Equal(["Gone", "Headhunter"], uniques.Selected.Order());
    }

    [Fact]
    public void Only_missing_uniques_are_not_a_wrong_game() // MU-3
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [Select("E", "D", "C", "B", "A"), Append("1", Other)];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal("a1", game.ReadText(Other));
        Assert.Equal("Applied 1 of 2 patches, 1 file changed. 5 selected uniques are not available in this game version: A, B, C and 2 more", notice.Text);
        Assert.Equal(NoticeKind.Warning, notice.Kind);
    }

    [Fact]
    public void A_patch_that_finds_nothing_still_says_so()
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [Select("Gone"), Append("1", "metadata/none.ot")];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal("Applied 0 of 2 patches, 0 files changed. Nothing found for append1: wrong game or outdated PoE Redux"
            + ". 1 selected unique is not available in this game version: Gone", notice.Text);
    }

    [Fact]
    public void A_name_with_only_alternate_art_is_left_out_silently() // MU-5
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [Select("Headhunter", "Old Art")];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal(NoticeKind.Success, notice.Kind);
    }

    [Fact]
    public void A_unique_without_its_own_look_counts_as_missing()
    {
        using var game = new TestGame(Files());
        var uniques = Select("Headhunter", "Twin A");

        game.Apply(uniques);

        Assert.Equal(["Twin A"], uniques.Missing);
    }

    [Fact]
    public void An_item_that_comes_back_is_marked_again() // MU-4
    {
        using var game = new TestGame(Files(withMageblood: false));
        var uniques = Select("Mageblood");
        game.Apply(uniques);
        Assert.Equal(["Mageblood"], uniques.Missing);

        game.Install(Files());
        game.Apply(uniques);

        Assert.Empty(uniques.Missing);
        Assert.Contains("// PoE Redux: unique items", Encoding.Unicode.GetString(game.Read(World)!));
    }

    [Fact]
    public async Task The_list_shows_missing_items_first_and_removes_them() // MU-1, MU-2
    {
        using var game = new TestGame(Files());
        var uniques = Select("Mageblood", "Zzz", "Gone", "Old Art");
        var list = new UniqueItemsViewModel(uniques, new IconCatalog(PoeGame.PoE1));

        await list.LoadAsync(game.IndexPath);

        Assert.Null(list.CatalogNote);
        Assert.Equal(["Gone (not available in this game version)", "Zzz (not available in this game version)", "Headhunter", "Mageblood"],
            list.Choices.Select(c => c.Name));
        Assert.Equal("2 selected uniques are not available", list.MissingText);

        list.Choices.First().IsOn = false; // like any other item, and it can be turned on again
        Assert.Equal("1 selected unique is not available", list.MissingText);
        Assert.Equal(4, list.Choices.Count());

        list.RemoveMissingCommand.Execute(null);
        Assert.Null(list.MissingText);
        Assert.Equal(["Headhunter", "Mageblood"], list.Choices.Select(c => c.Name));
        Assert.Equal(["Mageblood", "Old Art"], uniques.Selected.Order());
    }

    [Fact]
    public async Task The_list_follows_a_game_update() // the panel is opened again while the app stays open
    {
        using var game = new TestGame(Files());
        var list = new UniqueItemsViewModel(Select("Mageblood"), new IconCatalog(PoeGame.PoE1));
        await list.LoadAsync(game.IndexPath);
        Assert.Null(list.MissingText);
        var seen = new List<int>(); // the old items stay until the new ones are read (OO-5)
        list.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(list.Choices)) seen.Add(list.Choices.Count()); };

        game.Install(Files(withMageblood: false));
        File.SetLastWriteTimeUtc(game.IndexPath, DateTime.UtcNow.AddMinutes(1));
        await list.LoadAsync(game.IndexPath);

        Assert.NotEmpty(seen);
        Assert.DoesNotContain(0, seen);
        Assert.Equal("1 selected unique is not available", list.MissingText);
    }

    [Fact]
    public async Task A_unique_whose_model_is_not_in_the_game_does_not_stop_Apply() // MU-6
    {
        using var game = new TestGame(Files(magebloodModel: "Metadata/Items/Gone.ao"));
        var uniques = Select("Headhunter", "Mageblood");
        IPatch[] patches = [uniques, Append("1", Other)];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal("a1", game.ReadText(Other));
        Assert.Contains("// PoE Redux: unique items", Encoding.Unicode.GetString(game.Read(World)!));
        Assert.EndsWith(". 1 selected unique is not available in this game version: Mageblood", notice.Text);

        // The panel says the same, also while the game is patched.
        var list = new UniqueItemsViewModel(uniques, new IconCatalog(PoeGame.PoE1));
        await list.LoadAsync(game.IndexPath);
        Assert.Equal(["Mageblood (not available in this game version)", "Headhunter"], list.Choices.Select(c => c.Name));
    }

    [Fact]
    public void A_double_slash_in_the_path_of_a_model_is_read_as_one() // MU-7, as in Hide of the Vendigo
    {
        using var game = new TestGame(Files(magebloodModel: "Metadata/Items//Belt.ao"));
        var uniques = Select("Mageblood");

        game.Apply(uniques);

        Assert.Empty(uniques.Missing);
        Assert.Contains("SetAnimatedObjectType( 'Metadata/Items/Belt.ao' )", Encoding.Unicode.GetString(game.Read(World)!));
        Assert.Equal("model", game.ReadText("metadata/poeredux/uniqueslots/slot1.ao"));
        game.Restore();
        Assert.DoesNotContain("PoE Redux", Encoding.Unicode.GetString(game.Read(World)!));
    }

    [Fact]
    public void Missing_items_of_an_earlier_apply_are_forgotten()
    {
        using var game = new TestGame(Files());
        var uniques = Select("Gone");
        game.Apply(uniques);

        uniques.Selected.Clear();
        game.Apply(uniques);

        Assert.Empty(uniques.Missing);
    }

    [Fact]
    public async Task Reset_takes_missing_items_off_the_list()
    {
        using var game = new TestGame(Files());
        var list = new UniqueItemsViewModel(Select("Gone"), new IconCatalog(PoeGame.PoE1));
        await list.LoadAsync(game.IndexPath);

        list.ResetCommand.Execute(null);

        Assert.Null(list.MissingText);
        Assert.Equal(["Headhunter", "Mageblood"], list.Choices.Select(c => c.Name));
    }

    /// <summary>The cells of one table row; the rest is zero.</summary>
    internal sealed class Row
    {
        public List<(int Column, string Text)> Strings { get; } = [];
        public List<(int Column, byte[] Bytes)> Cells { get; } = [];
        public Row String(int column, string text) { Strings.Add((column, text)); return this; }
        public Row Key(int column, int row) { Cells.Add((column, BitConverter.GetBytes((long)row))); return this; }
        public Row Null(int column) { Cells.Add((column, BitConverter.GetBytes(Data.Dat64.NullKey))); return this; }
        public Row Number(int column, int value) { Cells.Add((column, BitConverter.GetBytes(value))); return this; }
        public Row Flag(int column, bool on) { Cells.Add((column, [on ? (byte)1 : (byte)0])); return this; }
    }

    // The .datc64 format, as Data/Dat64.cs describes it.
    internal static byte[] Table(int width, IEnumerable<Row> rows)
    {
        var list = rows.ToList();
        var fixedPart = new byte[4 + list.Count * width];
        BinaryPrimitives.WriteInt32LittleEndian(fixedPart, list.Count);
        var data = new MemoryStream();
        data.Write(Enumerable.Repeat((byte)0xBB, 8).ToArray());
        for (var i = 0; i < list.Count; i++)
        {
            var row = fixedPart.AsSpan(4 + i * width, width);
            foreach (var (column, bytes) in list[i].Cells)
                bytes.CopyTo(row[column..]);
            foreach (var (column, text) in list[i].Strings)
            {
                BinaryPrimitives.WriteInt64LittleEndian(row[column..], data.Length);
                data.Write(Encoding.Unicode.GetBytes(text + "\0\0"));
            }
        }
        return [.. fixedPart, .. data.ToArray()];
    }
}
