using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int DrawingSizeSectionOrdinal = 7;
    private const int SizeCopySectionOrdinal = 9;

    /// <summary>Reads the stored drawing width and height, in millimetres, and checks the second copy in the file.</summary>
    /// <returns>The drawing size in its stored orientation.</returns>
    /// <exception cref="InvalidDataException">A section through the size copy is malformed, a size is missing or invalid,
    /// or the two stored copies differ.</exception>
    public DrawingSize ReadSize()
    {
        DrawingSection[] sections = ReadSections()
            .Skip(DrawingSizeSectionOrdinal)
            .Take(SizeCopySectionOrdinal - DrawingSizeSectionOrdinal + 1)
            .ToArray();
        if (sections.Length != SizeCopySectionOrdinal - DrawingSizeSectionOrdinal + 1)
            throw FormatError.At("drawing size sections are missing", _payload.Length);

        long first = SizeRowOffset(sections[0], 52, 266);
        long copy = SizeRowOffset(sections[^1], 6148, 269);
        return DrawingRecordReader.ReadSize(_payload, first, copy);
    }

    private long SizeRowOffset(DrawingSection section, uint rowSize, uint rowTag)
    {
        if (section.Count != 1)
            throw FormatError.At("drawing size section must contain one row", section.Offset);
        if (section.RowSize != rowSize)
            throw FormatError.At("unexpected drawing size section row size", section.Offset + sizeof(uint));

        return DrawingRecordReader.CheckSizeRowTag(_payload, section.Offset + SectionHeaderLength, rowTag);
    }
}
