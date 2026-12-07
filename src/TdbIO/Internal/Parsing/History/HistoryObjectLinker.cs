namespace TdbIO.Internal;

internal static class HistoryObjectLinker
{
    internal static IEnumerable<HistoryObjectReference> Read(IReadOnlyList<TableSection> sections,
        IReadOnlyList<HistoryObjectAction> actions)
    {
        var wanted = actions.Where(action => action.ObjectGuid != Guid.Empty)
            .Select(action => (action.ObjectGuid, action.ObjectType)).ToHashSet();
        var matched = new Dictionary<(Guid, long?), List<TableRow>>();
        if (wanted.Count != 0)
        {
            foreach (var section in sections)
            {
                if (section.Key != ObjectRow.TableKey || section.RowSize != ObjectRow.ExpectedRowSize) continue;
                foreach (var row in section.Rows)
                {
                    var source = row.AsObject();
                    Match((source.Guid, source.Type), row);
                    Match((source.Guid, null), row);
                }
            }
        }

        var readOnlyMatches = matched.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<TableRow>)pair.Value.AsReadOnly());
        foreach (var action in actions)
            yield return new HistoryObjectReference(action, readOnlyMatches.GetValueOrDefault((action.ObjectGuid, action.ObjectType)) ?? []);

        void Match((Guid, long?) key, TableRow row)
        {
            if (!wanted.Contains(key)) return;
            if (!matched.TryGetValue(key, out var matchingRows))
                matched[key] = matchingRows = [];
            matchingRows.Add(row);
        }
    }
}
