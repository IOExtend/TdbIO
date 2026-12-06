namespace TdbIO.Internal;

internal static class Db1TaskWorkTypeReader
{
    internal const int TableKey = 90;
    internal const int RowSize = 276;
    internal const int ObjectType = 83;

    internal static IReadOnlyList<Db1TaskWorkType> Read(ReadOnlySpan<byte> payload, IReadOnlyList<TableSection> sections)
    {
        var types = TableRowIndex.Create(sections, TableKey, RowSize);
        if (types.Count == 0) return [];

        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize);
        var result = new List<Db1TaskWorkType>(types.Count);
        foreach (var group in types)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(types, id) is not { } row ||
                Bytes.I32(row.Body.Span, 4) != ObjectType) continue;

            Guid? guid = TableRowIndex.FindUnique(objects, id)?.AsObject() is
                { Type: ObjectType, Subtype: 0, Guid: var objectGuid } && objectGuid != Guid.Empty ? objectGuid : null;
            string name = Bytes.Text(payload, row.Offset + 1 + 8, 60, row.TextEncoding, row.Text?.CodePage);
            result.Add(new Db1TaskWorkType(row, id, guid, name));
        }
        return result.AsReadOnly();
    }

    internal static Dictionary<int, string?> ReadCodes(ReadOnlySpan<byte> payload,
        IReadOnlyList<TableSection> sections, ILookup<int, TableRow> tasks)
    {
        var links = sections.Where(section => section.Key == StrAttrRow.TableKey && section.RowSize == StrAttrRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && Bytes.I32(row.Body.Span, 0) > 0 &&
                Db1TaskReader.FindTask(tasks, Bytes.I32(row.Body.Span, 8)) is not null)
            .Select(row => row.AsStrAttr())
            .ToList();
        var referencedValues = links.Select(link => link.AttrId).ToHashSet();
        if (referencedValues.Count == 0) return [];
        var values = sections.Where(section => section.Key == StrAttrAttrRow.TableKey && section.RowSize == StrAttrAttrRow.ExpectedRowSize)
            .SelectMany(section => section.Rows)
            .Where(row => row.IsActive && referencedValues.Contains(Bytes.I32(row.Body.Span, 0)))
            .ToLookup(row => Bytes.I32(row.Body.Span, 0));
        var codes = new Dictionary<int, string>();
        foreach (var group in values)
        {
            if (TableRowIndex.FindUnique(values, group.Key) is not { } row ||
                Bytes.I32(row.Body.Span, 4) != 2 ||
                !row.Body.Span.Slice(8, 14).SequenceEqual("TASK_WORKTYPE\0"u8)) continue;

            string value = Bytes.Text(payload, row.Offset + 1 + 29, 81, row.TextEncoding, row.Text?.CodePage);
            if (!string.IsNullOrEmpty(value)) codes.Add(group.Key, value);
        }

        var assignments = new Dictionary<int, string?>();
        foreach (var link in links)
        {
            if (codes.TryGetValue(link.AttrId, out string? code) && !assignments.TryAdd(link.FatherId, code) &&
                assignments[link.FatherId] != code)
                assignments[link.FatherId] = null;
        }
        return assignments;
    }
}
