using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int SectionMarkSectionOrdinal = 10;
    private const int SectionMarkRowSize = 964;
    private const uint SectionMarkType = 273;
    private const int SectionViewLinkSectionOrdinal = 34;
    private const int SectionViewLinkRowSize = 64;

    /// <summary>Reads the stored straight section marks in file order.</summary>
    /// <returns>Section mark IDs, containing and section view numbers, stored points and text chain head IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the section mark table or a section mark row is malformed.</exception>
    public IEnumerable<DrawingSectionMark> ReadSectionMarks()
    {
        DrawingSection section = ReadSection(SectionMarkSectionOrdinal, SectionMarkRowSize, "section mark");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += SectionMarkRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != SectionMarkType)
                throw FormatError.At("unexpected drawing section mark type", row + 1);

            const string coordinate = "drawing section mark coordinate";
            uint sectionView = Bytes.U32(_payload, row + 249);
            yield return new DrawingSectionMark(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 13), ReadFinitePoint(row + 17, coordinate), ReadFinitePoint(row + 41, coordinate),
                Bytes.U32(_payload, row + 401), Bytes.U32(_payload, row + 405), Bytes.U32(_payload, row + 609),
                Bytes.U32(_payload, row + 613))
            {
                SectionViewNumber = sectionView == 0 ? null : sectionView,
            };
        }
    }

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
