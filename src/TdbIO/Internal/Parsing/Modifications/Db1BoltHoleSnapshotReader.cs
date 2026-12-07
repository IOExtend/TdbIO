namespace TdbIO.Internal;

internal static class Db1BoltHoleSnapshotReader
{
    internal static IEnumerable<Db1BoltHoleSnapshot> Read(IReadOnlyList<TableSection> sections) =>
        ReadRows(sections).Select(row => new Db1BoltHoleSnapshot(row, row.AsBoltHoleSnapshot()));

    internal static IEnumerable<TableRow> ReadRows(IReadOnlyList<TableSection> sections) =>
        sections.Where(section => section.Key == BoltHoleSnapshotRow.TableKey &&
            section.RowSize == BoltHoleSnapshotRow.ExpectedRowSize).SelectMany(section => section.Rows);
}
