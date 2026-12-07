using System.Globalization;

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

    internal static Guid? FindUniqueObjectGuid(ILookup<int, TableRow> rows, int id, int type) =>
        FindUnique(rows, id)?.AsObject() is { Subtype: 0, Guid: var guid } obj &&
        obj.Type == type && guid != Guid.Empty ? guid : null;

    internal static ILookup<int, TableRow> Create(IReadOnlyList<TableSection> sections, int key,
        int rowSize, int idOffset = 0, int? alternateRowSize = null, Func<int, bool>? includeId = null)
    {
        var active = EnumerateMatchingActiveRows(sections, key, rowSize, alternateRowSize);
        if (includeId is not null) active = active.Where(row => includeId(Bytes.I32(row.Body.Span, idOffset)));
        return active.ToLookup(row => Bytes.I32(row.Body.Span, idOffset));
    }

    internal static IEnumerable<TableRow> EnumerateMatchingActiveRows(IReadOnlyList<TableSection> sections, int key,
        int rowSize, int? alternateRowSize = null) =>
        sections.Where(section => section.Key == key &&
                (section.RowSize == rowSize || section.RowSize == alternateRowSize))
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive);

    internal static IEnumerable<TableRow> ReadActiveRows(IReadOnlyList<TableSection> sections, int key, int expectedSize,
        string name)
    {
        foreach (var section in sections)
        {
            if (section.Key != key || section.Rows.Count == 0) continue;
            if (section.RowSize != expectedSize)
            {
                string problem = string.Create(CultureInfo.InvariantCulture,
                    $"the {name} table has rows of {section.RowSize} bytes, not {expectedSize}");
                throw FormatError.At(problem, section.Offset);
            }

            foreach (var row in section.Rows)
                if (row.IsActive)
                    yield return row;
        }
    }

    internal static List<T> ReadFirstNonDeletedRows<T>(IReadOnlyList<TableSection> sections, int key, int rowSize,
        Func<TableRow, T> decode)
    {
        var section = FindFirstSection(sections, key, rowSize);
        if (section is null)
            return [];
        var list = new List<T>(section.Rows.Count);
        for (int i = 0; i < section.Rows.Count; i++)
        {
            var row = section.Rows[i];
            if (row.IsDeleted) continue;
            list.Add(decode(row));
        }
        return list;
    }

    internal static TableSection? FindFirstSection(IReadOnlyList<TableSection> sections, int key, int rowSize)
    {
        for (int i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            if (s.Key == key && s.RowSize == rowSize)
                return s;
        }
        return null;
    }
}
