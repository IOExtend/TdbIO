using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ViewSectionOrdinal = 4;
    private const int ViewRowSize = 4740;
    private const int MarkSectionOrdinal = 6;
    private const int MarkRowSize = 584;
    private static readonly int[] MarkTextOffsets = [409, 413, 417, 429, 433];

    /// <summary>Reads the drawing views in file order.</summary>
    /// <returns>The stored view identifiers and numbers.</returns>
    /// <exception cref="InvalidDataException">A section through the view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingView> ReadViews()
    {
        DrawingSection section = ReadSection(ViewSectionOrdinal, ViewRowSize, "view");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 260)
                throw FormatError.At("unexpected drawing view type", row + 1);
            yield return new DrawingView(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9));
        }
    }

    /// <summary>Reads the stored text links of drawing records with type code 264.</summary>
    /// <returns>The links in row and field order. Resolve their view numbers and text IDs within this drawing.</returns>
    /// <exception cref="InvalidDataException">A section through the mark section or one of its records is malformed.</exception>
    public IEnumerable<DrawingMarkTextLink> ReadMarkTextLinks()
    {
        DrawingSection section = ReadSection(MarkSectionOrdinal, MarkRowSize, "mark");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += MarkRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != 264)
                throw FormatError.At("unexpected drawing mark type", row + 1);

            uint id = Bytes.U32(_payload, row + 5);
            uint view = Bytes.U32(_payload, row + 9);
            foreach (int field in MarkTextOffsets)
                yield return new DrawingMarkTextLink(row, field, id, view, Bytes.U32(_payload, row + field));
        }
    }
}
