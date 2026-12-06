namespace TdbIO.Internal;

internal static class Db1TaskDependencyReader
{
    internal const int TableKey = 88;
    internal const int RowSize = 36;
    internal const int ObjectType = 81;

    internal static IReadOnlyList<Db1TaskDependency> Read(IReadOnlyList<TableSection> sections)
    {
        var dependencies = TableRowIndex.Create(sections, TableKey, RowSize);
        if (dependencies.Count == 0) return [];

        var objects = TableRowIndex.Create(sections, ObjectRow.TableKey, ObjectRow.ExpectedRowSize);
        var result = new List<Db1TaskDependency>(dependencies.Count);
        foreach (var group in dependencies)
        {
            int id = group.Key;
            if (TableRowIndex.FindUnique(dependencies, id) is not { } row) continue;
            var body = row.Body.Span;
            if (Bytes.I32(body, 4) != ObjectType) continue;

            Guid? guid = TableRowIndex.FindUnique(objects, id)?.AsObject() is
                { Type: ObjectType, Subtype: 0, Guid: var objectGuid } && objectGuid != Guid.Empty ? objectGuid : null;
            result.Add(new Db1TaskDependency(row, id, guid, Bytes.I32(body, 8), Bytes.I32(body, 12),
                (Db1TaskDependencyType)Bytes.I32(body, 16), Bytes.I32(body, 20), Bytes.I32(body, 24) == 1));
        }
        return result.AsReadOnly();
    }
}
