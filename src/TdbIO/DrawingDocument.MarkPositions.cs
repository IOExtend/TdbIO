using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ObjectAssociationSectionOrdinal = 16;
    private const int ObjectAssociationRowSize = 32;
    private const uint MarkPositionType = 311;
    private const int MarkPositionSectionOrdinal = 32;
    private const int MarkPositionRowSize = 120;

    /// <summary>Reads the stored links from marks to type-311 drawing objects in file order.</summary>
    /// <returns>Links with the stored mark IDs and mark position IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingMarkPositionLink> ReadMarkPositionLinks()
    {
        DrawingSection section = ReadSection(ObjectAssociationSectionOrdinal, ObjectAssociationRowSize, "object association");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ObjectAssociationRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 5) == MarkPositionType)
                yield return new DrawingMarkPositionLink(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 9),
                    Bytes.U32(_payload, row + 29));
        }
    }

    /// <summary>Reads the stored coordinate pairs of type-311 drawing objects in file order.</summary>
    /// <returns>Position records with both coordinate pairs and the raw field at offset 61.</returns>
    /// <exception cref="InvalidDataException">A section through the mark position section or one of its records is malformed.</exception>
    public IEnumerable<DrawingMarkPosition> ReadMarkPositions()
    {
        DrawingSection section = ReadSection(MarkPositionSectionOrdinal, MarkPositionRowSize, "mark position");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += MarkPositionRowSize + 1)
        {
            long row = start + offset;
            const string field = "drawing mark position coordinate";
            yield return new DrawingMarkPosition(row, Bytes.U32(_payload, row + 5),
                ReadFiniteCoordinate(row + 25, field), ReadFiniteCoordinate(row + 33, field),
                ReadFiniteCoordinate(row + 41, field), ReadFiniteCoordinate(row + 49, field), Bytes.U32(_payload, row + 61));
        }
    }
}
