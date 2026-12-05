namespace TdbIO.Internal;

internal static class ConnectionInputReader
{
    internal static void Link(IReadOnlyList<TableSection> sections, IReadOnlyList<ModelConnection> connections,
        IReadOnlyDictionary<int, ModelPoint> points, Func<int, ModelObject?> findObject)
    {
        var multiInputIds = connections.Where(connection => connection.StoredSecondaryObjectCount > 1)
            .Select(connection => connection.Id).ToHashSet();
        var savedLists = multiInputIds.Count > 0 ? ReadSecondaryRows(sections, multiInputIds) : null;
        foreach (var connection in connections)
        {
            if (connection.PrimaryObjectId is int primaryId && primaryId != connection.Id)
                connection.PrimaryObject = findObject(primaryId);
            if (connection.FirstSecondaryObjectId is not int firstId || firstId == connection.Id) continue;
            connection.FirstSecondaryObject = findObject(firstId);
            if (points.TryGetValue(firstId, out var point))
                connection.FirstSecondaryPoint = point;
            if (connection.StoredSecondaryObjectCount <= 0) continue;

            var list = savedLists?.GetValueOrDefault(connection.Id);
            int[] inputs = ResolveList(connection, firstId, list);
            connection.SecondaryObjectIds = Array.AsReadOnly(inputs);
            connection.SecondaryObjects = inputs.Select(findObject).OfType<ModelObject>().ToList().AsReadOnly();
        }
    }

    private static Dictionary<int, List<(int Id, int ObjectId)>> ReadSecondaryRows(
        IReadOnlyList<TableSection> sections, HashSet<int> connectionIds)
    {
        var lists = new Dictionary<int, List<(int Id, int ObjectId)>>();
        foreach (var section in sections)
        {
            if (section.Key is not null || section.RowSize != 12 || !section.Descriptors.SequenceEqual([1u, 1u, 1u, 1u]))
                continue;
            foreach (var row in section.Rows)
            {
                if (!row.IsActive) continue;
                ReadOnlySpan<byte> body = row.Body.Span;
                int connectionId = Bytes.I32(body, 4);
                if (!connectionIds.Contains(connectionId)) continue;
                if (!lists.TryGetValue(connectionId, out var list))
                    lists.Add(connectionId, list = []);
                list.Add((Bytes.I32(body, 0), Bytes.I32(body, 8)));
            }
        }
        return lists;
    }

    private static int[] ResolveList(ModelConnection connection, int firstId, List<(int Id, int ObjectId)>? list)
    {
        if (list is null || list.Count != connection.StoredSecondaryObjectCount) return [firstId];
        // Physical row order can differ from the input order. The first saved ID anchors the sorted list.
        list.Sort(static (left, right) => left.Id.CompareTo(right.Id));
        if (list[0].ObjectId != firstId) return [firstId];

        var inputs = new HashSet<int>();
        int previousId = 0;
        foreach (var (id, objectId) in list)
        {
            if (id <= previousId || objectId <= 0 || objectId == connection.Id || !inputs.Add(objectId))
                return [firstId];
            previousId = id;
        }
        return list.Select(row => row.ObjectId).ToArray();
    }
}
