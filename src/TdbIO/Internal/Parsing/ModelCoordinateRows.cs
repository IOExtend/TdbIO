namespace TdbIO.Internal;

internal sealed class ModelCoordinateRows(IReadOnlyList<TableSection> sections)
{
    private ILookup<int, TableRow>? origins;

    internal ILookup<int, TableRow> Origins =>
        origins ??= TableRowIndex.Create(sections, CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize);

    internal ILookup<int, TableRow> Directions { get; } = TableRowIndex.Create(sections,
        CoordsysAxesRow.TableKey, CoordsysAxesRow.ExpectedRowSize, CoordsysAxesRow.IdOffset);
}
