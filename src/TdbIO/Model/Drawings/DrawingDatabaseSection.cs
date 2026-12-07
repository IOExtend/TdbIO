using TdbIO.Internal;

namespace TdbIO;

/// <summary>A table of fixed-width rows in a drawing database.</summary>
public sealed class DrawingDatabaseSection
{
    private readonly ReadOnlyMemory<byte> _rows;
    internal DrawingDatabaseSection(int ordinal, int offset, int end, int rowSize, IReadOnlyList<uint> descriptors,
        ReadOnlyMemory<byte> rows, int rowsOffset)
    {
        Ordinal = ordinal;
        Offset = offset;
        End = end;
        RowSize = rowSize;
        Descriptors = descriptors;
        _rows = rows;
        RowsOffset = rowsOffset;
    }

    /// <summary>The zero-based index of the section.</summary>
    public int Ordinal { get; }

    /// <summary>The section marker offset in the unpacked file.</summary>
    public int Offset { get; }

    /// <summary>The offset just after the section terminator.</summary>
    public int End { get; }

    /// <summary>The stored width of each row body, in bytes.</summary>
    public int RowSize { get; }

    /// <summary>The stored descriptor words in order.</summary>
    public IReadOnlyList<uint> Descriptors { get; }

    /// <summary>The number of rows in the section.</summary>
    public int Count => _rows.Length / RowStride;

    internal int RowsOffset { get; }
    internal int RowStride => RowSize + DrawingDatabaseReader.RowOverhead;

    /// <summary>Gets the row at the given zero-based index.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the section.</exception>
    public DrawingDatabaseRow GetRow(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        int offset = index * RowStride;
        return DrawingDatabaseReader.ReadRow(_rows, offset, RowSize, RowsOffset + offset);
    }
}

/// <summary>A row body followed by the two stored pairs of a raw integer and a GUID.</summary>
/// <param name="Offset">The row flag offset in the unpacked file.</param>
/// <param name="Marker">The saved row flag.</param>
/// <param name="Body">The row body without the flag or trailer.</param>
/// <param name="TrailerField0">The raw integer at byte 0 of the trailer.</param>
/// <param name="FirstGuid">The GUID in the first trailer pair.</param>
/// <param name="TrailerField20">The raw integer at byte 20 of the trailer.</param>
/// <param name="SecondGuid">The GUID in the second trailer pair.</param>
public readonly record struct DrawingDatabaseRow(int Offset, byte Marker, ReadOnlyMemory<byte> Body,
    uint TrailerField0, Guid FirstGuid, uint TrailerField20, Guid SecondGuid);
