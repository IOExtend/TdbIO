using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int SectionMarkSectionOrdinal = 10;
    private const int SectionViewLinkSectionOrdinal = 34;
    private const int SectionViewLinkRowSize = 64;

    /// <summary>Reads the stored straight section marks in file order.</summary>
    /// <returns>Section mark IDs, containing and section view numbers, stored points and text chain head IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the section mark table or a section mark row is malformed.</exception>
    public IEnumerable<DrawingSectionMark> ReadSectionMarks() =>
        ReadDrawingRowOffsets(SectionMarkSectionOrdinal, DrawingRecordReader.SectionMarkRowSize, "section mark")
            .Select(row => DrawingRecordReader.ReadSectionMark(_payload, row));

    /// <summary>Reads the section view links stored in drawing section 34 in file order.</summary>
    /// <returns>The stored link IDs, target view numbers and section mark IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the view link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingSectionViewLink> ReadSectionViewLinks()
    {
        DrawingSection section = ReadSection(SectionViewLinkSectionOrdinal, SectionViewLinkRowSize, "section view link");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += SectionViewLinkRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingSectionViewLink(row, Bytes.U32(_payload, row + 1),
                Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9));
        }
    }
}
