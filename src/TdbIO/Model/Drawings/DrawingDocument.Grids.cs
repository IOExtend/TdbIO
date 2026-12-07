using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int GridSectionOrdinal = 11;
    private const int GridRowSize = 240;
    private const uint GridType = 275;
    private const int GridLineSectionOrdinal = 23;
    private const int GridLineRowSize = 296;
    private const uint GridLineType = 302;

    /// <summary>Reads the stored drawing grids in file order.</summary>
    /// <returns>Grid object IDs, view numbers and associated model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the grid section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGrid> ReadGrids()
    {
        DrawingSection section = ReadSection(GridSectionOrdinal, GridRowSize, "grid");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += GridRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != GridType)
                throw FormatError.At("unexpected drawing grid type", row + 1);
            yield return new DrawingGrid(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.Guid(_payload, row + 157), Bytes.U32(_payload, row + 173));
        }
    }

    /// <summary>Reads the stored drawing grid lines in file order.</summary>
    /// <returns>Grid line IDs, containing drawing grid IDs and associated model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the grid line section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGridLine> ReadGridLines()
    {
        DrawingSection section = ReadSection(GridLineSectionOrdinal, GridLineRowSize, "grid line");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += GridLineRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != GridLineType)
                throw FormatError.At("unexpected drawing grid line type", row + 1);
            yield return new DrawingGridLine(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 13), Bytes.Guid(_payload, row + 177),
                Bytes.U32(_payload, row + 93), Bytes.U32(_payload, row + 113))
            {
                LineTypeCode = Bytes.U32(_payload, row + 65),
                ColorCode = Bytes.U32(_payload, row + 69),
                Field209 = ReadGridLinePoint(row + 209, row + 241),
                Field225 = ReadGridLinePoint(row + 225, row + 249),
            };
        }
    }

    private DrawingPoint3D ReadGridLinePoint(long xyOffset, long zOffset)
    {
        const string name = "drawing grid line coordinate";
        return new DrawingPoint3D(ReadFiniteCoordinate(xyOffset, name),
            ReadFiniteCoordinate(xyOffset + sizeof(double), name), ReadFiniteCoordinate(zOffset, name));
    }
}
