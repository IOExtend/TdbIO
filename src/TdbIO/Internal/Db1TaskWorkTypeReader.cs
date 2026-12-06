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
}
