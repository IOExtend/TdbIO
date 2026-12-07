namespace TdbIO.Internal;

internal static class ReinforcementRelationshipReader
{
    internal static void LinkSplices(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcementSplice> splices, Func<int, ModelObject?> findObject)
    {
        if (splices.Count == 0) return;
        var rows = TableRowIndex.Create(sections, ReinforcementSpliceRow.TableKey, ReinforcementSpliceRow.ExpectedRowSize);
        var byReinforcement = new Dictionary<ModelReinforcement, List<ModelReinforcementSplice>>();
        foreach (var splice in splices)
        {
            if (TableRowIndex.FindUnique(rows, splice.Id) is not { } row) continue;
            var stored = row.AsReinforcementSplice();
            splice.StoredSplice = stored;
            splice.StoredSpliceOffset = row.Offset + 1;
            splice.FirstReinforcement = findObject(stored.FirstReinforcementId) as ModelReinforcement;
            splice.SecondReinforcement = findObject(stored.SecondReinforcementId) as ModelReinforcement;
            AddReference(splice.FirstReinforcement, splice);
            if (splice.SecondReinforcement != splice.FirstReinforcement)
                AddReference(splice.SecondReinforcement, splice);
        }

        foreach (var (reinforcement, linked) in byReinforcement)
            reinforcement.Splices = linked.AsReadOnly();

        void AddReference(ModelReinforcement? reinforcement, ModelReinforcementSplice splice)
        {
            if (reinforcement is null) return;
            if (!byReinforcement.TryGetValue(reinforcement, out var linked))
                byReinforcement.Add(reinforcement, linked = []);
            linked.Add(splice);
        }
    }

    internal static void LinkHosts(IReadOnlyList<TableSection> sections,
        IReadOnlyList<ModelReinforcement> reinforcements, Func<int, ModelObject?> findObject)
    {
        if (reinforcements.Count == 0 ||
            TableRowIndex.FindFirstSection(sections, RelationRow.TableKey, RelationRow.ExpectedRowSize) is not { } section)
            return;

        var hostIds = new Dictionary<int, int?>();
        foreach (var row in section.Rows)
        {
            if (row.Marker != 4) continue;
            ReadOnlySpan<byte> body = row.Body.Span;
            if (Bytes.I32(body, 4) != ModelReinforcement.TypeCode) continue;
            int hostId = Bytes.I32(body, 8);
            int reinforcementId = Bytes.I32(body, 12);
            if (!hostIds.TryAdd(reinforcementId, hostId) && hostIds[reinforcementId] != hostId)
                hostIds[reinforcementId] = null;
        }

        foreach (var reinforcement in reinforcements)
        {
            if (hostIds.GetValueOrDefault(reinforcement.Id) is not int hostId || hostId <= 0) continue;
            reinforcement.HostId = hostId;
            reinforcement.Host = findObject(hostId);
        }
    }
}
