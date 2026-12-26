using System.Buffers.Binary;
using System.Text;

namespace PoeRedux.Data;

/// <summary>
/// A .datc64 table: a row count, fixed-width rows, eight 0xBB bytes, then a data section that holds
/// strings and arrays. Strings are UTF-16 LE and end with four zero bytes; cells point at them with
/// offsets that count from the first 0xBB byte.
/// </summary>
/// <exception cref="InvalidDataException">Every reader throws it for a table that is damaged, or laid out in another way after a game update.</exception>
public sealed class Dat64
{
    public const ulong NullKey = 0xFEFEFEFEFEFEFEFE;
    private static readonly byte[] Separator = [0xBB, 0xBB, 0xBB, 0xBB, 0xBB, 0xBB, 0xBB, 0xBB];

    private readonly byte[] _bytes;

    public Dat64(byte[] bytes)
    {
        _bytes = bytes;
        if (bytes.Length < 12)
            throw new InvalidDataException("The table is too short.");
        RowCount = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        if (RowCount < 0)
            throw new InvalidDataException($"The table claims {RowCount} rows.");
        DataOffset = bytes.AsSpan(4).IndexOf(Separator);
        if (DataOffset < 0)
            throw new InvalidDataException("The table has no data section.");
        DataOffset += 4;
        RowWidth = RowCount == 0 ? 0 : (DataOffset - 4) / RowCount;
        if (4 + (long)RowCount * RowWidth != DataOffset)
            throw new InvalidDataException("The rows do not fill the space before the data section.");
    }

    public int RowCount { get; }
    public int RowWidth { get; }

    /// <summary>Offset of the first 0xBB byte, where the data section starts.</summary>
    public int DataOffset { get; }

    public ReadOnlySpan<byte> Bytes => _bytes;

    public ReadOnlySpan<byte> Row(int index) => _bytes.AsSpan(4 + index * RowWidth, RowWidth);


    public int Int32(int row, int column) => BinaryPrimitives.ReadInt32LittleEndian(Cell(row, column, sizeof(int)));

    public ulong UInt64(int row, int column) => BinaryPrimitives.ReadUInt64LittleEndian(Cell(row, column, sizeof(ulong)));

    private ReadOnlySpan<byte> Cell(int row, int column, int size) => column + size <= RowWidth
        ? Row(row).Slice(column, size)
        : throw new InvalidDataException($"The rows have {RowWidth} bytes, too few for a cell at {column}.");

    /// <summary>A 16-byte foreign key to another table's row, or null.</summary>
    public int? ForeignRow(int row, int column)
    {
        var key = UInt64(row, column);
        return key == NullKey ? null : key <= int.MaxValue ? (int)key
            : throw new InvalidDataException($"The key at row {row}, column {column} is no row: {key}.");
    }

    public string String(int row, int column) => StringAt(UInt64(row, column));

    /// <summary>The string at <paramref name="offset"/> in the data section.</summary>
    public string StringAt(ulong offset)
    {
        if (offset > (ulong)(_bytes.Length - DataOffset))
            throw new InvalidDataException($"String offset {offset} is outside the data section.");
        var start = DataOffset + (int)offset;
        var end = start;
        // Four zero bytes on a two-byte boundary end the string.
        while (end + 4 <= _bytes.Length && !(_bytes[end] == 0 && _bytes[end + 1] == 0 && _bytes[end + 2] == 0 && _bytes[end + 3] == 0))
            end += 2;
        if (end + 4 > _bytes.Length)
            throw new InvalidDataException($"The string at {offset} has no end marker.");
        return Encoding.Unicode.GetString(_bytes, start, end - start);
    }

    /// <summary>The elements of an array cell (a 64-bit count, then a 64-bit offset into the data section).</summary>
    public ReadOnlySpan<byte> Array(int row, int column, int elementSize, out int count)
    {
        var length = UInt64(row, column);
        var offset = UInt64(row, column + 8);
        if (length > 100_000)
            throw new InvalidDataException($"Array at row {row}, column {column} claims {length} elements.");
        count = (int)length;
        if (offset > (ulong)(_bytes.Length - DataOffset) || (long)count * elementSize > _bytes.Length - DataOffset - (long)offset)
            throw new InvalidDataException($"Array at row {row}, column {column} is outside the data section.");
        return _bytes.AsSpan(DataOffset + (int)offset, count * elementSize);
    }

    public bool HasPositiveInt32(int row, int column)
    {
        var span = Array(row, column, sizeof(int), out _);
        for (var i = 0; i < span.Length; i += sizeof(int))
            if (BinaryPrimitives.ReadInt32LittleEndian(span[i..]) > 0)
                return true;
        return false;
    }
}
