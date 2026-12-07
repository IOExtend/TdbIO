using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int DrawingSizeSectionOrdinal = 7;
    private const int SizeCopySectionOrdinal = 9;
    private const int SizeOffset = 17;
    private const int SizeCopyOffset = 113;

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

        long first = SizeRowOffset(sections[0], 52, 266) + SizeOffset;
        long copy = SizeRowOffset(sections[^1], 6148, 269) + SizeCopyOffset;
        double width = Bytes.F64(_payload, first);
        double height = Bytes.F64(_payload, first + sizeof(double));
        if (!double.IsFinite(width) || width <= 0)
            throw FormatError.At("drawing width must be positive and finite", first);
        if (!double.IsFinite(height) || height <= 0)
            throw FormatError.At("drawing height must be positive and finite", first + sizeof(double));

        if (width != Bytes.F64(_payload, copy))
            throw FormatError.At("drawing width differs from its second copy", copy);
        if (height != Bytes.F64(_payload, copy + sizeof(double)))
            throw FormatError.At("drawing height differs from its second copy", copy + sizeof(double));

        return new DrawingSize(width, height);
    }

    private long SizeRowOffset(DrawingSection section, uint rowSize, uint rowTag)
    {
        if (section.Count != 1)
            throw FormatError.At("drawing size section must contain one row", section.Offset);
        if (section.RowSize != rowSize)
            throw FormatError.At("unexpected drawing size section row size", section.Offset + sizeof(uint));

        long row = section.Offset + SectionHeaderLength;
        if (Bytes.U32(_payload, row + 1) != rowTag)
            throw FormatError.At("unexpected drawing size row tag", row + 1);
        return row;
    }
}
