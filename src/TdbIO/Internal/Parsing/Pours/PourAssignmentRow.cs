namespace TdbIO.Internal;

internal readonly record struct PourAssignmentRow(TableRow Row, int MemberId, int PourObjectId)
{
    private const int RelationType = 99;

    internal static IEnumerable<PourAssignmentRow> Read(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key == RelationRow.TableKey && section.RowSize == RelationRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => Bytes.I32(row.Body.Span, 4) == RelationType)
            .Select(row => new PourAssignmentRow(row, Bytes.I32(row.Body.Span, 8), Bytes.I32(row.Body.Span, 12)));
}
