using PoeRedux.Data;
using System.Buffers.Binary;
using Xunit;
using static PoeRedux.Tests.MissingUniquesTests;

namespace PoeRedux.Tests;

/// <summary>
/// The readers of the game's tables, stat descriptions and icon sheet, on generated files and on broken ones. A file that cannot be
/// read must give an <see cref="InvalidDataException"/>: that is the error the patches and lists know what to do with (PS-4 in docs/product/parts).
/// </summary>
public sealed class GameTableTests
{
    private const int Width = 40;

    private static byte[] Sample() => Table(Width,
        [new Row().String(0, "One").Key(8, 1).Number(24, -5), new Row().String(0, "Zwei ä").Null(8).Number(24, 7), new Row().String(0, "")]);

    [Fact]
    public void A_table_gives_its_strings_keys_and_numbers()
    {
        var table = new Dat64(Sample());

        Assert.Equal((3, Width, 4 + 3 * Width), (table.RowCount, table.RowWidth, table.DataOffset));
        Assert.Equal(["One", "Zwei ä", ""], Enumerable.Range(0, 3).Select(r => table.String(r, 0)));
        Assert.Equal([1, null, 0], Enumerable.Range(0, 3).Select(r => table.ForeignRow(r, 8)));
        Assert.Equal((-5, 7), (table.Int32(0, 24), table.Int32(1, 24)));
    }

    [Fact]
    public void A_string_ends_only_at_a_whole_character()
    {
        // U+0100 is 00 01: its first zero byte after "a" (61 00) makes no end.
        Assert.Equal("a\u0100b", new Dat64(Table(8, [new Row().String(0, "a\u0100b")])).String(0, 0));
    }

    [Fact]
    public void An_array_gives_its_elements()
    {
        var bytes = Table(16, [new Row().Key(0, 2).Key(8, 8)]).Concat(BitConverter.GetBytes(-1)).Concat(BitConverter.GetBytes(3)).ToArray();
        var table = new Dat64(bytes);

        Assert.Equal([0xFF, 0xFF, 0xFF, 0xFF, 3, 0, 0, 0], table.Array(0, 0, sizeof(int), out var count).ToArray());
        Assert.Equal(2, count);
        Assert.True(table.HasPositiveInt32(0, 0));
        Assert.False(new Dat64([.. bytes[..^4], 0, 0, 0, 0]).HasPositiveInt32(0, 0));
    }

    [Fact]
    public void An_empty_table_has_no_rows() => Assert.Equal(0, new Dat64(Table(8, [])).RowCount);

    public static TheoryData<string, byte[]> Broken()
    {
        byte[] With(Action<byte[]> change) { var bytes = Sample(); change(bytes); return bytes; }
        return new()
        {
            { "empty", [] },
            { "cut off in its rows", Sample()[..50] },
            { "wrong row count", With(b => b[0] = 7) },
            { "negative row count", With(b => BinaryPrimitives.WriteInt32LittleEndian(b, -1)) },
            { "row count that overflows", With(b => BinaryPrimitives.WriteInt32LittleEndian(b, int.MinValue)) },
        };
    }

    [Theory, MemberData(nameof(Broken))]
    public void A_broken_table_is_refused(string what, byte[] bytes)
    {
        _ = what;
        Assert.Throws<InvalidDataException>(() => new Dat64(bytes));
    }

    [Theory]
    [InlineData(1_000_000)] // after the end
    [InlineData(-1)] // no offset at all
    [InlineData(unchecked((long)Dat64.NullKey))]
    [InlineData(int.MaxValue)] // overflows once the start of the data is added
    public void A_cell_that_points_outside_the_table_is_refused(long offset)
    {
        var bytes = Sample();
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(4), offset);
        Assert.Throws<InvalidDataException>(() => new Dat64(bytes).String(0, 0));

        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(12), offset);
        Assert.Throws<InvalidDataException>(() => new Dat64(bytes).Array(0, 0, 4, out _));
    }

    [Fact]
    public void Other_cells_that_cannot_be_right_are_refused()
    {
        var bytes = Sample();
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(12), long.MaxValue);
        var table = new Dat64(bytes);

        Assert.Throws<InvalidDataException>(() => table.ForeignRow(0, 8));
        // A game update made the rows shorter than the patch expects.
        Assert.Throws<InvalidDataException>(() => table.Int32(0, Width - 2));
        Assert.Throws<InvalidDataException>(() => table.String(0, Width));
        // The end marker of the last string is gone.
        Assert.Throws<InvalidDataException>(() => new Dat64(Sample()[..^2]).String(2, 0));
    }

    // ---- stat descriptions

    [Fact]
    public void Stat_descriptions_give_the_English_lines()
    {
        var file = StatDescriptionFile.Parse("""
            include "Metadata/StatDescriptions/base.txt"
            no_description hidden_stat
            description
            	2 stat_a stat_b
            	2
            		1|# # "[Monster|Monsters] say \"{0}\"" negate 1 reminderstring A
            		#|-1 0 "Less"
            	lang "German"
            	1
            		# # "Deutsch"
            description
            	1 stat_c
            	0
            description
            	1 stat_d
            	1
            		# "D"
            """.ReplaceLineEndings("\r\n"));

        Assert.Equal("Metadata/StatDescriptions/base.txt", Assert.Single(file.Includes));
        Assert.Equal("hidden_stat", Assert.Single(file.Hidden));
        Assert.Equal(["stat_a", "stat_c", "stat_d"], file.Descriptions.Select(d => d.Key));
        var first = file.Descriptions[0];
        Assert.Equal(["stat_a", "stat_b"], first.Stats);
        Assert.Equal(["[Monster|Monsters] say \\\"{0}\\\"", "Less"], first.English.Select(e => e.Text));
        Assert.Equal(["1|#", "#"], first.English[0].Ranges);
        Assert.Equal(["negate", "1", "reminderstring", "A"], first.English[0].Handlers);
        Assert.Empty(first.English[1].Handlers);
        Assert.Empty(file.Descriptions[1].English);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("-2147483648")]
    [InlineData("2147483647")] // more lines than there are
    [InlineData("many")]
    public void A_wrong_count_of_lines_does_not_stop_the_reader(string count)
    {
        var file = StatDescriptionFile.Parse($"description\r\n\t1 good\r\n\t1\r\n\t\t# \"Good\"\r\ndescription\r\n\t1 bad\r\n\t{count}\r\n\t\t# \"Bad\"\r\n");

        Assert.Equal("Good", file.Descriptions[0].English.Single().Text);
    }

    [Theory, InlineData("description"), InlineData("description\r\n\t1 a"), InlineData("description\r\n\r\n\r\n"), InlineData("include\r\nno_description")]
    public void A_file_that_ends_early_has_no_descriptions(string text) => Assert.Empty(StatDescriptionFile.Parse(text).Descriptions);

    // ---- the icon sheet

    private const int SheetWidth = MinimapIconSheet.CellSize * MinimapIconSheet.CellsPerRow;

    /// <summary>A sheet of 14 by 2 cells. Every cell has one color: its number in red.</summary>
    private static byte[] Sheet()
    {
        var file = new byte[148 + SheetWidth * 128];
        "DDS "u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(12), 128);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(16), SheetWidth);
        "DX10"u8.CopyTo(file.AsSpan(84));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(128), 98);
        for (var block = 0; block < SheetWidth / 4 * (128 / 4); block++)
        {
            var (x, y) = (block % (SheetWidth / 4) / 16, block / (SheetWidth / 4) / 16);
            SolidBlock(x + y * MinimapIconSheet.CellsPerRow).CopyTo(file.AsSpan(148 + block * 16));
        }
        return file;
    }

    // BC7 mode 6: six zero bits and a one, then two colors of 7 bits a channel, a shared lowest bit for each, and 63 bits of zeros that choose the first.
    private static byte[] SolidBlock(int red)
    {
        var bits = (UInt128)1 << 6;
        bits |= (UInt128)(uint)(red >> 1) << 7 | (UInt128)(uint)(red >> 1) << 14; // red of both colors
        bits |= (UInt128)0x3FFF << 49; // alpha of both
        bits |= (UInt128)(uint)(red & 1) << 63 | (UInt128)(uint)(red & 1) << 64;
        var block = new byte[16];
        BinaryPrimitives.WriteUInt128LittleEndian(block, bits);
        return block;
    }

    [Fact]
    public void Each_icon_is_its_own_cell_of_the_sheet()
    {
        var sheet = MinimapIconSheet.Decode(Sheet());

        Assert.Equal((SheetWidth, 128, 28), (sheet.Width, sheet.Height, sheet.CellCount));
        for (var i = 0; i < 28; i++)
        {
            var cell = sheet.Cell(i)!;
            Assert.Equal(64 * 64 * 4, cell.Length);
            Assert.All(cell.Chunk(4), p => Assert.Equal((i, i & 1, i & 1), (p[0], p[1], p[2])));
            Assert.True(cell[3] >= 254);
        }
        Assert.Null(sheet.Cell(28));
        Assert.Null(sheet.Cell(-1));
    }

    [Theory]
    [InlineData(0, 0)] // no DDS
    [InlineData(84, 0)] // no DX10 header
    [InlineData(128, 71)] // BC1
    [InlineData(12, 0)]
    [InlineData(12, -4)]
    [InlineData(16, 130)] // no whole block
    [InlineData(12, 132)] // one row of blocks more than the file has
    [InlineData(12, 0x4000_0000)] // the size does not fit in 32 bits
    public void A_broken_sheet_is_refused(int at, int value)
    {
        var bytes = Sheet();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);

        Assert.Throws<InvalidDataException>(() => MinimapIconSheet.Decode(bytes));
        Assert.Throws<InvalidDataException>(() => MinimapIconSheet.Decode(bytes[..100]));
    }
}
