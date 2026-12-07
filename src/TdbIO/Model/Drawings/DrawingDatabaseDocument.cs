using TdbIO.Internal;

namespace TdbIO;

/// <summary>A gzip-wrapped Xsteel drawing database (<c>.dg</c>) of version 9.52 with type byte 0x23.</summary>
public sealed class DrawingDatabaseDocument : TdbDocument
{
    private const int ViewSectionOrdinal = 6;
    private const int SizeSectionOrdinal = 9;
    private const int SizeCopySectionOrdinal = 11;
    private const int TextSectionOrdinal = 19;

    internal DrawingDatabaseDocument(string version, ReadOnlyMemory<byte> payload, int contentOffset,
        IReadOnlyList<DrawingDatabaseSection> sections) : base(TdbFileKind.DrawingDatabase, [])
    {
        Version = version;
        Payload = payload;
        ContentOffset = contentOffset;
        Sections = sections;
    }

    /// <summary>The version stored in the header.</summary>
    public string Version { get; }

    /// <summary>The offset of the first table in the unpacked file.</summary>
    public int ContentOffset { get; }

    /// <summary>The unpacked file, including its header.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>The validated tables in file order.</summary>
    public IReadOnlyList<DrawingDatabaseSection> Sections { get; }

    /// <summary>Reads the stored view identifiers and numbers in file order.</summary>
    /// <exception cref="InvalidDataException">The view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingView> ReadViews()
    {
        var section = ReadSection(ViewSectionOrdinal, DrawingRecordReader.ViewRowSize, "view");
        for (int i = 0; i < section.Count; i++)
            yield return DrawingRecordReader.ReadView(Payload.Span, section.RowsOffset + i * section.RowStride);
    }

    /// <summary>Reads the width and height in millimetres and checks their second stored copy.</summary>
    /// <exception cref="InvalidDataException">A size is missing or invalid, or the two copies differ.</exception>
    public DrawingSize ReadSize()
    {
        long first = ReadSizeRowOffset(SizeSectionOrdinal, 52, 266);
        long copy = ReadSizeRowOffset(SizeCopySectionOrdinal, 6148, 269);
        return DrawingRecordReader.ReadSize(Payload.Span, first, copy);
    }

    /// <summary>Reads the stored drawing text chains, including the bytes of embedded XML.</summary>
    /// <exception cref="InvalidDataException">The text section or one of its chains is malformed.</exception>
    public TextSection ReadTextSection()
    {
        var section = ReadSection(TextSectionOrdinal, TextSectionReader.DrawingRowLength - 1, "text");
        return TextSectionReader.ReadDrawingSection(Payload.Span, section.Offset, section.RowsOffset, section.Count,
            section.RowStride);
    }

    private long ReadSizeRowOffset(int ordinal, int rowSize, uint rowTag)
    {
        var section = ReadSection(ordinal, rowSize, "size");
        if (section.Count != 1)
            throw FormatError.At("drawing size section must contain one row", section.Offset);
        return DrawingRecordReader.CheckSizeRowTag(Payload.Span, section.RowsOffset, rowTag);
    }

    private DrawingDatabaseSection ReadSection(int ordinal, int rowSize, string name)
    {
        if (ordinal >= Sections.Count)
            throw FormatError.At($"drawing {name} section is missing", Payload.Length);
        var section = Sections[ordinal];
        if (section.RowSize != rowSize)
            throw FormatError.At($"unexpected drawing {name} section row size", section.Offset + sizeof(uint));
        return section;
    }
}
