namespace TdbIO.Internal;

internal sealed class Db1ModificationTimeReferenceReader
{
    private readonly record struct ReferenceKey(int ObjectId, byte Marker, long TimeId);

    private readonly ILookup<ReferenceKey, Db1ModificationTimeReference> _rows;

    private Db1ModificationTimeReferenceReader(IEnumerable<(ReferenceKey Key, Db1ModificationTimeReference Row)> rows) =>
        _rows = rows.ToLookup(entry => entry.Key, entry => entry.Row);

    internal static Db1ModificationTimeReferenceReader Create(IReadOnlyList<TableSection> sections, IReadOnlyList<TableRow> events)
    {
        var requested = new HashSet<ReferenceKey>();
        var childRequests = new HashSet<ReferenceKey>();
        var referenceModelIds = Db1ReferenceModelReader.ReadRows(sections)
            .Select(row => Bytes.I32(row.Body.Span, 0)).ToHashSet();
        foreach (var row in events)
        {
            var modification = row.AsObjectModification();
            if (!UsesTimeReference(row, modification)) continue;
            var key = new ReferenceKey(modification.Id, row.Marker, (long)modification.ModTime - 1);
            requested.Add(key);
            if (HasReferenceUpdateTime(row, modification) && row.CreationTimeId < key.TimeId &&
                referenceModelIds.Contains(key.ObjectId))
                childRequests.Add(key);
        }

        return new Db1ModificationTimeReferenceReader(ReadCandidates(sections, requested)
            .Concat(ReadReferenceChildCandidates(sections, events, childRequests)));
    }

    internal Db1ModificationTimeReference? Find(TableRow row, ObjectModificationRow modification, TableRow? modelObject)
    {
        if (!UsesTimeReference(row, modification)) return null;
        long timeId = (long)modification.ModTime - 1;
        Db1ModificationTimeReference? match = null;
        foreach (var candidate in _rows[new ReferenceKey(modification.Id, row.Marker, timeId)])
        {
            if (!Matches(row, modification, modelObject, candidate, timeId)) continue;
            if (match.HasValue) return null;
            match = candidate;
        }
        return match;
    }

    private static bool UsesTimeReference(TableRow row, ObjectModificationRow modification) => modification.ModType switch
    {
        52 => modification.ModTime == row.CreationTimeId - 2,
        1 or 2 or 3 or 5 or 50 or 98 or 103 or 104 or 105 or 107 => true,
        _ => false,
    };

    private static bool Matches(TableRow row, ObjectModificationRow modification, TableRow? modelObject,
        Db1ModificationTimeReference target, long timeId)
    {
        int key = target.TableKey;
        return modification.ModType switch
        {
            1 => key is NumAttrRow.TableKey or StrAttrRow.TableKey,
            2 => key == ObjectPhaseRow.TableKey,
            3 => key == ObjectRow.TableKey,
            5 => key == CoordsysRow.TableKey,
            50 => target.Row.DeletionTimeId == timeId &&
                key is WeldingRow.TableKey or PartRow.TableKey or NumAttrRow.TableKey or CoordsysRow.TableKey,
            52 => key == WeldingRow.TableKey &&
                target.Row.DeletionTimeId == timeId && target.Row.CreationTimeId < timeId,
            98 when key == Db1ReferenceModelReader.TableKey =>
                row.IsActive && modification.DependencyId == 0 && row.DeletionTimeId == timeId + 2 &&
                modelObject?.AsObject() is { Type: 48, Subtype: 0 } &&
                target.Row.DeletionTimeId == timeId && target.Row.CreationTimeId < timeId,
            98 when key is Db1ReferenceModelReader.ObjectIdentityTableKey or ObjectModificationRow.TableKey =>
                HasReferenceUpdateTime(row, modification) && row.CreationTimeId < timeId &&
                modelObject?.AsObject() is { Type: 48, Subtype: 0 },
            98 when key is Db1TaskReader.TaskTable or Db1TaskDependencyReader.TableKey or Db1TaskWorkTypeReader.TableKey =>
                row.IsActive && modification.Id > 0 && modification.DependencyId == 0 &&
                target.Row.DeletionTimeId == timeId && target.Row.CreationTimeId <= timeId &&
                modelObject?.AsObject() is { Subtype: 0, Type: var planningType } &&
                planningType == PlanningObjectType(key) &&
                Bytes.I32(target.Row.Body.Span, 4) == planningType,
            98 => target.Row.DeletionTimeId == timeId &&
                key is ObjectRow.TableKey or AssemblyRow.TableKey or CoordsysRow.TableKey or PointRow.TableKey or
                    WeldingRow.TableKey or StrAttrRow.TableKey or ReinforcementPathReader.DefinitionTableKey or
                    6 or 37 or 92 or 113 or 122 or 136,
            103 or 104 or 107 => key == StrAttrRow.TableKey && target.Row.CreationTimeId == timeId,
            105 => key == NumAttrRow.TableKey && target.Row.CreationTimeId == timeId,
            _ => false,
        };
    }

    private static int PlanningObjectType(int key) => key switch
    {
        Db1TaskReader.TaskTable => Db1TaskReader.TaskType,
        Db1TaskDependencyReader.TableKey => Db1TaskDependencyReader.ObjectType,
        Db1TaskWorkTypeReader.TableKey => Db1TaskWorkTypeReader.ObjectType,
        _ => 0,
    };

    private static bool HasReferenceUpdateTime(TableRow row, ObjectModificationRow modification) =>
        modification is { ModType: 98, DependencyId: 0 } && row.IsActive &&
        row.DeletionTimeId == (long)modification.ModTime + 1 && row.CreationTimeId < row.DeletionTimeId;

    private static IEnumerable<(ReferenceKey, Db1ModificationTimeReference)> ReadReferenceChildCandidates(
        IReadOnlyList<TableSection> sections, IReadOnlyList<TableRow> events, HashSet<ReferenceKey> requested)
    {
        if (requested.Count == 0) yield break;
        var requestedOwners = requested.Select(key => key.ObjectId).ToHashSet();
        var ownersByChild = new Dictionary<int, int>();
        foreach (var (identity, childId, _, referenceModelId) in Db1ReferenceModelReader.ReadObjectIdentityRows(sections))
        {
            if (referenceModelId is not int ownerId || !requestedOwners.Contains(ownerId)) continue;
            ownersByChild.Add(childId, ownerId);
            var key = new ReferenceKey(ownerId, identity.Marker, identity.CreationTimeId);
            if (identity.CreationTimeId == identity.DeletionTimeId && requested.Contains(key))
                yield return (key, new Db1ModificationTimeReference(Db1ReferenceModelReader.ObjectIdentityTableKey, identity));
        }

        if (ownersByChild.Count == 0) yield break;
        foreach (var row in events)
        {
            var modification = row.AsObjectModification();
            if (!HasReferenceUpdateTime(row, modification) ||
                !ownersByChild.TryGetValue(modification.Id, out int ownerId)) continue;

            var key = new ReferenceKey(ownerId, row.Marker, row.CreationTimeId);
            if (requested.Contains(key))
                yield return (key, new Db1ModificationTimeReference(ObjectModificationRow.TableKey, row));
        }
    }

    private static IEnumerable<(ReferenceKey, Db1ModificationTimeReference)> ReadCandidates(
        IReadOnlyList<TableSection> sections, HashSet<ReferenceKey> requested)
    {
        if (requested.Count == 0) yield break;
        foreach (var section in sections)
        {
            if (section.Key is not int key) continue;
            bool isAttribute = (key, section.RowSize) is
                (NumAttrRow.TableKey, NumAttrRow.ExpectedRowSize) or (StrAttrRow.TableKey, StrAttrRow.ExpectedRowSize);
            if (!isAttribute && (key, section.RowSize) is not (
                (ObjectRow.TableKey, ObjectRow.ExpectedRowSize) or (AssemblyRow.TableKey, AssemblyRow.ExpectedRowSize) or
                (CoordsysRow.TableKey, CoordsysRow.ExpectedRowSize) or (PartRow.TableKey, PartRow.ExpectedRowSize) or
                (PointRow.TableKey, PointRow.ExpectedRowSize) or (WeldingRow.TableKey, WeldingRow.ExpectedRowSize) or
                (Db1ReferenceModelReader.TableKey, Db1ReferenceModelReader.ExpectedRowSize) or
                (Db1TaskReader.TaskTable, Db1TaskReader.TaskSize) or
                (Db1TaskDependencyReader.TableKey, Db1TaskDependencyReader.RowSize) or
                (Db1TaskWorkTypeReader.TableKey, Db1TaskWorkTypeReader.RowSize) or
                (ObjectPhaseRow.TableKey, ObjectPhaseRow.ExpectedRowSize) or
                (ReinforcementPathReader.DefinitionTableKey, ReinforcementPathReader.DefinitionRowSize) or
                (6, 104) or (37, 36) or (92, 96) or (113, 28) or (122, 16) or (136, 48)))
                continue;

            foreach (var row in section.Rows)
            {
                int owner = Bytes.I32(row.Body.Span, isAttribute ? 8 : 0);
                var reference = new Db1ModificationTimeReference(key, row);
                var stamp = new ReferenceKey(owner, row.Marker, row.DeletionTimeId);
                if (requested.Contains(stamp)) yield return (stamp, reference);
                if (!isAttribute || row.CreationTimeId == row.DeletionTimeId) continue;
                stamp = new ReferenceKey(owner, row.Marker, row.CreationTimeId);
                if (requested.Contains(stamp)) yield return (stamp, reference);
            }
        }
    }
}
