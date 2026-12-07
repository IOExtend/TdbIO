using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int GridSectionOrdinal = 11;
    private const int GridLineSectionOrdinal = 23;

    /// <summary>Reads the stored drawing grids in file order.</summary>
    /// <returns>Grid object IDs, view numbers and associated model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the grid section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGrid> ReadGrids() =>
        ReadDrawingRowOffsets(GridSectionOrdinal, DrawingRecordReader.GridRowSize, "grid")
            .Select(row => DrawingRecordReader.ReadGrid(_payload, row));

    /// <summary>Reads the stored drawing grid lines in file order.</summary>
    /// <returns>Grid line IDs, containing drawing grid IDs and associated model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the grid line section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGridLine> ReadGridLines() =>
        ReadDrawingRowOffsets(GridLineSectionOrdinal, DrawingRecordReader.GridLineRowSize, "grid line")
            .Select(row => DrawingRecordReader.ReadGridLine(_payload, row));
}
