namespace TdbIO.Internal;

internal static class TableRowIndex
{
    internal static TableRow? FindUnique(ILookup<int, TableRow> rows, int id)
    {
        if (id <= 0) return null;
        using var matches = rows[id].GetEnumerator();
        if (!matches.MoveNext()) return null;
        TableRow row = matches.Current;
        return matches.MoveNext() ? null : row;
    }

    internal static ILookup<int, TableRow> Create(IReadOnlyList<TableSection> sections, int key,
        int rowSize, int idOffset = 0, int? alternateRowSize = null) =>
        sections.Where(section => section.Key == key && (section.RowSize == rowSize || section.RowSize == alternateRowSize))
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive)
            .ToLookup(row => Bytes.I32(row.Body.Span, idOffset));
}
